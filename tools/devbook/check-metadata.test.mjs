// Tests for check-metadata.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// Two kinds of case. The first reads this repository's own corpus and asserts
// the gate is green on it, because a gate that is red the day it lands gets
// switched off rather than obeyed. The rest build a throwaway knowledge folder
// in a temp directory and assert the gate is red for exactly one reason at a
// time, which is the only way to tell "catches a bad rating" apart from
// "catches everything".
//
// The fixtures are devbook contract 38's: a `tech/` or `ai/` block states a
// `rating`, and no other folder carries a status at all.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, mkdir, readFile, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import {
    checkCommentLinks,
    checkRepository,
    commentLinks,
    formatReport,
    indexTestIds,
    indexTestSources,
    placementVocabulary,
    AI_PLACEMENT_FIELDS,
    DEVBOOK_FOLDERS
} from './check-metadata.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const REPO = resolve(HERE, '..', '..');
const SCRIPT = join(HERE, 'check-metadata.mjs');

/** A fenced ```meta block, built from `key: value` pairs. */
function meta(fields) {
    const body = Object.entries(fields).map(([key, value]) => `${key}: ${value}`).join('\n');
    return ['```meta', body, '```'].join('\n');
}

/** A document with a valid file-level block and one chapter carrying `fields`. */
function chapter(fileFields, chapterFields) {
    return [
        '# Fixture',
        '',
        meta(fileFields),
        '',
        '## A chapter',
        '',
        meta(chapterFields),
        ''
    ].join('\n');
}

/**
 * Run the check over a throwaway repository holding a single document, and
 * return its result. `relPath` decides which folder rules apply, so it has to
 * start with one of the knowledge folders.
 */
async function checkFixture(relPath, markdown, options) {
    const root = await mkdtemp(join(tmpdir(), 'devbook-check-'));
    try {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, markdown, 'utf8');
        return await checkRepository(root, options);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
}

/** The blocking findings as one string, for a failure message or a match. */
function blockingText(result) {
    return result.blocking.map((finding) => `${finding.path}: ${finding.message}`).join('\n');
}

test('the repository corpus passes', async () => {
    const result = await checkRepository(REPO);

    assert.equal(
        result.blocking.length,
        0,
        `The devbook corpus has blocking metadata findings:\n${blockingText(result)}`
    );
    assert.ok(result.files > 0, 'The check scanned no files at all, so it is passing on nothing.');
    assert.ok(
        result.folders.every((folder) => folder.files > 0),
        'A knowledge folder was discovered but scanned no files, so the walker is skipping something.'
    );
    assert.deepEqual(
        result.folders.map((folder) => folder.folder).sort(),
        [...DEVBOOK_FOLDERS].sort(),
        'This repository keeps every devbook folder under .devbook/, '
        + 'so all of them have to be scanned. A gate that quietly covers fewer is the defect '
        + 'issue #241 is about.'
    );
});

test('a .devbook/ chapter is judged by the installed checker', async () => {
    // The `.devbook/` layout is validated by the materialized devbook checker, whose
    // schema the corpus is written against: a `context`/`setting` pair is valid.
    const current = await checkFixture(
        '.devbook/domain/sample/context.md',
        chapter({ type: 'context' }, { type: 'setting', key: 'sample.json', scope: 'user', default: '1' })
    );
    assert.equal(current.blocking.length, 0, blockingText(current));
    assert.deepEqual(current.folders.map((folder) => folder.folder), ['.devbook/domain']);

    // An unrecognized field is promoted to blocking.
    const unknown = await checkFixture(
        '.devbook/design/sample.md',
        chapter({ type: 'guideline' }, { owner: 'nobody' })
    );
    assert.ok(unknown.blocking.length >= 1, blockingText(unknown));
    assert.match(blockingText(unknown), /unrecognized field `owner`/);

    // And a rating outside the folder's ladder blocks.
    const bad = await checkFixture(
        '.devbook/tech/sample.md',
        chapter({ rating: 'adopted', type: 'library' }, { rating: 'idea', type: 'library' })
    );
    assert.ok(bad.blocking.length >= 1, blockingText(bad));
    assert.match(blockingText(bad), /"idea"/);
});

