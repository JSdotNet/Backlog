// Tests for evidence-run.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// The pure steps — reading a TRX document, matching a `dotnet` selector, and
// folding results into manifest items — are pinned here; the CLI around them
// copies files and calls `build.mjs --print`, and its output is validated by
// devbook's own `evidence-manifest.mjs` wherever it runs.

import { spawnSync } from 'node:child_process';
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

import { applyClaims, collectJourneys, dotnetLinks, readClaims, isJourneyRun, journeyEntries, isResultFile, journeyItems, manifestTakesLink, mapResults, outcomeOf, parseTrx, selects, staleReason } from './evidence-run.mjs';
import { parseScenariosFile } from '../../.devbook/_tools/scenarios/parse.mjs';
import { journeySignature } from '../../.devbook/_tools/scenarios/signature.mjs';
import { validateManifest } from '../../.devbook/_tools/devbook-meta/evidence-manifest.mjs';

const trx = `<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
  <Results>
    <UnitTestResult testId="a" testName="Shop.Tests.CartTests.A_cart_starts_empty" outcome="Passed" />
    <UnitTestResult testId="b" testName="A_total_is_never_negative(amount: -1)" outcome="Failed" />
    <UnitTestResult testId="c" testName="Shop.Tests.CartTests.Skipped_one" outcome="NotExecuted" />
  </Results>
  <TestDefinitions>
    <UnitTest name="A_total_is_never_negative(amount: -1)" id="b">
      <TestMethod codeBase="x.dll" className="Shop.Tests.OrderTests" name="A_total_is_never_negative" />
    </UnitTest>
  </TestDefinitions>
</TestRun>`;

test('a TRX outcome is spelled the manifest way, and anything unknown counts as failed', () => {
  assert.equal(outcomeOf('Passed'), 'passed');
  assert.equal(outcomeOf('NotExecuted'), 'skipped');
  assert.equal(outcomeOf('Failed'), 'failed');
  assert.equal(outcomeOf('Error'), 'failed');
  assert.equal(outcomeOf('Timeout'), 'failed');
});

test('each project TRX is read, and the merged one repeating them all is not', () => {
  assert.ok(isResultFile('Backlog.ArchitectureTests_net11.0_x64.trx'));
  assert.ok(!isResultFile('merged-26c9593e5f549af82210829e8dfe1616.trx'));
  assert.ok(!isResultFile('results.xml'));
});

test('a result answers to its testName and to the class and method its definition names', () => {
  const results = parseTrx(trx);
  assert.equal(results.length, 3);
  assert.deepEqual(results[1].names.sort(), ['A_total_is_never_negative', 'Shop.Tests.OrderTests.A_total_is_never_negative']);
  assert.equal(results[1].outcome, 'failed');
});

test('a selector names a test exactly or as a namespace or class prefix followed by a dot', () => {
  assert.ok(selects('Shop.Tests.CartTests', 'Shop.Tests.CartTests.A_cart_starts_empty'));
  assert.ok(selects('Shop.Tests', 'Shop.Tests.CartTests.A_cart_starts_empty'));
  assert.ok(selects('Shop.Tests.CartTests.A_cart_starts_empty', 'Shop.Tests.CartTests.A_cart_starts_empty'));
  assert.ok(!selects('Shop.Tests.Cart', 'Shop.Tests.CartTests.A_cart_starts_empty'));
});

test('only dotnet links of chapters are read from the graph', () => {
  const graph = {
    scopes: {
      '.': {
        graph: {
          elements: {
            nodes: [
              { data: { id: 'a.md#x', type: 'chapter', tests: ['unit:dotnet:Shop.Tests.CartTests', 'e2e:playwright:cart.spec.ts'] } },
              { data: { id: 'a.md', type: 'file', tests: ['unit:dotnet:Ignored'] } },
              { data: { id: 'b.md#y', type: 'chapter' } },
            ],
            edges: [],
          },
        },
      },
    },
  };
  graph.scopes['.devbook/domain'] = graph.scopes['.'];
  assert.deepEqual(dotnetLinks(graph), [{ claim: 'a.md#x', selector: 'Shop.Tests.CartTests', entry: 'unit:dotnet:Shop.Tests.CartTests' }], 'a chapter in two scopes counts once');
});

