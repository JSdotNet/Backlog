// Tests for evidence-run.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// The pure steps — reading a TRX document, matching a `dotnet` selector, and
// folding results into manifest items — are pinned here; the CLI around them
// copies files and calls `build.mjs --print`, and its output is validated by
// devbook's own `evidence-manifest.mjs` wherever it runs.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

import { collectJourneys, dotnetLinks, isJourneyRun, isResultFile, journeyItems, mapResults, outcomeOf, parseTrx, selects } from './evidence-run.mjs';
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
  assert.deepEqual(dotnetLinks(graph), [{ claim: 'a.md#x', selector: 'Shop.Tests.CartTests' }], 'a chapter in two scopes counts once');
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

test('the items make a manifest devbook accepts', () => {
  const { items } = mapResults([{ claim: 'cart.md#empty', selector: 'Shop.Tests.CartTests' }], [{ path: 'tests/shop.trx', results: parseTrx(trx) }]);
  const manifest = { version: 1, branch: 'main', commit: 'abcdef1', ranAt: '2026-12-07T00:00:00Z', depth: 'full', items: [...items, { kind: 'screenshot', path: 'capture/01-pane.png', outcome: 'captured' }] };
  assert.deepEqual(validateManifest(manifest), []);
});

const ADDRESS = '.devbook/domain/work/scenarios.md#fill-the-backlog';
const RAN_AT = '2026-12-09T10:00:00.000Z';
const journeyRunOf = (parts, shots = {}) => ({ version: 3, journey: ADDRESS, signature: 'de19f666', ranAt: RAN_AT, profile: 'default', effectiveConfig: null, parts, shots });

test('a journey run is a run.json in a journey folder beside a scenarios file, and nothing else is', () => {
  assert.ok(isJourneyRun('.devbook/domain/work/scenarios/fill-the-backlog/run.json'));
  assert.ok(isJourneyRun('.devbook/domain/work/scenarios.returns.courier/return-a-parcel/run.json'));
  assert.ok(!isJourneyRun('.devbook/domain/work/scenarios/run.json'));
  assert.ok(!isJourneyRun('.devbook/domain/work/other/fill-the-backlog/run.json'));
  assert.ok(!isJourneyRun('.devbook/arc42/scenarios/fill-the-backlog/run.json'));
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

test('the journey runs under a root are copied below journeys/ at their path and make a manifest devbook accepts', async (t) => {
  const root = await mkdtemp(join(tmpdir(), 'evidence-journeys-'));
  t.after(() => rm(root, { recursive: true, force: true }));
  const source = join(root, '.devbook/domain/work/scenarios/fill-the-backlog');
  await mkdir(source, { recursive: true });
  await writeFile(join(source, 'run.json'), JSON.stringify(journeyRunOf([{ anchor: 'a', outcome: 'passed' }], { added: { file: 'added.png', part: 'a', ranAt: RAN_AT, signature: 'de19f666' } })));
  await writeFile(join(source, 'added.png'), 'png');
  await mkdir(join(root, '.devbook/domain/work/scenarios/old-shape'), { recursive: true });
  await writeFile(join(root, '.devbook/domain/work/scenarios/old-shape/run.json'), JSON.stringify({ version: 2, page: 'x' }));

  const out = join(root, 'out');
  const items = await collectJourneys(root, out);
  const folder = 'journeys/.devbook/domain/work/scenarios/fill-the-backlog';
  assert.deepEqual(items.map((item) => item.path), [`${folder}/run.json`, `${folder}/added.png`]);
  assert.ok(existsSync(join(out, folder, 'run.json')));
  assert.ok(existsSync(join(out, folder, 'added.png')));
  assert.ok(!existsSync(join(out, 'journeys/.devbook/domain/work/scenarios/old-shape')), 'a run not of version 3 is left out');

  const manifest = { version: 1, branch: 'main', commit: 'abcdef1', ranAt: RAN_AT, depth: 'full', items };
  assert.deepEqual(validateManifest(manifest), []);
});
