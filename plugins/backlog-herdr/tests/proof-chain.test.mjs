// The proof of intent walked end to end on a fixture (local ADR 0094 §17): a change in a throwaway
// git repository, the vendored devbook check marking the trace against its base, and the project
// manager's proof check and approval note reading that trace.
//   node --test plugins/backlog-herdr/tests/proof-chain.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { gateDecisionOf, proofChecksOf, proofOf } from "../skills/project-manager/assets/pm-logic.mjs";

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../../..");
const BUILD = path.join(ROOT, ".devbook/_tools/devbook-meta/build.mjs");

const REQ = ".devbook/domain/ordering/requirements.md";
const SHIPS = `${REQ}#requirement-a-paid-order-ships`;
const TODAY = `${REQ}#requirement-today-is-shown`;
const BRANCH = "feature/x";
const SHIP_TEST = "tests/Ordering.Tests/ShipTests.cs";

const fence = (body) => "```meta\n" + body + "```\n";
const requirements = (then) =>
  "# Requirements\n\n" + fence("type: requirements\n") + "\n## Checkout\n\n" + fence("type: requirements\n") +
  "\n### Requirement: A paid order ships\n\n" + fence("type: requirement\ntests: [seam:dotnet:Ordering.Tests.ShipTests.pay_an_order]\n") +
  `\nThe system SHALL ship a paid order.\n\n#### Scenario: Pay an order\n\n- **When** the order is paid\n- **Then** ${then}\n\n` +
  "### Requirement: Today is shown\n\n" + fence("type: requirement\ntests: [seam:dotnet:Ordering.Tests.DayTests.Today]\n") +
  "\nThe system SHALL show today.\n\n#### Scenario: Today\n\n- **When** the board opens\n- **Then** today is shown\n";

const BASE = {
  [REQ]: requirements("it ships"),
  [SHIP_TEST]: "class ShipTests { void pay_an_order() {} }\n",
  "tools/notes.mjs": "export const notes = [];\n",
  ".gitignore": "manifest.json\ntrace.*\n",
};

const git = (root, ...args) => {
  const run = spawnSync("git", ["-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "-c", "core.hooksPath=", "-c", "user.name=t", "-c", "user.email=t@example.invalid", ...args], { cwd: root, encoding: "utf8" });
  assert.equal(run.status, 0, `git ${args.join(" ")}: ${run.stderr}`);
  return run.stdout.trim();
};
const put = (root, files) => {
  for (const [rel, body] of Object.entries(files)) {
    fs.mkdirSync(path.join(root, path.dirname(rel)), { recursive: true });
    fs.writeFileSync(path.join(root, rel), body);
  }
};

// One run: the base on main, the change committed on BRANCH, the manifest's items beside it, and the
// trace the check writes with --base main, as Spec Check runs it.
function runOf(change, items) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "proof-chain-"));
  try {
    git(root, "init", "-q", "-b", "main");
    put(root, BASE);
    git(root, "add", "-A");
    git(root, "commit", "-q", "-m", "base");
    git(root, "switch", "-q", "-c", BRANCH);
    put(root, change);
    git(root, "add", "-A");
    git(root, "commit", "-q", "-m", "change");
    const manifest = { version: 1, branch: BRANCH, commit: git(root, "rev-parse", "--short", "HEAD"), ranAt: "2026-12-24T10:00:00Z", depth: "targeted", items };
    fs.writeFileSync(path.join(root, "manifest.json"), JSON.stringify(manifest));
    const check = spawnSync(process.execPath, [BUILD, "--check", "--root", root, "--results", "manifest.json", "--base", "main"], { encoding: "utf8", timeout: 60_000 });
    assert.match(check.stdout + check.stderr, /wrote\s+trace\.md, trace\.json/, `exit ${check.status}: ${check.stdout}${check.stderr}`);
    const trace = JSON.parse(fs.readFileSync(path.join(root, "trace.json"), "utf8"));
    return { trace, manifest, markdown: fs.readFileSync(path.join(root, "trace.md"), "utf8") };
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
}

