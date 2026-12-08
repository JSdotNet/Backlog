// Tests for journey-run.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// Each test builds a repository of its own in a temp folder — one scenarios
// file, its profiles, and the PNGs an xUnit run left — and feeds it a result:
// a run is written through devbook's writeRun, and a stale spec, a foreign part
// or label, a relative PNG path out of the repository, and a run of no part write nothing.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

import { journeyRun, readJourney, RefusedError } from './journey-run.mjs';
import { journeySignature } from '../../.devbook/_tools/scenarios/signature.mjs';

const F = '```';
const FILE = '.devbook/domain/work/scenarios.md';
const ADDRESS = `${FILE}#fill-the-backlog`;
const PAGE = `# Scenarios

${F}meta
type: scenarios
${F}

## Fill the backlog

${F}meta
type: scenario
start: desktop:/backlog
${F}

### An item is added
- **When** I add an item
- **Then** it shows

![Added](shot:item-added)

### An item is moved
- **When** I drag it
- **Then** it moves

![Moved](shot:item-moved)
`;
const PROFILES = { default: { portals: { desktop: 'env:JOURNEY_RUN_TEST_UNSET_URL' }, tenant: 'local', flags: {}, settings: {} } };

async function repo(t) {
  const root = await mkdtemp(join(tmpdir(), 'journey-run-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  await mkdir(join(root, '.devbook/domain/work'), { recursive: true });
  await mkdir(join(root, '.devbook/scenarios'), { recursive: true });
  await mkdir(join(root, 'out'), { recursive: true });
  await writeFile(join(root, FILE), PAGE);
  await writeFile(join(root, '.devbook/scenarios/profiles.json'), JSON.stringify(PROFILES));
  for (const name of ['added.png', 'moved.png', 'fail.png']) await writeFile(join(root, 'out', name), name);
  const signature = await journeySignature(await readJourney(root, ADDRESS), root, '.devbook/scenarios');
  return { root, signature };
}

const runFolder = (root) => join(root, '.devbook/domain/work/scenarios/fill-the-backlog');
const result = (signature, extra = {}) => ({ journey: ADDRESS, signature, ranAt: '2026-12-09T10:00:00.000Z', parts: {}, captured: {}, failures: {}, ...extra });

test('a result becomes run.json version 3 with its PNGs, an absent part not-run, under the default profile with no URL resolved', async (t) => {
  const { root, signature } = await repo(t);
  const run = await journeyRun({
    repoRoot: root,
    env: {},
    result: result(signature, {
      parts: { 'an-item-is-added': { outcome: 'failed', durationMs: 1200, failure: { step: 2, message: 'not shown' } } },
      captured: { 'item-added': join(root, 'out/added.png') },
      failures: { 'an-item-is-added': 'out/fail.png' },
    }),
  });
  assert.deepEqual(run.written.sort(), ['fail.an-item-is-added.png', 'item-added.png', 'run.json']);
  const written = JSON.parse(await readFile(join(runFolder(root), 'run.json'), 'utf8'));
  assert.equal(written.version, 3);
  assert.equal(written.journey, ADDRESS);
  assert.equal(written.signature, signature);
  assert.equal(written.profile, 'default');
  assert.deepEqual(written.effectiveConfig, { tenant: 'local', flags: {}, settings: {}, data: [] });
  assert.deepEqual(
    written.parts.map((part) => [part.anchor, part.outcome]),
    [['an-item-is-added', 'failed'], ['an-item-is-moved', 'not-run']],
  );
  assert.deepEqual(written.parts[0].failure, { step: 2, message: 'not shown' });
  assert.equal(written.parts[0].failureShot, 'fail.an-item-is-added.png');
  assert.deepEqual(Object.keys(written.shots), ['item-added']);
  assert.equal(await readFile(join(runFolder(root), 'item-added.png'), 'utf8'), 'added.png');
});

test('SCENARIO_PROFILE overrides the journey, and a profile that does not resolve records no configuration', async (t) => {
  const { root, signature } = await repo(t);
  await journeyRun({ repoRoot: root, env: { SCENARIO_PROFILE: 'other' }, result: result(signature, { parts: { 'an-item-is-moved': { outcome: 'passed' } } }) });
  const written = JSON.parse(await readFile(join(runFolder(root), 'run.json'), 'utf8'));
  assert.equal(written.profile, 'other');
  assert.equal(written.effectiveConfig, null);
});

test('a result that executed no part writes nothing', async (t) => {
  const { root, signature } = await repo(t);
  const run = await journeyRun({ repoRoot: root, env: {}, result: result(signature) });
  assert.match(run.skipped, /executed no part/);
  assert.ok(!existsSync(runFolder(root)));
});

test('a stale signature, a foreign part or label, a bad outcome, and a relative PNG path climbing out of the repository are refused, writing nothing', async (t) => {
  const { root, signature } = await repo(t);
  const passed = { 'an-item-is-added': { outcome: 'passed' } };
  const cases = [
    [result('0000beef', { parts: passed }), /spec is stale/],
    [result(signature, { parts: { 'no-such-part': { outcome: 'passed' } } }), /not a part/],
    [result(signature, { parts: { 'an-item-is-added': { outcome: 'skipped' } } }), /not passed or failed/],
    [result(signature, { parts: passed, captured: { 'no-such-label': 'out/added.png' } }), /not a shot/],
    [result(signature, { parts: passed, captured: { 'item-added': '../outside.png' } }), /outside the repository/],
    [result(signature, { parts: passed, failures: { 'an-item-is-added': '../../x.png' } }), /outside the repository/],
    [result(signature, { parts: passed, journey: `${FILE}#no-such-journey` }), /names no journey/],
  ];
  for (const [given, message] of cases) {
    await assert.rejects(journeyRun({ repoRoot: root, env: {}, result: given }), (error) => error instanceof RefusedError && message.test(error.message));
  }
  assert.ok(!existsSync(runFolder(root)));
});

test('an absolute PNG path outside the repository is copied into the run folder', async (t) => {
  const { root, signature } = await repo(t);
  const outside = await mkdtemp(join(tmpdir(), 'journey-run-shots-'));
  t.after(() => rm(outside, { recursive: true, force: true }));
  await writeFile(join(outside, 'added.png'), 'outside');
  await journeyRun({
    repoRoot: root,
    env: {},
    result: result(signature, { parts: { 'an-item-is-added': { outcome: 'passed' } }, captured: { 'item-added': join(outside, 'added.png') } }),
  });
  assert.equal(await readFile(join(runFolder(root), 'item-added.png'), 'utf8'), 'outside');
});
