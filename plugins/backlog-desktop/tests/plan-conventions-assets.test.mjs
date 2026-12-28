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

const flat = (text) => text.replace(/\s+/g, ' ');
const modesText = lf(read('../backlog-tools/resources/execute-plan/assets/landing-modes.md'));
const planChecks = lf(read('../backlog-tools/resources/execute-plan/assets/plan-checks.md'));
const bothSkills = ['execute-plan/SKILL.md', '../backlog-herdr/skills/execute-plan/SKILL.md'];
/** A section's text from its heading to the next one of its level or higher, on one line. */
const section = (text, heading) => {
  const start = text.indexOf(`\n${heading}\n`);
  assert.ok(start >= 0, heading);
  const body = text.slice(start + heading.length + 2);
  const end = body.search(new RegExp(`^#{2,${heading.indexOf(' ')}} `, 'm'));
  return flat(end < 0 ? body : body.slice(0, end));
};

test('a merged closing pull request retires the plan\'s branch, whatever else exists', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /once a pull request from it into `<base>` has merged, whether or not the branch still exists or another one is open/);
  assert.match(retired, /gh pr list --head <integration> --base <base> --state merged --json number,headRefOid,mergeCommit/);
  assert.match(retired, /A lookup that fails stops the run/);
});

test('a retired branch is never created, cut from or merged into, and is still found once deleted', () => {
  assert.match(section(modesText, '### Retired'), /Never create `<integration>`, cut from it, or merge an entry into it/);
  assert.match(section(modesText, '### Branch'), /Create `<integration>` only when `ls-remote` finds none and it is not retired/);
  assert.match(section(modesText, '## Repository conventions'), /A name also counts as existing when a merged pull request into `<base>` has it as its head/);
});

test('entries after the closing merge land stacked, whatever the request said', () => {
  assert.match(section(modesText, '### Retired'), /The run is stacked from then on\*\*, whatever the request said/);
  for (const skill of bothSkills) {
    assert.match(read(skill), /\*\*Landing\*\*.*a retired `<integration>` makes it \*stacked\*.*\*\*Retired\*\*/, skill);
  }
});

test('retirement is checked at resume, before each dispatch and before each merge', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /at Resume, right before each dispatch, and right before each merge into `<integration>`, after its check watch/);
  assert.match(section(modesText, '### Branch'), /check \*\*Retired\*\* again, then `gh pr ready <n>`/);
  assert.match(section(planChecks, '## Resume'), /First check whether `<integration>` is retired, per \*\*Retired\*\* in `landing-modes.md`/);
  for (const skill of bothSkills) {
    const text = lf(read(skill));
    for (const step of ['Dispatch', 'Land']) {
      const line = text.split('\n').find((candidate) => new RegExp(`^\\d\\. \\*\\*${step}\\b`).test(candidate));
      assert.match(line, /\*\*Retired\*\*/, `${skill} ${step}`);
    }
  }
});

test('an unmerged entry cut from a retired branch moves to the base and waits for the person', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /git rebase --onto origin\/<base> <fork point>/);
  assert.match(retired, /gh pr edit <n> --base <base>/);
  assert.match(retired, /git config branch\.<entry-branch>\.gh-merge-base <base>/);
  assert.match(retired, /`Landed by its caller:` line goes.*`Held for a person:`/);
  assert.match(retired, /stays a draft for the person/);
});

test('a moved entry goes back to draft before anything is pushed or retargeted', () => {
  const retired = section(modesText, '### Retired');
  const steps = ['gh pr ready <n> --undo', 'git rebase --onto', 'git push --force-with-lease', 'gh pr edit <n> --base <base>'].map((step) => retired.indexOf(step));
  assert.ok(steps.every((index) => index >= 0));
  assert.deepEqual(steps, [...steps].sort((a, b) => a - b));
  assert.match(retired, /At once, even while its session works: `gh pr ready <n> --undo`/);
});

test('a move replays the entry\'s own commits only, from the branch as pushed', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /HEAD must equal `origin\/<entry-branch>`/);
  assert.match(retired, /git rev-list --ignore-missing --no-merges HEAD --not <fork point>` must list the same commits with `origin\/<base>` and the `mergeCommit` of every pull request merged into `<integration>` added/);
  assert.match(retired, /gh pr list --base <integration> --state merged --limit 200 --json mergeCommit/);
  assert.match(retired, /`set_blocked`, naming the commits or files, and nothing is pushed/);
  assert.ok(retired.indexOf('git rev-list --ignore-missing') < retired.indexOf('git rebase --onto'));
});

test('every forced push names the entry\'s own branch', () => {
  const pushes = flat(modesText).match(/git push --force-with-lease[^`]*/g);
  assert.equal(pushes.length, 3);
  for (const push of pushes) assert.equal(push, 'git push --force-with-lease origin <entry-branch>');
});

test('with the retired branch gone, each merged entry is tested on its own', () => {
  assert.match(section(modesText, '### Retired'), /When the branch is gone, test each merged entry per \*\*On `<base>`\*\* instead/);
});

test('an entry waiting on leftover work moves only once that work is on the base', () => {
  assert.match(section(modesText, '### Retired'), /not while an `after:` of it is leftover work not yet on `<base>`/);
});

test('an entry moves once, and its children are restacked', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /It has moved when its pull request targets `<base>` and has no `Landed by its caller:` line: never move it again/);
  assert.match(retired, /Restack its children, per \*\*Restack\*\*/);
  assert.match(retired, /neither a pull request nor a session is neither moved nor started/);
});

test('a session told of its new target stays a draft whatever its gate answered', () => {
  assert.match(section(modesText, '### Retired'), /message its session: target `<base>`, keep the `Landed by its caller:` line, and stay a draft whatever a gate answered/);
});

test('a handoff passes the landing the request gave, not what retirement made of it here', () => {
  const handoff = lf(read('../backlog-tools/resources/execute-plan/assets/handoff.md'));
  assert.match(section(handoff, '## Handoff'), /`<landing>` is what the request gave, never the \*stacked\* a retired branch causes here/);
});

test('work merged after the closing merge gets its own closing pull request and holds its dependents', () => {
  const retired = section(modesText, '### Retired');
  assert.match(retired, /git rev-list --no-merges origin\/<integration> --not origin\/<base> <every such headRefOid>/);
  assert.match(retired, /closing pull request of its own.*listing only the entries not on `<base>`/);
  assert.match(retired, /never run again, and their dependents wait until it merges/);
  assert.match(section(modesText, '### Branch'), /is ahead of `<base>` — once retired, only when it holds leftover work/);
  for (const skill of bothSkills) assert.match(read(skill), /Branch mode, or leftover work on a retired branch: open the closing pull request/, skill);
});

test('the sign-off waits for its entries to reach the base, not for the closing merge alone', () => {
  assert.match(section(planChecks, '## Resume'), /the sign-off too, once every closing pull request has merged and each of its `after:` entries is on `<base>`; Done is enough for an entry with no merged pull request in this repository/);
});

test('the app for a manual entry starts where its work is', () => {
  assert.match(section(modesText, '## Manual entries'), /`<integration>` in branch mode or while an `after:` is leftover work \(\*\*Retired\*\*\); otherwise, in stacked mode, `<base>` once every `after:` is on it, else `<entry-branch>`/);
  assert.match(section(modesText, '## Manual entries'), /in branch mode or with leftover work, the closing pull request's link/);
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
