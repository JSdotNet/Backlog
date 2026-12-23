// A skill a person starts as `/loop /<plugin>:<name>`, in this plugin or a sibling that depends
// on it, must stay model-invocable: /loop runs
// its inner command through the Skill tool, which refuses a skill marked
// `disable-model-invocation: true`, so that start would fail on its first tick.
//   node --test plugins/backlog-tools/tests/loop-skills.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const ROOT = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");
const PLUGINS = path.join(ROOT, "..");
const standing = fs.readFileSync(path.join(ROOT, "resources", "standing-session.md"), "utf8");
// Marking a session (title, Agents section, pin) is Claude Desktop's alone, so it lives in backlog-desktop.
const MARK_FILE = path.join(PLUGINS, "backlog-desktop", "resources", "mark-session.md");
const mark = fs.readFileSync(MARK_FILE, "utf8");

// Every plugin beside this one in the repository: backlog-desktop's dispatch-sessions is a loop too.
const loopStarted = fs
  .readdirSync(PLUGINS)
  .filter((plugin) => fs.existsSync(path.join(PLUGINS, plugin, "skills")))
  .flatMap((plugin) => fs.readdirSync(path.join(PLUGINS, plugin, "skills")).map((name) => ({ plugin, name })))
  .map(({ plugin, name }) => ({ plugin, name, file: path.join(PLUGINS, plugin, "skills", name, "SKILL.md") }))
  .filter(({ file }) => fs.existsSync(file))
  .map(({ plugin, name, file }) => ({ plugin, name, text: fs.readFileSync(file, "utf8") }))
  .filter(({ plugin, name, text }) => text.includes(`/loop /${plugin}:${name}`));

// This plugin's skills name the contract by relative path, a sibling's by this plugin's name.
const STANDING = String.raw`(?:\.\./\.\./|backlog-tools/)resources/standing-session\.md`;
// backlog-desktop's own skills name the mark contract by relative path, every other plugin's by its name.
const MARK = String.raw`(?:\.\./\.\./|backlog-desktop/)resources/mark-session\.md`;

// standing-session.md's table: one row per loop skill, `| skill | title | kind |`, the kind `—`
// for a loop that holds nothing back and so never checks in (local ADR 0094 §12).
const rowOf = (name) =>
  standing.match(new RegExp("^\\| `" + name + "` \\| `([^`]+)` \\| (?:`([^`]+)`|—) \\|$", "m"));

