import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const read = (path) => readFileSync(new URL(path.startsWith('../') ? `../${path}` : `../skills/${path}`, import.meta.url), 'utf8');
const executePlan = [
  'execute-plan/SKILL.md',
  'execute-plan/assets/landing-modes.md',
  'execute-plan/assets/item-brief.md',
  'execute-plan/assets/handoff.md',
  '../backlog-tools/skills/final-check/SKILL.md',
  '../backlog-tools/resources/repository-conventions.md',
];

test('the defaults stay today\'s branch names', () => {
  const modes = read('../backlog-tools/resources/repository-conventions.md');
  assert.match(modes, /`entryBranch` \| `\{slug\}\/\{id\}`/);
  assert.match(modes, /`integrationBranch` \| `plan\/\{slug\}`/);
});

test('branch names are resolved, never hard-coded, outside the conventions', () => {
  for (const path of executePlan) {
    const text = read(path).replace(/## Repository conventions[\s\S]*?(?=\n## |\n### |$)/, '');
    assert.doesNotMatch(text, /--head (plan\/|<slug>)/, path);
    assert.doesNotMatch(text, /`plan\/<slug>`/, path);
  }
});

test('a build is the repository\'s fact, and no tracker is assumed', () => {
  assert.doesNotMatch(read('execute-plan/assets/landing-modes.md'), /pull-request\.yml/);
  for (const path of executePlan) assert.doesNotMatch(read(path), /jira/i, path);
});

test('entry briefs say how to title the pull request', () => {
  assert.match(read('execute-plan/assets/item-brief.md'), /--title "<title>"/);
});

const lf = (text) => text.replace(/\r\n/g, '\n');
const extension = lf(read('../backlog-tools/resources/plan-extension.md'));
const addsLines = extension.slice(extension.indexOf('## Lines execute-plan adds'), extension.indexOf('\n## Plan item line'));
const [stored, briefed] = [...addsLines.matchAll(/```markdown\n([\s\S]*?)\n```/g)].map((match) => match[1]);
const LINES = [/^Backlog plan item `/m, /^Title this session `/m, /^Ticket: /m, /^Brain notes: `#brain:/m];

test('a step without the lines gets each once in its brief, its own text unchanged', () => {
  for (const line of LINES) assert.doesNotMatch(stored, line);
  const at = LINES.map((line) => briefed.search(line));
  assert.ok(at.every((index) => index > 0));
  assert.deepEqual(at, [...at].sort((a, b) => a - b), 'in the order the extension lists');
  assert.equal(briefed.split('\n\n').filter((block) => !LINES.some((line) => line.test(block))).join('\n\n'), stored);
});

test('the lines restate the step\'s own metadata, as the app\'s run reader reads them', () => {
  const token = (name) => new RegExp(`\`${name}([^\`]+)\``).exec(stored)[1];
  // Backlog.Modules.Sessions/RunEntryMarkers.cs, PlanMarker.
  const marker = /Backlog plan item [`'"]([\w.-]+)[`'"] of plan [`'"]([\w.-]+)[`'"] for `([^`]+)`, after `([^`]+)`/.exec(briefed);
  assert.deepEqual(marker.slice(1), [token('id:'), token('\\+'), token('repo:'), token('after:')]);
  assert.equal(/^Title this session `([^`]+)`/m.exec(briefed)[1], `${token('\\+')}:${/^# (.+)/.exec(stored)[1]}`);
});

test('an imported step carries the first two lines once, and the rule leaves out what a body carries', () => {
  const grammar = lf(read('../backlog-tools/skills/import-plan/assets/backlog-import-grammar.md'));
  const imported = /# 2 - Add the export command\n[\s\S]*?(?=\n# 3 - )/.exec(grammar)[0];
  for (const line of LINES.slice(0, 2)) assert.equal(imported.match(new RegExp(line, 'gm')).length, 1);
  assert.match(addsLines, /\*\*Never twice\.\*\* Leave out each line the step's body already carries, in its older spelling too/);
});

test('both execute-plan skills add the lines to the brief alone', () => {
  for (const skill of ['execute-plan/SKILL.md', '../backlog-herdr/skills/execute-plan/SKILL.md']) {
    assert.match(read(skill), /plan item line, session title, ticket and `#brain:` references the step lacks added .*\*\*Backlog's lines\*\*.*never to the stored step/, skill);
  }
  const brief = lf(read('execute-plan/assets/item-brief.md'));
  assert.match(brief, /`## Lines execute-plan adds` in `backlog-tools\/resources\/plan-extension\.md`/);
  assert.match(brief, /never write them back to the stored step or the plan file/);
  assert.match(brief, /\/backlog-tools:run-plan-item entry `<id>`:\n<entry text>\s*$/);
});

test('run-plan-item runs a step without the lines, and says what it cannot know without the app', () => {
  const skill = read('../backlog-tools/skills/run-plan-item/SKILL.md');
  assert.match(skill, /A step needs neither a plan item line nor a session title line to run/);
  assert.match(skill, /Without the connector, a step with no metadata line and no plan item line/);
  assert.match(skill, /say the plan and what the step waits on are unknown/);
  for (const older of ['backlog-run-plan-item', 'Add the plan name `<tag>` to this session\'s title']) assert.ok(extension.includes(older), older);
});

test('the extension names devbook\'s plan format by version', () => {
  assert.match(extension, /`devbook\.plan@1`/);
});
