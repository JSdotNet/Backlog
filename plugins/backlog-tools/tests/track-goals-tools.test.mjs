// Every backlog tool track-goals names must be one the server has: each backticked snake_case
// name in its SKILL.md matches a tool the server's source declares, so a renamed or misspelt
// tool fails here rather than on a person's tick. A one-word name (`ask`) reads like any other
// word in backticks, so it is not checked.
//   node --test plugins/backlog-tools/tests/track-goals-tools.test.mjs
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { WHERE, tools } from "./backlog-server-source.mjs";

const PLUGIN = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");

const skill = fs.readFileSync(path.join(PLUGIN, "skills", "track-goals", "SKILL.md"), "utf8");
const named = [...new Set([...skill.matchAll(/`([a-z]+(?:_[a-z]+)+)`/g)].map((match) => match[1]))];

test("track-goals reads the goals and iterations through read_iterations", () => {
  assert.ok(named.includes("read_iterations"), `named: ${named.join(", ")}`);
});

test("a waiting ask never quickens the loop, and its reads are capped", () => {
  const paces = [...skill.matchAll(/(\d+) s\b/g)].map((match) => match[1]);
  assert.deepEqual(paces, ["1800"]);
  assert.match(skill, /one `get_answer` per tick, at most \d+ for one `ask`/);
});

for (const name of named) {
  test(`${name}, named by track-goals, is a backlog tool`, () => {
    assert.ok(tools.has(name), `no [McpServerTool] named "${name}" in ${WHERE}`);
  });
}