test("a journey class's derived e2e entry is left to the journey's run, and every other dotnet link is read", () => {
  const graph = {
    scopes: {
      '.': {
        graph: {
          elements: {
            nodes: [
              { data: { id: 'a.md#x', type: 'chapter', tests: ['integration:dotnet:Shop.Tests.CartTests', 'e2e:dotnet:Shop.E2E.Journeys.BuyJourney', 'e2e:dotnet:Shop.E2E.CartPageTests'] } },
            ],
            edges: [],
          },
        },
      },
    },
  };
  assert.deepEqual(dotnetLinks(graph, new Set(['e2e:dotnet:Shop.E2E.Journeys.BuyJourney'])), [
    { claim: 'a.md#x', selector: 'Shop.Tests.CartTests', entry: 'integration:dotnet:Shop.Tests.CartTests' },
    { claim: 'a.md#x', selector: 'Shop.E2E.CartPageTests', entry: 'e2e:dotnet:Shop.E2E.CartPageTests' },
  ]);
});

test('one selector linked at two levels is two links', () => {
  const nodes = [{ data: { id: 'a.md#x', type: 'chapter', tests: ['unit:dotnet:Shop.CartTests', 'seam:dotnet:Shop.CartTests'] } }];
  assert.deepEqual(dotnetLinks({ scopes: { '.': { graph: { elements: { nodes } } } } }).map((link) => link.entry), ['unit:dotnet:Shop.CartTests', 'seam:dotnet:Shop.CartTests']);
});