const SCOPE = [{ name: "Scope", status: "done", output: "Criteria: 1, each with its chapter. Unchaptered: none." }];
const QUEUED = { kind: "personal-validation", approval: { queued: "2026-12-24T09:00:00Z" } };
const JUDGE = { approve: true, scope: true, evidence: true, settledBy: "the shipping test and its capture show the same-day promise", provider: "p", model: "m" };
const marked = (trace) => trace.rows.filter((r) => r.change).map((r) => ({ chapter: r.chapter, change: r.change, result: r.result }));

test("a change that adjusts a requirement reaches the approval's note with its capture and evidence link", () => {
  const capture = { kind: "screenshot", claim: SHIPS, role: "after", path: "capture/ships.png", outcome: "captured" };
  const { trace, manifest, markdown } = runOf(
    { [REQ]: requirements("it ships the same day"), [SHIP_TEST]: "class ShipTests { void pay_an_order() { /* same day */ } }\n" },
    [{ kind: "test", claim: SHIPS, path: "tests/results.trx", outcome: "passed" }, capture],
  );

  assert.deepEqual(marked(trace), [{ chapter: SHIPS, change: "changed", result: "passed" }]);
  assert.equal(trace.branch, BRANCH);
  assert.equal(trace.base.ref, "main");
  assert.match(markdown, /\| Chapter \| Change \|/);

  const checks = proofChecksOf({ trace, branch: BRANCH, head: manifest.commit, stages: SCOPE });
  assert.deepEqual(checks.failures, []);
  const proof = proofOf({ repository: "o/r", trace, manifest, evidenceCommit: "abc1234", folder: manifest.commit, checks });
  assert.deepEqual(proof.marked[0].captures, [capture]);
  assert.equal(proof.marked[0].link, `https://github.com/o/r/blob/abc1234/${manifest.commit}/capture/ships.png`);

  const decision = gateDecisionOf({ gate: QUEUED, failures: checks.failures, judge: JUDGE, proof });
  assert.equal(decision.decision, "approve");
  assert.match(decision.note, new RegExp(`- ${SHIPS.replace(/[.#]/g, "\\$&")}: changed, passed — https://github\\.com/o/r/blob/abc1234/`));
});

test("a change that touches only the linked test is marked test and reaches the approval's note", () => {
  const { trace, manifest } = runOf({ [SHIP_TEST]: "class ShipTests { void pay_an_order() { /* stricter */ } }\n" }, [{ kind: "test", claim: SHIPS, path: "tests/results.trx", outcome: "passed" }]);

  assert.deepEqual(marked(trace), [{ chapter: SHIPS, change: "test", result: "passed" }]);
  const checks = proofChecksOf({ trace, branch: BRANCH, head: manifest.commit, stages: SCOPE });
  assert.deepEqual(checks.failures, []);
  const proof = proofOf({ repository: "o/r", trace, manifest, evidenceCommit: "abc1234", folder: manifest.commit, checks });
  const decision = gateDecisionOf({ gate: QUEUED, failures: checks.failures, judge: JUDGE, proof });
  assert.equal(decision.decision, "approve");
  assert.ok(decision.note.includes(`- ${SHIPS}: test, passed — https://github.com/o/r/blob/abc1234/${manifest.commit}/tests/results.trx`), decision.note);
});

// devbook's change marks match a dotnet selector's bare method name in any changed file, so a script
// that merely says "Today" marks the requirement whose test is DayTests.Today, with no result, and
// the gate goes to the person. Drop the todo once devbook matches the test's class too.
test("a file that only names a linked test's method marks no spec", { todo: "devbook marks it test: plan +proof-of-intent, id:test-mark-bare-name" }, () => {
  const { trace, manifest } = runOf({ "tools/notes.mjs": "export const notes = []; // Today\n" }, []);

  assert.deepEqual(marked(trace), []);
  assert.deepEqual(proofChecksOf({ trace, branch: BRANCH, head: manifest.commit, stages: SCOPE }).failures, []);
});