test('an adopted folder that holds nothing is an error, not a silent pass', async () => {
    // `result.folders` carries every folder present on disk, empty included, so
    // the corpus assertion above can actually fail. Dropping empty entries is
    // what would let a renamed or unreadable folder go quietly ungated.
    const root = await mkdtemp(join(tmpdir(), 'devbook-check-'));
    try {
        await mkdir(join(root, '.devbook', 'domain', 'sample'), { recursive: true });
        await writeFile(
            join(root, '.devbook', 'domain', 'sample', 'features.md'),
            chapter({ type: 'features' }, { type: 'feature' }),
            'utf8'
        );
        await mkdir(join(root, '.devbook', 'design'), { recursive: true });

        const result = await checkRepository(root);
        assert.deepEqual(result.folders.map((folder) => folder.folder), ['.devbook/domain', '.devbook/design']);
        assert.equal(result.folders.find((folder) => folder.folder === '.devbook/design').files, 0);

        const run = spawnSync(process.execPath, [SCRIPT, '--root', root], { encoding: 'utf8' });
        assert.equal(run.status, 2, `${run.stdout}${run.stderr}`);
        assert.match(`${run.stdout}${run.stderr}`, /exists but holds no Markdown/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('a rating outside the ladder blocks, naming the value and the list', async () => {
    const result = await checkFixture(
        '.devbook/tech/sample.md',
        chapter({ rating: 'adopted', type: 'library' }, { rating: 'idea', type: 'library' })
    );

    assert.equal(result.blocking.length, 1, blockingText(result));
    const [finding] = result.blocking;
    assert.equal(finding.path, '.devbook/tech/sample.md');
    assert.match(finding.message, /## A chapter/);
    assert.match(finding.message, /[(]line 8[)]/);
    assert.match(finding.message, /"idea"/);
    assert.match(finding.message, /candidate, trial, adopted, hold, retired/);
});

test('a status blocks in every folder, naming the migration that deletes it', async () => {
    // Contract 38 took workflow state off the chapter: `status` is no field of
    // any folder now, and a `tech/` or `ai/` rating is spelled `rating`.
    for (const relPath of ['.devbook/domain/sample/features.md', '.devbook/design/sample.md', '.devbook/tech/sample.md']) {
        const result = await checkFixture(relPath, chapter({}, { status: 'draft' }));
        assert.ok(result.blocking.length >= 1, `${relPath}: ${blockingText(result)}`);
        assert.match(blockingText(result), /038-workflow-state-leaves-the-chapter/, relPath);
    }
});

test('a rating outside tech/ and ai/ blocks', async () => {
    // Only those two folders rate anything; a rating borrowed into `design/` is
    // the mistake one shared list would wave through.
    const design = await checkFixture(
        '.devbook/design/sample.md',
        chapter({ type: 'guideline' }, { rating: 'adopted' })
    );
    assert.ok(design.blocking.length >= 1, blockingText(design));
    assert.match(blockingText(design), /rating/);
});

test('a root-level folder is not a devbook folder and is not gated', async () => {
    // This repository left the root layout (local ADR 0089 §2), and the
    // predecessor generator that validated `.domain/`, `.arc42/`, `.tech/` and
    // `.design/` is gone. A stray root-level folder is somebody's own: invalid
    // metadata in it blocks nothing.
    for (const relPath of ['.backlog/sample.md', '.domain/sample/features.md', '.design/sample.md']) {
        const result = await checkFixture(
            relPath,
            chapter({ status: 'draft' }, { status: 'not-a-status' })
        );
        assert.equal(result.blocking.length, 0, `${relPath}: ${blockingText(result)}`);
        assert.deepEqual(result.folders, [], relPath);
    }
});

test('a bad type value blocks', async () => {
    const result = await checkFixture(
        '.devbook/domain/sample/model.md',
        chapter({ type: 'model' }, { type: 'widget' })
    );

    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /type "widget"/);
});

test('an unrecognized field blocks', async () => {
    // `validateDocument` reports this at warning severity. It is promoted here
    // because a field the schema does not know is the same class of defect as a
    // value the schema does not know, and that class is what this gate is for.
    const result = await checkFixture(
        '.devbook/design/sample.md',
        chapter({ type: 'guideline' }, { owner: 'nobody' })
    );

    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /unrecognized field `owner`/);
});

test('the report names every folder it scanned and what it found', async () => {
    const result = await checkRepository(REPO);
    const report = formatReport(result);

    for (const folder of result.folders) {
        assert.ok(
            report.includes(folder.folder),
            `The report does not name ${folder.folder}:\n${report}`
        );
    }
    assert.match(report, /files/);
    assert.match(report, /blocking/i);
});

test('the command exits 0 on this repository and 1 on a violation', async () => {
    const clean = spawnSync(process.execPath, [SCRIPT, '--root', REPO], { encoding: 'utf8' });
    assert.equal(clean.status, 0, `${clean.stdout}${clean.stderr}`);

    const root = await mkdtemp(join(tmpdir(), 'devbook-check-'));
    try {
        await mkdir(join(root, '.devbook', 'tech'), { recursive: true });
        await writeFile(
            join(root, '.devbook', 'tech', 'sample.md'),
            chapter({ rating: 'adopted', type: 'library' }, { rating: 'idea', type: 'library' }),
            'utf8'
        );

        const dirty = spawnSync(process.execPath, [SCRIPT, '--root', root], { encoding: 'utf8' });
        assert.equal(dirty.status, 1, `${dirty.stdout}${dirty.stderr}`);
        assert.match(`${dirty.stdout}${dirty.stderr}`, /"idea"/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('a root with no devbook folders is an error, not a pass', async () => {
    // The one way to make this gate green by accident is to point it somewhere
    // that has nothing to check.
    const root = await mkdtemp(join(tmpdir(), 'devbook-check-'));
    try {
        const empty = spawnSync(process.execPath, [SCRIPT, '--root', root], { encoding: 'utf8' });
        assert.equal(empty.status, 2, `${empty.stdout}${empty.stderr}`);
        assert.match(`${empty.stdout}${empty.stderr}`, /No devbook folders found/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

// The `ai/` placement fields, devbook contract 35. Each case is one `ai/`
// chapter, so a finding is attributable to the one field it varies.
//
// The verdicts themselves are the installed checker's `aiChapterIssues`; what
// these cases pin is that this gate passes them through at the same severity —
// errors block, the two placement warnings stay advisory — so a change to
// `classify` that promoted or swallowed one would fail here.

const AI_FILE = { rating: 'adopted', type: 'stage' };

/** Check one `ai/` chapter carrying `fields` beside an adopted `agent` type. */
function checkAiChapter(fields) {
    return checkFixture(
        '.devbook/ai/sample.md',
        chapter(AI_FILE, { rating: 'adopted', type: 'agent', ...fields })
    );
}

test('the installed checker defines the placement vocabularies', () => {
    // Membership rather than the whole list, so a devbook release that adds a
    // word does not fail a test that has no defect to report.
    const vocabulary = placementVocabulary();
    assert.ok(vocabulary.stages.includes('verify') && !vocabulary.stages.includes('test'), vocabulary.stages.join(', '));
    assert.ok(vocabulary.layers.includes('harness'), vocabulary.layers.join(', '));
    assert.ok(vocabulary.evidence.includes('recorded'), vocabulary.evidence.join(', '));
});

test('a checker that predates contract 35 is refused, naming devbook:update', () => {
    assert.throws(
        () => placementVocabulary({ validateDocument: () => [] }),
        new RegExp(`predates contract 35[\\s\\S]*${AI_PLACEMENT_FIELDS.join(', ')}[\\s\\S]*devbook:update`)
    );
});

test('substage, layer, feeds and evidence are accepted on an ai chapter', async () => {
    const result = await checkAiChapter({
        stage: '[verify]',
        substage: '[verify/review]',
        layer: '[harness]',
        feeds: '[".devbook/ai/sample.md#a-chapter: hands back"]',
        evidence: 'recorded',
    });
    assert.equal(result.blocking.length, 0, blockingText(result));
});

test('a DevOps loop word in stage blocks and names the migration', async () => {
    const result = await checkAiChapter({ stage: '[test]' });
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /`stage` entry "test"/);
    assert.match(result.blocking[0].message, /035-delivery-path-stages/);
});

test('a layer outside the three blocks', async () => {
    const result = await checkAiChapter({ layer: '[ci]' });
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /`layer` entry "ci"[\s\S]*thread, upkeep, harness/);
});

test('a substage blocks when malformed or under a stage the chapter does not list', async () => {
    const malformed = await checkAiChapter({ stage: '[verify]', substage: '[review]' });
    assert.equal(malformed.blocking.length, 1, blockingText(malformed));
    assert.match(malformed.blocking[0].message, /`substage` entry "review"[\s\S]*<stage>\/<word>/);

    const elsewhere = await checkAiChapter({ stage: '[code]', substage: '[verify/review]' });
    assert.equal(elsewhere.blocking.length, 1, blockingText(elsewhere));
    assert.match(elsewhere.blocking[0].message, /under "verify", which its `stage` does not list/);
});

test('a feeds entry without a label blocks', async () => {
    const result = await checkAiChapter({ stage: '[code]', feeds: '[".devbook/ai/sample.md#a-chapter"]' });
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /`feeds` entry[\s\S]*label, which is required/);
});

test('evidence blocks unless it is one word from the vocabulary', async () => {
    for (const evidence of ['proven', '[recorded, partial]']) {
        const result = await checkAiChapter({ stage: '[code]', evidence });
        assert.equal(result.blocking.length, 1, `${evidence}: ${blockingText(result)}`);
        assert.match(result.blocking[0].message, /`evidence`[\s\S]*recorded, partial, fired, none/);
    }
});

test('a placement field on the file-level block blocks', async () => {
    const result = await checkFixture(
        '.devbook/ai/sample.md',
        chapter({ ...AI_FILE, layer: '[harness]' }, { rating: 'adopted', type: 'agent', stage: '[code]' })
    );
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(result.blocking[0].message, /`layer` on the file-level block/);
});

test('an unplaced chapter and a missing Moves up when bullet stay advisory, as in the devbook checker', async () => {
    const unplaced = await checkAiChapter({});
    assert.equal(unplaced.blocking.length, 0, blockingText(unplaced));
    assert.ok(unplaced.advisory >= 1, 'The devbook checker warns on a chapter with no stage and no layer.');

    const trial = await checkFixture(
        '.devbook/ai/sample.md',
        chapter(AI_FILE, { rating: 'trial', type: 'agent', stage: '[code]' })
    );
    assert.equal(trial.blocking.length, 0, blockingText(trial));
    assert.ok(trial.advisory >= 1, 'The devbook checker warns on a trial chapter without a Moves up when bullet.');
});

// Devbook contract 41's `rule`, which the installed checker judges itself: a
// well-placed id passes, and a malformed id or a misplaced field blocks here.
test('an invariant chapter may name its rule', async () => {
    const result = await checkFixture(
        '.devbook/domain/sample/domain.order.invariants.md',
        chapter({ type: 'invariants' }, { type: 'invariant', rule: 'ordering.order.confirm-once' })
    );
    assert.equal(result.blocking.length, 0, blockingText(result));
});

test('a rule that is not one rule id blocks', async () => {
    const result = await checkFixture(
        '.devbook/domain/sample/domain.order.invariants.md',
        chapter({ type: 'invariants' }, { type: 'invariant', rule: 'Ordering.ConfirmOnce' })
    );
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /not one rule id/);
});

test('a rule on a chapter that is no invariant blocks', async () => {
    const result = await checkFixture(
        '.devbook/domain/sample/features.md',
        chapter({ type: 'features' }, { type: 'feature', rule: 'ordering.order.confirm-once' })
    );
    assert.ok(result.blocking.length >= 1, blockingText(result));
    assert.match(blockingText(result), /`rule`/);
});

// Local ADR 0079 §6: an invariant is ruled, open or structure, exactly one of
// the three, and a structure invariant names what holds it and has no rule.

const INVARIANTS_PATH = '.devbook/domain/sample/domain.order.invariants.md';

/** An invariants document with one `### Invariant:` chapter carrying `fields`
 *  in its meta and `enforcedAt` as its `Enforced at:` line, when given. */
function invariant(fields, enforcedAt) {
    return [
        '# Invariants',
        '',
        meta({ type: 'invariants' }),
        '',
        '### Invariant: An order is confirmed once',
        '',
        meta({ type: 'invariant', ...fields }),
        '',
        'An order that is confirmed cannot be confirmed again.',
        '',
        ...(enforcedAt === undefined ? [] : [`Enforced at: ${enforcedAt}`, '']),
        '## The next section',
        '',
        'Enforced at: open',
        ''
    ].join('\n');
}

test('a ruled invariant passes', async () => {
    const result = await checkFixture(
        INVARIANTS_PATH,
        invariant({ rule: 'ordering.order.confirm-once' }, '`OrderRules.ConfirmOnce`, in `Order.Confirm()`')
    );
    assert.equal(result.blocking.length, 0, blockingText(result));
});

test('an open invariant passes', async () => {
    const result = await checkFixture(INVARIANTS_PATH, invariant({}, 'open'));
    assert.equal(result.blocking.length, 0, blockingText(result));
});

test('a structure invariant passes, a computed-shape one naming its ordinary test', async () => {
    const shape = await checkFixture(INVARIANTS_PATH, invariant({}, 'structure — the type itself, which has no mutator'));
    assert.equal(shape.blocking.length, 0, blockingText(shape));

    const computed = await checkFixture(
        INVARIANTS_PATH,
        invariant({}, 'structure — `Order.Total()`; its ordinary test is `OrderTests.The_total_sums_the_lines`'),
        { resolveTest: resolverOf({ OrderTests: ['The_total_sums_the_lines'] }) }
    );
    assert.equal(computed.blocking.length, 0, blockingText(computed));
});

// Local ADR 0079 §6, last clause: a computed-shape structure invariant names its
// ordinary test on the same line, and that test exists.

/** A test resolver over a fixed table of classes and their methods, recording
 *  every lookup so a case can assert the resolver was never asked. */
function resolverOf(classes) {
    const resolve = (className, methodName) => {
        resolve.calls.push([className, methodName]);
        if (!Object.hasOwn(classes, className)) return 'no-class';
        if (methodName && !classes[className].includes(methodName)) return 'no-method';
        return 'resolved';
    };
    resolve.calls = [];
    return resolve;
}

test('a computed-shape line naming a class alone passes when the class resolves', async () => {
    const resolveTest = resolverOf({ OrderTests: [] });
    const result = await checkFixture(
        INVARIANTS_PATH,
        invariant({}, 'structure — `Order.Total()`, which computes the sum; its ordinary test is `OrderTests`'),
        { resolveTest }
    );
    assert.equal(result.blocking.length, 0, blockingText(result));
    assert.deepEqual(resolveTest.calls, [['OrderTests', undefined]]);
});

test('a structure line that says it is computed but names no ordinary test blocks', async () => {
    for (const holder of ['`Order.Total()`, a computed shape with no branch', '`Order.Total()`, which computes the sum']) {
        const result = await checkFixture(INVARIANTS_PATH, invariant({}, `structure — ${holder}`), { resolveTest: resolverOf({}) });
        assert.equal(result.blocking.length, 1, blockingText(result));
        assert.match(blockingText(result), /computed shape without `; its ordinary test is `<Test>``/);
    }
});

test('an ordinary test clause that is not one backticked test name blocks', async () => {
    for (const clause of ['its ordinary test is OrderTests', 'its ordinary test is `Order Tests`', 'its ordinary tests are `OrderTests`']) {
        const result = await checkFixture(
            INVARIANTS_PATH,
            invariant({}, `structure — \`Order.Total()\`; ${clause}`),
            { resolveTest: resolverOf({ OrderTests: [] }) }
        );
        assert.equal(result.blocking.length, 1, `${clause}\n${blockingText(result)}`);
        assert.match(blockingText(result), /computed shape without `; its ordinary test is `<Test>``/);
    }
});

test('an ordinary test that no test source declares blocks, naming it', async () => {
    const resolveTest = resolverOf({ OrderTests: ['The_total_sums_the_lines'] });

    const noClass = await checkFixture(
        INVARIANTS_PATH, invariant({}, 'structure — `Order.Total()`; its ordinary test is `InvoiceTests`'), { resolveTest });
    assert.equal(noClass.blocking.length, 1, blockingText(noClass));
    assert.match(blockingText(noClass), /ordinary test `InvoiceTests`, and no test source declares the class `InvoiceTests`/);

    const noMethod = await checkFixture(
        INVARIANTS_PATH, invariant({}, 'structure — `Order.Total()`; its ordinary test is `OrderTests.The_total_is_zero`'), { resolveTest });
    assert.equal(noMethod.blocking.length, 1, blockingText(noMethod));
    assert.match(blockingText(noMethod), /ordinary test `OrderTests.The_total_is_zero`, and `OrderTests` declares no method `The_total_is_zero`/);
});

test('a type-shape, negative or default-value structure line is not asked for a test', async () => {
    const resolveTest = resolverOf({});
    for (const holder of ['the type itself, which has no mutator', '`SessionRequest`, which has no field for entry text', 'constructor (`Milestone`)']) {
        const result = await checkFixture(INVARIANTS_PATH, invariant({}, `structure — ${holder}`), { resolveTest });
        assert.equal(result.blocking.length, 0, blockingText(result));
    }
    assert.deepEqual(resolveTest.calls, []);
});

test('the test index reads the test folders, and nothing else', async () => {
    const root = await mkdtemp(join(tmpdir(), 'devbook-tests-'));
    const source = async (relPath, text) => {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, text, 'utf8');
    };
    try {
        await source('tests/Order.UnitTests/OrderTests.cs', [
            'namespace Order.UnitTests;',
            'public sealed class OrderTests',
            '{',
            '    [Fact]',
            '    public async Task The_total_sums_the_lines() { }',
            '}'
        ].join('\n'));
        await source('src/Modules/Order/Order.cs', 'public sealed class OrderService { public void Not_a_test() { } }');
        await source('tests/Order.UnitTests/obj/Debug/Generated.cs', 'public class GeneratedTests { }');

        const resolveTest = await indexTestSources(root);
        assert.equal(resolveTest('OrderTests'), 'resolved');
        assert.equal(resolveTest('OrderTests', 'The_total_sums_the_lines'), 'resolved');
        assert.equal(resolveTest('OrderTests', 'The_total_is_zero'), 'no-method');
        assert.equal(resolveTest('OrderService'), 'no-class');
        assert.equal(resolveTest('GeneratedTests'), 'no-class');
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

// Every `dotnet` entry of a chapter's `tests` names a real test: a test class,
// or a test method of one, by its namespace as the source reads now.

/** A `tests` id resolver over a fixed table of fully qualified classes and their
 *  test methods, recording every selector it is asked about. */
function testIdsOf(classes) {
    const resolve = (selector) => {
        resolve.calls.push(selector);
        if (Object.hasOwn(classes, selector)) return classes[selector].length ? 'resolved' : 'no-test';
        const dot = selector.lastIndexOf('.');
        const owner = classes[selector.slice(0, dot)];
        if (!owner) return 'no-class';
        return owner.includes(selector.slice(dot + 1)) ? 'resolved' : 'no-method';
    };
    resolve.calls = [];
    return resolve;
}

const ORDER_TESTS = { 'Order.UnitTests.Orders.OrderTests': ['A_confirmed_order_is_not_confirmed_again'] };

test('a tests entry naming a real test class or test method passes', async () => {
    const resolveTestId = testIdsOf(ORDER_TESTS);
    const result = await checkFixture(INVARIANTS_PATH, invariant({
        tests: '[unit:dotnet:Order.UnitTests.Orders.OrderTests.A_confirmed_order_is_not_confirmed_again, seam:dotnet:Order.UnitTests.Orders.OrderTests]'
    }, 'open'), { resolveTestId });
    assert.equal(result.blocking.length, 0, blockingText(result));
    assert.deepEqual(resolveTestId.calls, [
        'Order.UnitTests.Orders.OrderTests.A_confirmed_order_is_not_confirmed_again',
        'Order.UnitTests.Orders.OrderTests'
    ]);
});

test('a tests entry naming no real test blocks, naming the entry and why', async () => {
    const cases = [
        ['Order.Orders.UnitTests.OrderTests.A_confirmed_order_is_not_confirmed_again', /no test source under tests\/ declares that class/],
        ['Order.UnitTests.Orders.OrderTests.A_draft_order_is_confirmed', /that class declares no test method `A_draft_order_is_confirmed`/],
        ['Order.UnitTests.Orders.OrderDoubles', /that class declares no \[Fact\] or \[Theory\] method/]
    ];
    for (const [selector, why] of cases) {
        const result = await checkFixture(INVARIANTS_PATH, invariant({ tests: `[unit:dotnet:${selector}]` }, 'open'),
            { resolveTestId: testIdsOf({ ...ORDER_TESTS, 'Order.UnitTests.Orders.OrderDoubles': [] }) });
        assert.equal(result.blocking.length, 1, `${selector}\n${blockingText(result)}`);
        assert.match(blockingText(result), new RegExp(`domain\\.order\\.invariants\\.md:7: has \`tests\` entry "unit:dotnet:${selector.replaceAll('.', '\\.')}", which names no real test`));
        assert.match(blockingText(result), why);
    }
});

test('a tests entry of another runner is not resolved here', async () => {
    const resolveTestId = testIdsOf({});
    const result = await checkFixture(INVARIANTS_PATH, invariant({
        tests: '[unit:vitest:src/order.test.ts#confirms once, e2e:playwright:e2e/order.spec.ts]'
    }, 'open'), { resolveTestId });
    assert.equal(result.blocking.length, 0, blockingText(result));
    assert.deepEqual(resolveTestId.calls, []);
});

test('the tests id index reads namespaces, classes and test attributes from the test folders only', async () => {
    const root = await mkdtemp(join(tmpdir(), 'devbook-test-ids-'));
    const source = async (relPath, text) => {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, text.join('\n'), 'utf8');
    };
    try {
        await source('tests/Order.UnitTests/Orders/OrderTests.cs', [
            'namespace Order.UnitTests.Orders;',
            '',
            'public sealed class OrderTests',
            '{',
            '    [Fact]',
            '    public void A_confirmed_order_is_not_confirmed_again() { }',
            '',
            '    [Theory]',
            '    [InlineData("a;b")]',
            '    public async Task A_total_is_summed(string lines) { }',
            '',
            '    /// <summary>A proof; its rule id spans two lines.</summary>',
            '    [ProofFact(',
            '        "order.order.confirmed-once")]',
            '    public async Task<int> The_rule_refuses_a_second_confirm() => 1;',
            '',
            '    private static void Confirm(Order order) { }',
            '',
            '    [Fact]',
            '    public void A_line_is_added() { }',
            '    private void Add() { }',
            '',
            '    [Fact]',
            '    public void An_order_is_built() =>',
            '        Build();',
            '}'
        ]);
        await source('tests/Order.UnitTests/Doubles.cs', [
            'namespace Order.UnitTests;',
            'public sealed class OrderDoubles { public void Build() { } }'
        ]);
        await source('tests/Order.UnitTests/Billing.cs', [
            'namespace Order.UnitTests.Invoices',
            '{',
            '    public sealed class InvoiceTests { [Fact] public void An_invoice_is_issued() { } }',
            '}',
            'namespace Order.UnitTests.Refunds',
            '{',
            '    public sealed class RefundTests { [Fact] public void A_refund_is_paid() { } }',
            '}'
        ]);
        await source('src/Order/OrderService.cs', ['namespace Order;', 'public sealed class OrderServiceTests { [Fact] public void Not_a_test_source() { } }']);
        await source('tests/Order.UnitTests/obj/Debug/Generated.cs', ['namespace Order.UnitTests;', 'public class GeneratedTests { [Fact] public void Generated() { } }']);

        const resolveTestId = await indexTestIds(root);
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.A_confirmed_order_is_not_confirmed_again'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.A_total_is_summed'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.The_rule_refuses_a_second_confirm'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.Confirm'), 'no-method', 'a helper is no test');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.A_line_is_added'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.Add'), 'no-method', 'the test above a helper is not its attribute');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.An_order_is_built'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Orders.OrderTests.Build'), 'no-method', 'an expression body calls, it declares nothing');
        assert.equal(resolveTestId('Order.Orders.UnitTests.OrderTests'), 'no-class', 'the namespace is part of the id');
        assert.equal(resolveTestId('OrderTests'), 'no-class');
        assert.equal(resolveTestId('Order.UnitTests.OrderDoubles'), 'no-test');
        assert.equal(resolveTestId('Order.UnitTests.Invoices.InvoiceTests.An_invoice_is_issued'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Refunds.RefundTests.A_refund_is_paid'), 'resolved');
        assert.equal(resolveTestId('Order.UnitTests.Invoices.RefundTests'), 'no-class', 'each class takes the namespace above it');
        assert.equal(resolveTestId('Order.OrderServiceTests'), 'no-class');
        assert.equal(resolveTestId('Order.UnitTests.GeneratedTests'), 'no-class');
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('the check resolves tests ids against the repository it is pointed at', async () => {
    const root = await mkdtemp(join(tmpdir(), 'devbook-test-ids-'));
    const write = async (relPath, text) => {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, text, 'utf8');
    };
    try {
        await write('tests/Order.UnitTests/OrderTests.cs', [
            'namespace Order.UnitTests.Orders;',
            'public sealed class OrderTests { [Fact] public void A_confirmed_order_is_not_confirmed_again() { } }'
        ].join('\n'));
        await write(INVARIANTS_PATH, invariant({
            tests: '[unit:dotnet:Order.UnitTests.Orders.OrderTests.A_confirmed_order_is_not_confirmed_again, unit:dotnet:Order.Orders.UnitTests.OrderTests.A_confirmed_order_is_not_confirmed_again]'
        }, 'open'));
        const result = await checkRepository(root);
        assert.equal(result.blocking.length, 1, blockingText(result));
        assert.match(blockingText(result), /"unit:dotnet:Order\.Orders\.UnitTests\.OrderTests\.A_confirmed_order_is_not_confirmed_again", which names no real test/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('an invariant with none of the three blocks, naming the chapter', async () => {
    const result = await checkFixture(INVARIANTS_PATH, invariant({}, '`Order.Confirm()`, which refuses a second confirm'));
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /domain\.order\.invariants\.md:7: invariant "An order is confirmed once" carries none of/);

    // An `Enforced at: open` in a later section is not this chapter's.
    const missing = await checkFixture(INVARIANTS_PATH, invariant({}));
    assert.equal(missing.blocking.length, 1, blockingText(missing));
});

test('a structure invariant that also carries a rule blocks', async () => {
    const result = await checkFixture(
        INVARIANTS_PATH,
        invariant({ rule: 'ordering.order.confirm-once' }, 'structure — the type itself')
    );
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /carries both a `rule:` meta field and `Enforced at: structure`/);
});

test('a ruled invariant marked open blocks', async () => {
    const result = await checkFixture(INVARIANTS_PATH, invariant({ rule: 'ordering.order.confirm-once' }, 'open'));
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /more than one of `rule`, `open`/);
});

test('a structure line that names nothing holding it blocks', async () => {
    const result = await checkFixture(INVARIANTS_PATH, invariant({}, 'structure'));
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /without `— <what holds it>`/);
});

test('the command exits 1 on an invariant with none of the three', async () => {
    const root = await mkdtemp(join(tmpdir(), 'devbook-check-'));
    try {
        const file = join(root, ...INVARIANTS_PATH.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, invariant({}, '`Order.Confirm()`'), 'utf8');

        const run = spawnSync(process.execPath, [SCRIPT, '--root', root], { encoding: 'utf8' });
        assert.equal(run.status, 1, `${run.stdout}${run.stderr}`);
        assert.match(run.stdout, /"An order is confirmed once" carries none of/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('an invariant quoted in a longer fence is skipped, and the one after it is still checked', async () => {
    const quoted = ['````markdown', '### Invariant: Quoted', '```meta', 'type: invariant', '```', '````', ''].join('\n');
    const result = await checkFixture(INVARIANTS_PATH, `${quoted}\n${invariant({}, 'structured by `Order`')}`);
    assert.equal(result.blocking.length, 1, blockingText(result));
    assert.match(blockingText(result), /"An order is confirmed once" carries none of/);
});

/** A throwaway repository: one chapter with two headings, one decision record,
 *  the given source files under `src/` or `tests/`, and the given fixtures list. */
async function commentFixture(sources, fixtures) {
    const root = await mkdtemp(join(tmpdir(), 'devbook-comments-'));
    const files = {
        '.devbook/domain/work/domain.md': '# Work\n\n## My Day\n\n## My Day\n',
        '.devbook/architecture/adr/0005-a-decision.md': '# ADR 0005\n',
        '.devbook/architecture/adr/0006-in-sections.md': '# ADR 0006\n\n## Decision\n\n### 1. One\n\n### 2. Two\n\n### 3. Three\n\n```\n### 4. Fenced\n```\n',
        '.devbook/architecture/workspace.dsl': 'workspace {}\n',
        ...sources
    };
    if (fixtures) files['tools/devbook/comment-link-fixtures.json'] = JSON.stringify(fixtures);
    for (const [relPath, text] of Object.entries(files)) {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, text, 'utf8');
    }
    return root;
}

async function commentFindings(sources, fixtures) {
    const root = await commentFixture(sources, fixtures);
    try {
        return (await checkCommentLinks(root)).blocking.map((finding) => `${finding.path}: ${finding.message}`);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
}

test('the repository code comments cite only devbook paths and decisions that exist', async () => {
    const result = await checkCommentLinks(REPO);
    assert.ok(result.files > 0 && result.links > 0, 'The comment link check read nothing, so it is passing on nothing.');
    assert.deepEqual(result.blocking, []);
});

test('a comment line yields its devbook paths, anchors and local ADR numbers', () => {
    assert.deepEqual(commentLinks('/// See <c>.devbook/domain/work/domain.md#my-day</c>.'), [
        { kind: 'path', target: '.devbook/domain/work/domain.md#my-day', path: '.devbook/domain/work/domain.md', anchor: 'my-day' }
    ]);
    assert.deepEqual(commentLinks('// (local ADRs 0004 and 0015, local ADR 0035 §2, 2026-10-29)').map((link) => link.number),
        ['0004', '0015', '0035']);
    assert.deepEqual(commentLinks('// the record (.devbook/architecture/adr/0005).').map((link) => [link.kind, link.number]), [['adr', '0005']]);
    assert.deepEqual(commentLinks('/// <c>.devbook/factory.json</c> and <c>.devbook/_meta</c>'), [],
        'a path outside the chapter folders names a layout, not a chapter');
});

test('every comment form is read, and code is not', async () => {
    const findings = await commentFindings({
        'src/A.cs': [
            '/// .devbook/domain/gone/one.md',
            '// .devbook/domain/gone/two.md',
            '/* .devbook/domain/gone/three.md',
            '   .devbook/domain/gone/four.md */',
            'var path = ".devbook/domain/gone/code.md";'
        ].join('\n'),
        'tests/B.razor': '@*\n    .devbook/domain/gone/five.md\n*@\n<p>.devbook/domain/gone/markup.md</p>\n',
        'src/c.ts': '/**\n * .devbook/domain/gone/six.md\n */\n',
        'src/d.txt': '// .devbook/domain/gone/ignored.md\n'
    });
    assert.deepEqual(findings.map((finding) => /gone\/(\w+)/.exec(finding)[1]).sort(),
        ['five', 'four', 'one', 'six', 'three', 'two']);
});

test('a missing anchor, a missing decision record and a missing path block; resolving ones pass', async () => {
    const findings = await commentFindings({
        'src/A.cs': [
            '/// .devbook/domain/work/domain.md#my-day and .devbook/domain/work/',
            '/// .devbook/domain/work/domain.md#my-night',
            '/// local ADR 0005, .devbook/architecture/adr/0005-…, .devbook/architecture/workspace.dsl#any-view-key',
            '/// local ADR 0099',
            '/// .devbook/domain/work/domain.md#my-day-1, the second My Day the graph drops'
        ].join('\n')
    });
    assert.equal(findings.length, 3, findings.join('\n'));
    assert.match(findings[0], /^src\/A\.cs:2: .*no heading .* renders the anchor "#my-night"/);
    assert.match(findings[1], /^src\/A\.cs:4: .*local ADR 0099/);
    assert.match(findings[2], /^src\/A\.cs:5: .*"#my-day-1"/);
});

test('a cited section is read in every form a comment writes it', () => {
    const sections = (text) => commentLinks(text).map((link) => [link.number, ...link.sections]);
    assert.deepEqual(sections('/// (local ADR 0006 §2).'), [['0006', '2']]);
    assert.deepEqual(sections('// local ADR 0006, §1, §2 and §3'), [['0006', '1', '2', '3']]);
    assert.deepEqual(sections('// local ADR 0006, §§1 and 3)'), [['0006', '1', '3']]);
    assert.deepEqual(sections('// local ADR 0006 §4 to §6, local ADR 0007 §5–6'), [['0006', '4', '5', '6'], ['0007', '5', '6']]);
    assert.deepEqual(sections('// local ADRs 0005 and 0006 §2'), [['0005'], ['0006', '2']], 'the section is the last record\'s');
    assert.deepEqual(sections('// local ADR 0006 §2, 2 of them, and 3 more'), [['0006', '2']]);
    assert.deepEqual(sections('// local ADR 0006 §2 – 30 seconds at most'), [['0006', '2']], 'a spaced dash is prose');
    assert.deepEqual(sections('// (.devbook/architecture/adr/0006, §2)'), [['0006', '2']]);
    assert.deepEqual(sections('/// local ADR 0005 §Identity'), [['0005']], 'a section cited by name has no number to resolve');
});

test('a section the record does not number blocks, and any §n into a record with none', async () => {
    const findings = await commentFindings({
        'src/A.cs': [
            '/// local ADR 0006 §1 and §3, .devbook/architecture/adr/0006, §2',
            '/// local ADR 0006 §4',
            '/// local ADR 0005 §1',
            '/// .devbook/architecture/adr/0006-in-sections.md §5'
        ].join('\n')
    });
    assert.equal(findings.length, 3, findings.join('\n'));
    assert.match(findings[0], /^src\/A\.cs:2: .*cites §4, and \.devbook\/architecture\/adr\/0006-in-sections\.md has no section 4$/);
    assert.match(findings[1], /^src\/A\.cs:3: .*cites §1, .* has no numbered sections$/);
    assert.match(findings[2], /^src\/A\.cs:4: .*cites §5, .* has no section 5$/);
});

test('a comment after code is read, and a URL or path inside a string is not', async () => {
    const findings = await commentFindings({
        'src/A.cs': [
            'x(); // .devbook/domain/gone/trailing.md',
            'Get("https://example.com/.devbook/domain/gone/url.md");',
            'Get("https://example.com/.devbook/domain/gone/url.md"); // .devbook/domain/gone/after.md'
        ].join('\n'),
        'tests/b.ts': "get('//host/.devbook/domain/gone/url.md'); // local ADR 0099\n"
    });
    assert.equal(findings.length, 3, findings.join('\n'));
    assert.match(findings[0], /^src\/A\.cs:1: .*trailing\.md" does not exist/);
    assert.match(findings[1], /^src\/A\.cs:3: .*after\.md" does not exist/);
    assert.match(findings[2], /^tests\/b\.ts:1: .*local ADR 0099/);
});

test('the workflow runs on pull requests into main and into a plan branch', async () => {
    const workflow = await readFile(join(REPO, '.github', 'workflows', 'devbook-metadata.yml'), 'utf8');
    const branches = /^  pull_request:\r?\n    branches:\r?\n((?:      - .*\r?\n)+)/m.exec(workflow)?.[1] ?? '';
    assert.deepEqual(branches.match(/[^\s'-][^\s']*/g), ['main', 'plan/**']);
});

test('a listed fixture is skipped, and the list holds real fixtures only', async () => {
    const sources = { 'tests/A.cs': '/// .devbook/domain/financieel/ is a fixture\n' };
    assert.deepEqual(await commentFindings(sources, ['.devbook/domain/financieel/']), []);

    // Exact paths: listing a file does not excuse an anchored link into it.
    const anchored = await commentFindings({ 'tests/A.cs': '/// .devbook/domain/gone.md and .devbook/domain/gone.md#part\n' },
        ['.devbook/domain/gone.md']);
    assert.equal(anchored.length, 1, anchored.join('\n'));
    assert.match(anchored[0], /gone\.md#part" does not exist/);

    const findings = await commentFindings(sources, [
        '.devbook/domain/financieel/', '.devbook/domain/work/domain.md', '.devbook/domain/nobody-cites-this.md'
    ]);
    assert.equal(findings.length, 2, findings.join('\n'));
    assert.match(findings.join('\n'), /"\.devbook\/domain\/work\/domain\.md" exists, so it is no fixture/);
    assert.match(findings.join('\n'), /"\.devbook\/domain\/nobody-cites-this\.md" is cited by no comment/);
});

test('the command exits 1 on a dead comment link', async () => {
    const root = await commentFixture({
        '.devbook/domain/work/context.md': chapter({ type: 'context' }, { type: 'setting', key: 'a.json', scope: 'user', default: '1' }),
        'src/A.cs': '/// .devbook/domain/work/gone.md\n'
    });
    try {
        const run = spawnSync(process.execPath, [SCRIPT, '--root', root], { encoding: 'utf8' });
        assert.equal(run.status, 1, run.stdout + run.stderr);
        assert.match(run.stdout, /src\/A\.cs:1: "\.devbook\/domain\/work\/gone\.md" does not exist/);
        assert.match(run.stderr, /devbook link\(s\) in code comments do not resolve/);
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});