test('the derived journey entries are the [Journey] classes under the root, build output left out', async (t) => {
  const root = await mkdtemp(join(tmpdir(), 'evidence-journeys-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  const journey = 'namespace Shop.E2E.Journeys;\n\n[Journey(".devbook/domain/shop/scenarios.md#buy", "0123abcd")]\npublic sealed class BuyJourney { }\n';
  await mkdir(join(root, 'tests', 'Shop.E2E', 'Journeys'), { recursive: true });
  await writeFile(join(root, 'tests', 'Shop.E2E', 'Journeys', 'BuyJourney.cs'), journey);
  await mkdir(join(root, 'tests', 'Shop.E2E', 'obj'), { recursive: true });
  await writeFile(join(root, 'tests', 'Shop.E2E', 'obj', 'Copy.cs'), journey.replace('BuyJourney', 'CopyJourney'));
  await writeFile(join(root, 'tests', 'Shop.E2E', 'CartPageTests.cs'), 'namespace Shop.E2E;\npublic sealed class CartPageTests { }\n');
  assert.deepEqual([...(await journeyEntries(root))], ['e2e:dotnet:Shop.E2E.Journeys.BuyJourney']);
});

test('results fold into one item per claim, file and outcome, a failure kept beside a pass, and unanswered links are named', () => {
  const files = [{ path: 'tests/shop.trx', results: parseTrx(trx) }];
  const links = [
    { claim: 'cart.md#empty', selector: 'Shop.Tests.CartTests' },
    { claim: 'order.md#total', selector: 'Shop.Tests.OrderTests.A_total_is_never_negative' },
    { claim: 'order.md#gone', selector: 'Shop.Tests.Missing' },
  ];
  const { items, unanswered } = mapResults(links, files);
  assert.deepEqual(items, [
    { claim: 'cart.md#empty', kind: 'test', path: 'tests/shop.trx', outcome: 'passed' },
    { claim: 'cart.md#empty', kind: 'test', path: 'tests/shop.trx', outcome: 'skipped' },
    { claim: 'order.md#total', kind: 'test', path: 'tests/shop.trx', outcome: 'failed' },
  ]);
  assert.deepEqual(unanswered, ['order.md#gone Shop.Tests.Missing']);
});

test('where the manifest takes a link, each item names the tests entry it answers', () => {
  const files = [{ path: 'tests/shop.trx', results: parseTrx(trx) }];
  const links = [
    { claim: 'cart.md#empty', selector: 'Shop.Tests.CartTests.A_cart_starts_empty', entry: 'unit:dotnet:Shop.Tests.CartTests.A_cart_starts_empty' },
    { claim: 'cart.md#empty', selector: 'Shop.Tests', entry: 'seam:dotnet:Shop.Tests' },
  ];
  assert.deepEqual(mapResults(links, files, { withLink: true }).items.map((item) => `${item.link} ${item.outcome}`), [
    'unit:dotnet:Shop.Tests.CartTests.A_cart_starts_empty passed',
    'seam:dotnet:Shop.Tests passed',
    'seam:dotnet:Shop.Tests failed',
    'seam:dotnet:Shop.Tests skipped',
  ]);
  assert.ok(mapResults(links, files).items.every((item) => !('link' in item)));
});

test('an item carries a link only where the vendored manifest accepts one', () => {
  const [item] = mapResults([{ claim: 'cart.md#empty', selector: 'Shop.Tests.CartTests', entry: 'unit:dotnet:Shop.Tests.CartTests' }], [{ path: 'tests/shop.trx', results: parseTrx(trx) }], { withLink: manifestTakesLink() }).items;
  assert.deepEqual(validateManifest({ version: 1, branch: 'main', commit: 'abcdef1', ranAt: '2026-12-07T00:00:00Z', depth: 'full', items: [item] }), []);
  assert.equal(manifestTakesLink(() => []), true);
  assert.equal(manifestTakesLink(() => ['items[0]: unknown field `link`']), false);
});

test('the items make a manifest devbook accepts', () => {
  const { items } = mapResults([{ claim: 'cart.md#empty', selector: 'Shop.Tests.CartTests' }], [{ path: 'tests/shop.trx', results: parseTrx(trx) }]);
  const manifest = { version: 1, branch: 'main', commit: 'abcdef1', ranAt: '2026-12-07T00:00:00Z', depth: 'full', items: [...items, { kind: 'screenshot', path: 'capture/01-pane.png', outcome: 'captured' }] };
  assert.deepEqual(validateManifest(manifest), []);
});

test('a claims file gives each picture it names that chapter as its claim, and leaves the rest without one', () => {
  const pictures = [
    { source: 'screenshots/01-pane.png', item: { kind: 'screenshot', path: 'capture/01-pane.png', outcome: 'captured' } },
    { source: 'screenshots/02-error.png', item: { kind: 'screenshot', path: 'capture/02-error.png', outcome: 'captured' } },
  ];
  const items = applyClaims(pictures, { 'screenshots/01-pane.png': '.devbook/domain/work/requirements.md#an-entry-is-added' });
  assert.deepEqual(items, [
    { claim: '.devbook/domain/work/requirements.md#an-entry-is-added', kind: 'screenshot', path: 'capture/01-pane.png', outcome: 'captured' },
    { kind: 'screenshot', path: 'capture/02-error.png', outcome: 'captured' },
  ]);
  const manifest = { version: 1, branch: 'main', commit: 'abcdef1', ranAt: '2026-12-07T00:00:00Z', depth: 'full', items };
  assert.deepEqual(validateManifest(manifest), []);
});

test('a claims path is matched with either slash or a leading ./, and one that names no picture is an error', () => {
  const pictures = [{ source: 'sequence/add/01-open.png', item: { kind: 'screenshot', path: 'capture/sequence/add/01-open.png', outcome: 'captured' } }];
  assert.equal(applyClaims(pictures, { 'sequence\\add\\01-open.png': 'a.md#b' })[0].claim, 'a.md#b');
  assert.equal(applyClaims(pictures, { './sequence/add/01-open.png': 'a.md#b' })[0].claim, 'a.md#b');
  assert.throws(() => applyClaims(pictures, { 'sequence/add/01-open.png': 'a.md#b', 'screenshots/gone.png': 'a.md#c' }), /screenshots\/gone\.png.*no picture/);
});

test('a claims file is a JSON object from a path to a non-empty address, and anything else is refused', () => {
  assert.deepEqual(readClaims('{"a.png":" x.md#y "}', 'claims.json'), { 'a.png': 'x.md#y' });
  assert.throws(() => readClaims('[]', 'claims.json'), /claims\.json.*JSON object/);
  assert.throws(() => readClaims('{"a.png":""}', 'claims.json'), /a\.png.*chapter address/);
  assert.throws(() => readClaims('{"a.png":3}', 'claims.json'), /a\.png.*chapter address/);
  assert.throws(() => readClaims('not json', 'claims.json'), /claims\.json/);
});

test('the CLI keeps each picture at its path, claims the one --claims names, and refuses a claims path with no picture', async (t) => {
  const repo = fileURLToPath(new URL('../..', import.meta.url));
  await mkdir(join(repo, '.evidence'), { recursive: true });
  const work = await mkdtemp(join(repo, '.evidence', 'claims-test-'));
  t.after(() => rm(work, { recursive: true, force: true }));
  for (const folder of ['screenshots', 'sequence/add']) {
    await mkdir(join(work, 'capture', folder), { recursive: true });
    await writeFile(join(work, 'capture', folder, '01-pane.png'), `the ${folder} frame`);
  }
  const run = async (claims, out) => {
    const file = join(work, `${out}.json`);
    await writeFile(file, JSON.stringify(claims));
    return spawnSync(process.execPath, ['tools/devbook/evidence-run.mjs', '--out', relative(repo, join(work, out)), '--capture', relative(repo, join(work, 'capture')), '--claims', relative(repo, file), '--branch', 'test', '--depth', 'targeted'], { cwd: repo, encoding: 'utf8' });
  };

  const ok = await run({ 'screenshots/01-pane.png': '.devbook/ai/03-test.md' }, 'ok');
  assert.equal(ok.status, 0, ok.stderr);
  const manifest = JSON.parse(await readFile(join(work, 'ok', 'manifest.json'), 'utf8'));
  assert.deepEqual(manifest.items, [
    { claim: '.devbook/ai/03-test.md', kind: 'screenshot', path: 'capture/screenshots/01-pane.png', outcome: 'captured' },
    { kind: 'screenshot', path: 'capture/sequence/add/01-pane.png', outcome: 'captured' },
  ]);
  assert.equal(await readFile(join(work, 'ok', 'capture/screenshots/01-pane.png'), 'utf8'), 'the screenshots frame');
  assert.deepEqual(validateManifest(manifest), []);

  const refused = await run({ 'screenshots/02-gone.png': '.devbook/ai/03-test.md' }, 'refused');
  assert.equal(refused.status, 1);
  assert.match(refused.stderr, /screenshots\/02-gone\.png.*no picture/);
  assert.ok(!existsSync(join(work, 'refused', 'manifest.json')));
  assert.ok(!existsSync(join(work, 'refused', 'capture')));
});

const ADDRESS = '.devbook/domain/work/scenarios.md#fill-the-backlog';
const RAN_AT = '2026-12-09T10:00:00.000Z';
const journeyRunOf = (parts, shots = {}) => ({ version: 3, journey: ADDRESS, signature: 'de19f666', ranAt: RAN_AT, profile: 'default', effectiveConfig: null, parts, shots });

test('a journey run is a run.json in a journey folder beside a scenarios file, and nothing else is', () => {
  assert.ok(isJourneyRun('.devbook/domain/work/scenarios/fill-the-backlog/run.json'));
  assert.ok(isJourneyRun('.devbook/domain/work/scenarios.returns.courier/return-a-parcel/run.json'));
  assert.ok(!isJourneyRun('.devbook/domain/work/scenarios/run.json'));
  assert.ok(!isJourneyRun('.devbook/domain/work/other/fill-the-backlog/run.json'));
  assert.ok(!isJourneyRun('.devbook/architecture/scenarios/fill-the-backlog/run.json'));
});

test('a journey run reads failed when a part failed, skipped when one did not run, else passed', () => {
  const folder = 'journeys/.devbook/domain/work/scenarios/fill-the-backlog';
  const outcome = (parts) => journeyItems(journeyRunOf(parts), folder)[0].outcome;
  assert.equal(outcome([{ anchor: 'a', outcome: 'passed' }, { anchor: 'b', outcome: 'passed' }]), 'passed');
  assert.equal(outcome([{ anchor: 'a', outcome: 'passed' }, { anchor: 'b', outcome: 'not-run' }]), 'skipped');
  assert.equal(outcome([{ anchor: 'a', outcome: 'failed' }, { anchor: 'b', outcome: 'not-run' }]), 'failed');
});

test('a journey run gives its run, each shot this run took, and each failure screenshot, all claiming the journey', () => {
  const folder = 'journeys/.devbook/domain/work/scenarios/fill-the-backlog';
  const run = journeyRunOf(
    [{ anchor: 'a', outcome: 'passed' }, { anchor: 'b', outcome: 'failed', failureShot: 'fail.b.png' }],
    {
      added: { file: 'added.png', part: 'a', ranAt: RAN_AT, signature: 'de19f666' },
      older: { file: 'older.png', part: 'b', ranAt: '2026-11-01T00:00:00.000Z', signature: 'de19f666' },
      gone: { file: 'gone.png', part: 'a', ranAt: RAN_AT, signature: 'de19f666' },
    },
  );
  assert.deepEqual(journeyItems(run, folder, (name) => name !== 'gone.png'), [
    { claim: ADDRESS, kind: 'journey', path: `${folder}/run.json`, outcome: 'failed' },
    { claim: ADDRESS, kind: 'screenshot', path: `${folder}/added.png`, outcome: 'captured' },
    { claim: ADDRESS, kind: 'screenshot', path: `${folder}/fail.b.png`, outcome: 'failed' },
  ]);
});

const F = '```';
const SCENARIOS = `# Scenarios

${F}meta
type: scenarios
${F}

## Fill the backlog

${F}meta
type: scenario
${F}

### An item is added
- **When** I add an item

![Added](shot:added)
`;

/** A worktree holding the journey, and a carried root below it holding runs of it. */
async function carried(t) {
  const root = await mkdtemp(join(tmpdir(), 'evidence-journeys-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  await mkdir(join(root, '.devbook/domain/work'), { recursive: true });
  await writeFile(join(root, '.devbook/domain/work/scenarios.md'), SCENARIOS);
  const journey = parseScenariosFile(SCENARIOS, '.devbook/domain/work/scenarios.md').journeys[0];
  const signature = await journeySignature(journey, root, '.devbook/scenarios');
  const put = async (name, run, pictures = []) => {
    const folder = join(root, 'carried/.devbook/domain/work/scenarios', name);
    await mkdir(folder, { recursive: true });
    await writeFile(join(folder, 'run.json'), JSON.stringify(run));
    for (const picture of pictures) await writeFile(join(folder, picture), 'png');
  };
  return { root, signature, put };
}

test('a journey run with no part reads skipped', () => {
  assert.equal(journeyItems(journeyRunOf([]), 'journeys/x')[0].outcome, 'skipped');
});

test('the journey runs under a root are copied below journeys/ at their path and make a manifest devbook accepts', async (t) => {
  const { root, signature, put } = await carried(t);
  await put('fill-the-backlog', { ...journeyRunOf([{ anchor: 'an-item-is-added', outcome: 'passed' }], { added: { file: 'added.png', part: 'an-item-is-added', ranAt: RAN_AT, signature } }), signature }, ['added.png']);
  await put('old-shape', { version: 2, page: 'x' });

  const out = join(root, 'out');
  const items = await collectJourneys(join(root, 'carried'), out, root);
  const folder = 'journeys/.devbook/domain/work/scenarios/fill-the-backlog';
  assert.deepEqual(items.map((item) => item.path), [`${folder}/run.json`, `${folder}/added.png`]);
  assert.ok(existsSync(join(out, folder, 'run.json')));
  assert.ok(existsSync(join(out, folder, 'added.png')));
  assert.ok(!existsSync(join(out, 'journeys/.devbook/domain/work/scenarios/old-shape')), 'a run not of version 3 is left out');

  const manifest = { version: 1, branch: 'main', commit: 'abcdef1', ranAt: RAN_AT, depth: 'full', items };
  assert.deepEqual(validateManifest(manifest), []);
});

test('a carried run of an edited journey, or of one that is gone, is left out with its reason', async (t) => {
  const { root, signature, put } = await carried(t);
  const passed = [{ anchor: 'an-item-is-added', outcome: 'passed' }];
  await put('fill-the-backlog', { ...journeyRunOf(passed), signature: '0000beef' });
  await put('gone-journey', { ...journeyRunOf(passed), journey: '.devbook/domain/work/scenarios.md#gone-journey', signature });
  assert.match(await staleReason({ journey: ADDRESS, signature: '0000beef' }, root), new RegExp(`the journey's is now ${signature}`));
  assert.match(await staleReason({ journey: '.devbook/domain/work/scenarios.md#gone-journey', signature }, root), /no longer a journey/);
  assert.equal(await staleReason({ journey: ADDRESS, signature }, root), null);

  const out = join(root, 'out');
  assert.deepEqual(await collectJourneys(join(root, 'carried'), out, root), []);
  assert.ok(!existsSync(join(out, 'journeys')));
});
