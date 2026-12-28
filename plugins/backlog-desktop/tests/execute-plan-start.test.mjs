// execute-plan is started by another session as well as by the person: a handoff and the app's
// session requests both pass `/backlog-desktop:execute-plan +<tag> <landing>` as a new session's
// prompt. That session invokes it through the Skill tool, which refuses a skill marked
// `disable-model-invocation: true`.
//   node --test plugins/backlog-desktop/tests/execute-plan-start.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const read = (path) => fs.readFileSync(new URL(`../skills/execute-plan/${path}`, import.meta.url), "utf8");
const frontmatter = read("SKILL.md").match(/^---\r?\n([\s\S]*?)\r?\n---/)?.[1] ?? "";

test("a handoff's prompt names a skill the Skill tool may invoke", () => {
  assert.match(read("assets/handoff.md"), /One prompt: `\/backlog-desktop:execute-plan <tag> <landing>`/);
  assert.doesNotMatch(frontmatter, /^disable-model-invocation:\s*true\s*$/m);
});

// A host may list a skill by name alone, so the body repeats what the description says.
test("the description and the body keep a session from starting a plan nobody asked for", () => {
  assert.match(read("SKILL.md"), /^Run only when .*`\/backlog-desktop:execute-plan`.*on any other start, say so and stop\.\r?$/m);
  assert.match(frontmatter, /^description: .*Invoke it only when .*`\/backlog-desktop:execute-plan`.*never on your own initiative/m);
});
