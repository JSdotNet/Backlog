import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';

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

test('a brief carries each line once, and the rule leaves out what a body carries', () => {
  for (const line of LINES) assert.equal(briefed.match(new RegExp(line, 'gm')).length, 1);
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

test('the extension names devbook\'s plan format by version and says where it is read', () => {
  assert.match(extension, /`devbook\.plan@1`/);
  assert.match(extension, /\n## The plan format\n[\s\S]*`resources\/plan\.md`/);
});

test('every reader of a plan goes through the extension', () => {
  for (const skill of ['execute-plan/SKILL.md', '../backlog-herdr/skills/execute-plan/SKILL.md', '../backlog-tools/skills/run-plan-item/SKILL.md', '../backlog-tools/skills/final-check/SKILL.md', '../backlog-tools/skills/catch-up/SKILL.md']) {
    assert.match(read(skill), /resources\/plan-extension\.md/, skill);
  }
});

test('final-check judges the session\'s artifacts and leaves the plan half to devbook\'s plan-check', () => {
  const skill = lf(read('../backlog-tools/skills/final-check/SKILL.md'));
  assert.match(skill, /^disable-model-invocation: true$/m);
  assert.match(skill, /`skills\/plan-check\/SKILL\.md`/);
  assert.match(skill, /never\s+through\s+the\s+Skill\s+tool/);
  assert.match(skill, /read\s+back\s+at\s+its\s+latest\s+version/);
  assert.match(skill, /whether\s+or\s+not\s+a\s+step\s+named\s+it/);
  assert.match(skill, /no\s+such\s+pull\s+request\s+and\s+no\s+code\s+is\s+\*missing\*/);
  assert.match(skill, /None\s+found\s+→\s+the\s+tip\s+is\s+the\s+default\s+branch/);
  assert.match(skill, /Never\s+transition\s+an\s+entry/);
  assert.match(skill, /`resources\/proof\.md`/);
  assert.match(lf(read('../backlog-tools/skills/final-check/resources/proof.md')), /build\.mjs --check --results <manifest> --base <base>/);
  // plan-check's own rules, which a second copy here would drift from.
  assert.doesNotMatch(skill, /merge --ff-only|gh pr checks|gh run list/);
});

test('the source check reads a Brain note as one, and never holds a step on it', () => {
  const checks = lf(read('../backlog-tools/resources/execute-plan/assets/plan-checks.md'));
  const sources = checks.slice(checks.indexOf('\n## Sources'), checks.indexOf('\n## Resume'));
  const row = sources.split('\n').find((line) => line.startsWith('| `#brain:<path>[#anchor]`'));
  assert.ok(row, 'Sources has a row for a Brain note');
  assert.match(row, /`devbook_read_chapter`, `repository` `#brain`.*`backlog-tools\/skills\/run-plan-item\/resources\/brain-notes\.md`.*never in a repository/);
  assert.match(sources, /each `Read first:` reference[^.]*each `devbook:` token[^.]*each Devbook reference `read_item` lists/);
  assert.match(sources, /A Brain note that cannot be read never holds its entry[^.]*graph\s+shows\s+it\s+with\s+the\s+reason/);
  assert.match(sources, /Hold every entry that names any other failed reference/);
  // run-plan-item's half of the same rule.
  assert.match(lf(read('../backlog-tools/skills/run-plan-item/resources/brain-notes.md')), /cannot be read on this device: name it and go on/);
});

test('no plugin names a removed plan skill or its grammar page', () => {
  const plugins = fileURLToPath(new URL('../../', import.meta.url));
  const texts = readdirSync(plugins, { recursive: true })
    .filter((path) => /\.(md|json|mjs|js|tsx?|html)$/.test(path) && !/node_modules|[\\/]tests[\\/]/.test(path));
  assert.ok(texts.length > 50);
  for (const path of texts) {
    assert.doesNotMatch(readFileSync(join(plugins, path), 'utf8'), /\bimport-plan\b|backlog-import-grammar/, path);
  }
});