const section = (text, heading) =>
  text.split(/^## /m).find((part) => part.startsWith(heading)) ?? "";

test("at least one skill is started under /loop", () => {
  assert.ok(loopStarted.length > 0);
});

// The check-in rule is stated once, in standing-session.md, for every loop skill (local ADR 0094 §12).
test("standing-session.md says what each check_in command makes a loop do", () => {
  const checkIn = section(standing, "Check in");
  assert.ok(checkIn, "standing-session.md has no ## Check in section");
  assert.match(checkIn, /`check_in`/);
  assert.match(checkIn, /every tick/i);
  for (const argument of ["kind", "sessionId", "state", "heartbeatMinutes"]) {
    assert.match(checkIn, new RegExp("`" + argument + "`"), `the Check in section never sets ${argument}`);
  }
  // Each command's bullet says what the loop does with it.
  const bullet = (command) => checkIn.match(new RegExp("^- \\*\\*`" + command + "`\\*\\*.*(?:\\r?\\n  .*)*", "m"))?.[0] ?? "";
  assert.match(bullet("stop"), /do no work[\s\S]*End the loop[\s\S]*say so/);
  assert.match(bullet("pause"), /do no work[\s\S]*heartbeat/);
  assert.match(bullet("resume"), /carry on/);
});

// How much a loop says on a tick that did nothing is stated once, in standing-session.md: the
// person picks the level on the /loop line, and the host folds the quiet ticks the noop flag marks.
const LEVELS = ["silent", "brief", "full"];

test("standing-session.md defines the quiet tick, the report levels, their default and the noop fold", () => {
  const report = section(standing, "Report");
  assert.ok(report, "standing-session.md has no ## Report section");
  assert.match(report, /\*\*quiet tick\*\*/);
  // A tick that holds something for the person is never quiet, so it reports at every level.
  for (const loud of ["pause", "stop", "first-turn", "*needs you*", "kill switch"]) {
    assert.ok(report.includes(loud), `the Report section never says a ${loud} tick is not quiet`);
  }
  for (const level of LEVELS) {
    assert.match(report, new RegExp("`" + level + "`"), `the Report section never names ${level}`);
  }
  assert.match(report, /else `brief`/, "the Report section names no default level");
  assert.match(report, /`report:<level>`/);
  assert.match(report, /`noop: true`/);
  assert.match(report, /`noop: false`/);
  // The orchestrator owes one report per tick (local ADR 0094 §15).
  assert.match(report, /orchestrator reads `silent` as `brief`/);
  assert.match(standing.match(/^description:.*$/m)?.[0] ?? "", /report:<level>/);
});

test("standing-session.md stays within the 60-line contract body budget", () => {
  const lines = standing.replace(/^---\r?\n[\s\S]*?\r?\n---\r?\n/, "").trim().split(/\r?\n/).length;
  assert.ok(lines <= 60, `standing-session.md body is ${lines} lines`);
});

// The shared contract keeps the titles; how a session is marked with one is Claude Desktop's.
test("standing-session.md keeps the titles and leaves marking to backlog-desktop's mark-session.md", () => {
  assert.equal(section(standing, "Mark"), "", "standing-session.md still has a ## Mark section");
  assert.match(standing, /backlog-desktop\/resources\/mark-session\.md/);
});

test("mark-session.md is a contract: name and description, never applyTo, within 60 lines", () => {
  const frontmatter = mark.match(/^---\r?\n([\s\S]*?)\r?\n---/)?.[1] ?? "";
  assert.match(frontmatter, /^name: mark-session$/m);
  assert.match(frontmatter, /^description: .+$/m);
  assert.doesNotMatch(frontmatter, /applyTo/);
  const lines = mark.replace(/^---\r?\n[\s\S]*?\r?\n---\r?\n/, "").trim().split(/\r?\n/).length;
  assert.ok(lines <= 60, `mark-session.md body is ${lines} lines`);
  for (const step of ["Title", "File", "Pin"]) assert.match(mark, new RegExp("\\*\\*" + step + "\\*\\*"));
  assert.match(mark, /`Agents`/);
  // Another plugin's skill marks only where backlog-desktop is loaded, and says nothing where it is not.
  assert.match(mark, /`backlog-desktop` is loaded[\s\S]*skips the mark silently/);
});

for (const { plugin, name, text } of loopStarted) {
  const body = text.replace(/^---\r?\n[\s\S]*?\r?\n---\r?\n/, "").replace(/^\s*\r?\n/, "");

  test(`${name} is started under /loop, so the Skill tool may invoke it`, () => {
    const frontmatter = text.match(/^---\r?\n([\s\S]*?)\r?\n---/)?.[1] ?? "";
    assert.doesNotMatch(frontmatter, /^disable-model-invocation:\s*true\s*$/m);
  });

  // A long-running agent has a title (icon, ALL CAPS) in standing-session.md.
  test(`${name} has its title in standing-session.md`, () => {
    assert.match(text, new RegExp(STANDING));
    const row = rowOf(name);
    assert.ok(row, `standing-session.md has no row for ${name}`);
    const [icon, ...words] = row[1].split(" ");
    assert.match(icon, /\p{Extended_Pictographic}/u);
    assert.equal(words.join(" "), words.join(" ").toUpperCase());
  });

  // Marking (title, Agents section, pin) is Claude Desktop's: a herdr skill never marks or asks the
  // person to pin; a skill that also runs in Claude Desktop marks per mark-session.md, and one of
  // another plugin only where backlog-desktop is loaded.
  if (plugin === "backlog-herdr") {
    test(`${name} marks nothing and asks for no pin: herdr has no session-title, section or pin tool`, () => {
      assert.doesNotMatch(body, new RegExp(MARK));
      assert.doesNotMatch(body, /#mark\b/);
      assert.doesNotMatch(body, /no title, section or pin tool|pins this tab yourself|say once that the person (pins|starts)/);
    });
  } else {
    test(`${name} marks its Claude Desktop session per backlog-desktop's mark-session.md`, () => {
      assert.match(body, new RegExp(MARK));
      assert.doesNotMatch(body, new RegExp(STANDING + "#mark"));
      if (plugin !== "backlog-desktop") {
        assert.match(body, /`backlog-desktop` loaded/, `${name} marks without checking backlog-desktop is loaded`);
        assert.match(text, /`\.\.\/\.\.\/\.\.\/backlog-desktop\/`[\s\S]*`\.\.\/\.\.\/\.\.\/\.\.\/backlog-desktop\/`/, `${name} never says where backlog-desktop/ resolves`);
      }
    });
  }

  // Every tick opens with a check-in, so the person's pause, resume or stop reaches the loop.
  test(`${name} checks in first on every tick, as the kind check_in accepts, or never without one`, () => {
    if (rowOf(name) && rowOf(name)[2] === undefined) {
      // No kind: standing-session.md says such a loop never checks in, so it must not try.
      assert.match(standing, /A row with no kind never checks in/);
      assert.doesNotMatch(body, /`check_in`|#check-in/);
      return;
    }
    const kind = rowOf(name)?.[2];
    assert.ok(["dispatcher", "brain-tender", "project-manager"].includes(kind), `${name}'s kind is ${kind}`);
    const steps = body.split(/^## /m).find((part) => /^Each (tick|turn)\r?\n/.test(part)) ?? "";
    const first = steps.match(/^(\d+)\. \*\*([^*]+)\*\*(.*)$/m);
    assert.ok(first, `${name} has no numbered step`);
    assert.equal(first[2].trim().replace(/\.$/, ""), "Check in");
    assert.match(steps, new RegExp(STANDING + "#check-in"));
    // The host substitutes the session's own id, the one check_in keys a loop by.
    assert.match(steps, /\$\{CLAUDE_SESSION_ID\}/);
  });

  // The report level lives in standing-session.md alone; a skill points at it and copies none of it
  // (one backticked word may be a field of its own, as dispatch-sessions' `brief`).
  test(`${name} reports a quiet tick per standing-session.md#report and restates no level`, () => {
    assert.match(body, new RegExp(STANDING + "#report"));
    const named = LEVELS.filter((level) => new RegExp("`" + level + "`").test(body));
    assert.ok(named.length < 2, `${name} restates the report levels: ${named}`);
    assert.doesNotMatch(body, /report:<|noop/, `${name} restates the report rule`);
  });

  // A Manager's wait reaches Backlog far more often than a tick, so it is a check-in too.
  if (name === "dispatch-sessions") {
    test("dispatch-sessions arms its wait with its own session id", () => {
      assert.match(body, /node assets\/wait-requests\.mjs --session \$\{CLAUDE_SESSION_ID\}/);
    });

    // The app answers room against the Manager's own limits (local ADR 0094 §13), so the check-in
    // carries them, and the skill measures a figure itself only when the answer cannot.
    const step = (n) => body.match(new RegExp("^" + n + "\\. \\*\\*[\\s\\S]*?(?=^\\d+\\. \\*\\*|^## )", "m"))?.[0] ?? "";

    test("dispatch-sessions sends its arguments as the check_in limits", () => {
      const checkIn = step(1);
      for (const [limit, argument] of [
        ["maxSessions", "sessions"],
        ["maxUsagePercent", "usage"],
        ["maxCpuPercent", "cpu"],
        ["minFreeMemoryGb", "memory"],
      ]) {
        assert.match(checkIn, new RegExp("`" + limit + "` `" + argument + "`"), `step 1 never sends ${limit} as ${argument}`);
      }
      assert.match(checkIn, /`holding` if a limit held the last queue/);
    });

    test("dispatch-sessions reads room from the check-in answer's capacity", () => {
      const capacity = step(6);
      assert.match(capacity, /`capacity`/);
      assert.match(capacity, /`hasRoom: false`/);
      assert.match(capacity, /step 1/);
      // A start made since that answer counts against `sessions`.
      assert.match(capacity, /start[\s\S]*since[\s\S]*`sessions`/);
    });

    test("dispatch-sessions cards a request on a turn the person did not type", () => {
      // Claude Desktop refuses a user_asked start on an automated turn, and a claim's lease is 2 minutes.
      const dispatch = step(7);
      assert.match(dispatch, /Only a turn the person typed starts/);
      assert.match(dispatch, /claim nothing/);
      assert.match(dispatch, /`initiation: own_initiative`/);
      assert.match(dispatch, /`proposal_id`/);
      // A card's session, once it exists, is claimed and reported, never left Requested.
      const queue = step(5);
      assert.match(queue, /\*\*Cards\*\*[\s\S]*`claim_session_request`[\s\S]*`started`/);
      assert.match(queue, /`dismiss_task`/);
      assert.match(step(6), /open cards/);
    });

    test("dispatch-sessions measures a figure itself only as the fallback", () => {
      const capacity = step(6);
      const fallback = capacity.search(/no `capacity`/);
      assert.ok(fallback >= 0, "step 6 never names the no-capacity fallback");
      // The MCP serializer omits a null property, so an unmeasured figure arrives absent, not `null`.
      assert.match(capacity, /absent or `null`/);
      for (const [probe, figure] of [
        ["list_sessions", "workingSessions"],
        ["get_usage", "planUsagePercent"],
        ["capacity.ps1", "cpuPercent"],
        ["capacity.ps1", "freeMemoryGb"],
      ]) {
        const at = capacity.indexOf(probe);
        assert.ok(at > fallback, `${probe} is not behind the no-capacity condition`);
        assert.match(capacity, new RegExp("`" + figure + "`"), `step 6 never tags the figure ${figure}`);
      }
      assert.ok(body.indexOf("get_usage") > body.indexOf("no `capacity`"));
      assert.ok(body.indexOf("capacity.ps1") > body.indexOf("no `capacity`"));
    });
  }

  test(`${name} stays within the 40-line SKILL.md body budget`, () => {
    const lines = body.replace(/\s+$/, "").split(/\r?\n/).length;
    assert.ok(lines <= 40, `${name} body is ${lines} lines`);
  });
}
