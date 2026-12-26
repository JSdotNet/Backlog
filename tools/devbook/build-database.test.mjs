// Tests for build-database.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// Two kinds of case, following check-metadata.test.mjs. Most build a throwaway
// devbook corpus in a temp directory, because a fixture is the only way to
// assert an ordering rule against a folder small enough to write the expected
// answer down. One builds this repository's own corpus, because a writer that is
// only ever pointed at fixtures proves nothing about the file the desktop opens.
//
// The fixture is indexed by the generator this repository has installed at
// `.devbook/_tools/devbook-meta/`, passed in as `generatorDir`, so the reading
// order under test is the real convention rather than a stand-in's. Each folder
// exercises one of its rules: `domain/` the convention roots and slots, a context
// that names its own root with `index: root`, and one that has no root at all;
// `architecture/` a numbered set that filename sort would get wrong; `tech/` pinned
// first and last files. And two stray `_reading-order.json` files that declare a
// different order, which nothing may read.
//
// The metadata is devbook contract 38's: a `tech/` chapter states its `rating`,
// no other folder carries a status, and no chapter holds an `annotation` fence —
// a review note is a thread in the app's store (local ADR 0089 §13), so every
// chapter's open-note count is zero.

import { after, test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtemp, mkdir, readdir, stat, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { fileURLToPath } from 'node:url';

import { buildDatabase, DEFAULT_ROOT, GENERATOR } from './build-database.mjs';
import { DEVBOOK_SCHEMA, SCHEMA_VERSION } from './devbook-schema.mjs';
import { loadGenerator } from './generator.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const REPO = resolve(HERE, '..', '..');
const INSTALLED_GENERATOR = join(REPO, '.devbook', '_tools', 'devbook-meta');

const sha256 = (text) => createHash('sha256').update(text, 'utf8').digest('hex');

const exists = async (target) => {
    try {
        await stat(target);
        return true;
    } catch {
        return false;
    }
};

/** A fenced ```meta block, built from `key: value` pairs. */
function meta(fields) {
    const body = Object.entries(fields).map(([key, value]) => `${key}: ${value}`).join('\n');
    return ['```meta', body, '```'].join('\n');
}

/** A one-heading document. */
const page = (title, fields = {}) => `# ${title}\n\n${meta(fields)}\n`;

/** A click demo: a title and the `demo-model` its addresses resolve against. */
const demo = (title, model) =>
    `<!doctype html><title>${title}</title>\n<script type="application/json" id="demo-model">${JSON.stringify(model)}</script>\n`;

/** The fixture corpus, as repo-relative path to file content. */
const FIXTURE = {
    // Stray reading-order files, each declaring an order the convention does
    // not give. Local ADR 0089 §2 retired the file: were either read, the outline
    // assertions below would come out in these orders instead.
    '.devbook/_reading-order.json': JSON.stringify({
        version: 1,
        scope: '.',
        directories: { '.': { root: null, order: ['.devbook/tech', '.devbook/domain', '.devbook/architecture'] } },
    }),
    '.devbook/domain/_reading-order.json': JSON.stringify({
        version: 1,
        scope: '.devbook/domain',
        directories: {
            '.devbook/domain': { root: 'context-map.md', order: ['legacy', 'inbox', 'billing'] },
            '.devbook/domain/inbox': { root: 'notes.md', order: ['features.md', 'domain.md'] },
        },
    }),

    // A bounded context by the convention: `context.md` is its root, then the
    // pinned slots in the convention's order, then everything else by name.
    '.devbook/domain/inbox/context.md': page('Inbox', { type: 'context' }),
    // Two kinds of fence in one chapter, because `search_text` has to drop
    // both: the metadata block and a diagram.
    '.devbook/domain/inbox/domain.md': [
        '# Inbox',
        '',
        meta({ related: '.devbook/tech/shared.md' }),
        '',
        '## Aggregate: Inbox Item',
        '',
        meta({ aliases: '[Inbox Entry, Entry]', tests: '[unit:dotnet:Inbox.Tests.Keeps_text, e2e:playwright:inbox.spec.ts#capture]' }),
        '',
        'A captured note waits here until it is triaged.',
        '',
        '```mermaid',
        'stateDiagram-v2',
        '    [*] --> Unprocessed',
        '```',
        '',
    ].join('\n'),
    // A `#` line inside a fence, which `parseDocument` skips since devbook
    // 1.19: it is the command's comment, not a chapter, so the prose on both
    // sides of the fence stays in one.
    '.devbook/domain/inbox/features.md': [
        '# Inbox Features',
        '',
        // Three places in demos: a screen, written `./`-relative, whose `flags`
        // names two keys unquoted — split by the metadata parse on its comma and
        // joined back here, though the generator reports the stray half; an
        // anchor whose `flags` names two keys, quoted as the rule says, so the
        // parse keeps its comma; and a demo that is not there. Named by field,
        // not by name.
        meta({
            demo: '[./.devbook/domain/inbox/features.demo.html#capture?flags=starred,pinned, ".devbook/domain/inbox/triage.demo.html#queue/row?role=owner&flags=bulk,undo", .devbook/domain/inbox/missing.demo.html]',
        }),
        '',
        'Routing moves a triaged item onward.',
        '',
        '```bash',
        '# Regenerate the index',
        './build/Update-KnowledgeIndex.ps1',
        '```',
        '',
        'More prose after the fence.',
        '',
    ].join('\n'),
    '.devbook/domain/inbox/dependencies.md': page('Inbox Dependencies'),
    // Not a convention file: after the pinned slots, by name.
    '.devbook/domain/inbox/notes.md': [
        '# Inbox Notes',
        '',
        '## Open Item',
        '',
        'Nothing is open here any more.',
        '',
    ].join('\n'),

    // `index: root` names a root the convention would not: `overview.md` beats
    // `context.md`, which then sorts with the rest.
    '.devbook/domain/billing/context.md': page('Billing Context', { type: 'context' }),
    '.devbook/domain/billing/overview.md': page('Billing', { index: 'root' }),

    // A context with no `context.md` and no `index: root` has no entry point,
    // which the outline reports rather than guessing one.
    '.devbook/domain/legacy/domain.md': page('Legacy'),

    // Numbered: by number, not by name, so `9-` reads before `10-`; the
    // unnumbered file follows the numbered ones.
    '.devbook/architecture/01-introduction.md': page('Introduction'),
    '.devbook/architecture/10-quality.md': page('Quality'),
    '.devbook/architecture/9-risks.md': page('Risks'),
    '.devbook/architecture/about.md': page('About'),

    // Root, pinned first, the rest by name, pinned last.
    '.devbook/tech/technology-graph.md': page('Technology Graph', { rating: 'adopted' }),
    '.devbook/tech/tooling.md': page('Tooling', { rating: 'adopted' }),
    '.devbook/tech/shared.md': page('Shared Technologies', { rating: 'adopted' }),
    '.devbook/tech/desktop.md': page('Desktop Stack', { rating: 'adopted' }),

    // Demos: one the context owns by name, one a page owns by name, one only a
    // field names, and one nothing pairs with — a problem. Not chapters: none of
    // them reaches the outline or the chapter rows. Each lists in `demo-model`
    // what the fields address, so the generator's own demo lint has nothing to
    // say about them but the one that pairs with nothing.
    '.devbook/domain/inbox/demo.html': demo('Inbox', {}),
    '.devbook/domain/inbox/features.demo.html': demo('Inbox features', {
        screens: [{ id: 'capture' }],
        flags: [{ key: 'starred' }, { key: 'pinned' }],
    }),
    '.devbook/domain/inbox/triage.demo.html': demo('Triage', {
        screens: [{ id: 'queue', anchors: ['row'] }],
        roles: [{ key: 'owner' }],
        flags: [{ key: 'bulk' }, { key: 'undo' }],
    }),
    '.devbook/domain/billing/refunds.demo.html': demo('Refunds', {}),

    // Another repository's leftover Archify renders (local ADR 0091 §3): never a
    // chapter, whatever it holds.
    '.devbook/domain/inbox/_archify/leftover.md': '# Leftover\n\nNot a chapter.\n',
    '.devbook/domain/inbox/_archify/index.json': JSON.stringify({ schemaVersion: 1, entries: {} }),
};

/** Write the fixture corpus to a fresh temp directory and return its root. */
async function writeFixture() {
    const root = await mkdtemp(join(tmpdir(), 'devbook-db-'));
    for (const [relPath, content] of Object.entries(FIXTURE)) {
        const file = join(root, ...relPath.split('/'));
        await mkdir(dirname(file), { recursive: true });
        await writeFile(file, content, 'utf8');
    }
    // No `_meta` here on purpose. It is not committed any more, so a fresh clone
    // does not have one and the writer has to make it. Creating it in the fixture
    // hid a bug that failed every clean checkout with "unable to open database
    // file", and the test below names that case on its own as well.
    return root;
}

/** The fixture's generator: this repository's installed one. */
const fixtureGenerator = (root) => loadGenerator(root, { generatorDir: INSTALLED_GENERATOR });

/**
 * Build the fixture, hand its database to `body`, and clean up afterwards.
 *
 * The connection is read-only, which is also the mode the C# adapter opens in:
 * the generator is the only writer, and a test that could write to the file it
 * is asserting about would be testing a database nobody ships.
 */
async function withFixture(body) {
    const root = await writeFixture();
    const target = join(root, '_meta', 'devbook.db');
    try {
        const counts = await buildDatabase(root, target, await fixtureGenerator(root));
        const db = new DatabaseSync(target, { readOnly: true });
        try {
            await body({ root, target, counts, db, all: (sql, ...p) => db.prepare(sql).all(...p) });
        } finally {
            db.close();
        }
    } finally {
        await rm(root, { recursive: true, force: true });
    }
}

/** The names of one directory's outline entries in `scope`, in order. */
function namesUnder(all, scope, parentName) {
    const rows = parentName === null
        ? all('SELECT name FROM outline_entry WHERE scope = ? AND parent_id IS NULL ORDER BY ordinal', scope)
        : all(`
            SELECT e.name FROM outline_entry e
            JOIN outline_entry p ON p.id = e.parent_id
            WHERE e.scope = ? AND p.name = ? ORDER BY e.ordinal
        `, scope, parentName);
    return rows.map((row) => row.name);
}

test('the database builds into a folder that does not exist yet', async () => {
    const root = await writeFixture();
    const outside = await mkdtemp(join(tmpdir(), 'devbook-out-'));
    try {
        const target = join(outside, 'not-yet', 'devbook.db');
        await buildDatabase(root, target, await fixtureGenerator(root));

        assert.equal(await exists(target), true);
        assert.equal(await exists(join(root, '_meta')), false, 'nothing is written into the repository');
        assert.equal(await exists(join(root, '.devbook', '_meta')), false, 'nothing is written under .devbook/');
    } finally {
        await rm(root, { recursive: true, force: true });
        await rm(outside, { recursive: true, force: true });
    }
});

test('the schema applies — every table, virtual table and index in the DDL exists', async () => {
    await withFixture(({ all }) => {
        const declared = [...DEVBOOK_SCHEMA.matchAll(/CREATE (?:VIRTUAL )?(TABLE|INDEX) (\w+)/g)]
            .map((match) => match[2])
            .sort();
        const actual = all("SELECT name FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' AND name NOT LIKE 'chapter_fts_%'")
            .map((row) => row.name)
            .sort();

        assert.deepEqual(actual, declared);
        // The FTS5 table is queryable, not merely declared: `content=` linking it
        // to a table that does not match would only fail at MATCH time.
        assert.doesNotThrow(() => all("SELECT rowid FROM chapter_fts WHERE chapter_fts MATCH 'inbox'"));
    });
});

test('the meta table records the schema version, the generator and a timestamp', async () => {
    await withFixture(({ all }) => {
        const entries = Object.fromEntries(all('SELECT key, value FROM meta').map((r) => [r.key, r.value]));

        assert.equal(entries.schemaVersion, String(SCHEMA_VERSION));
        assert.equal(entries.generatedBy, GENERATOR);
        // Unlike the JSON artifacts, which CI diffs and which therefore carry no
        // timestamp, this file is never diffed and knowing its age is the whole
        // input to a staleness report.
        assert.ok(!Number.isNaN(Date.parse(entries.generatedAt)), `generatedAt is not a date: ${entries.generatedAt}`);
    });
});

test("a chapter's text and hashes round-trip", async () => {
    await withFixture(async ({ root, all }) => {
        const rows = all("SELECT * FROM chapter WHERE path = '.devbook/domain/inbox/domain.md' ORDER BY line");
        assert.equal(rows.length, 2, 'both headings of the fixture document should be chapters');

        const [file, aggregate] = rows;
        assert.equal(file.title, 'Inbox');
        assert.equal(file.level, 1);
        // Contract 38: a `domain/` chapter carries no status and no direction.
        assert.equal(file.status, null);
        assert.equal(file.sync, null);
        assert.equal(file.folder, 'domain');

        assert.equal(aggregate.title, 'Aggregate: Inbox Item');
        assert.equal(aggregate.slug, 'aggregate-inbox-item');
        assert.match(aggregate.text, /waits here until it is triaged/);
        // Disjoint slices: the parent chapter must not carry the child's body,
        // or a phrase search would match every ancestor of the chapter it is in.
        assert.doesNotMatch(file.text, /waits here until it is triaged/);

        for (const row of rows) {
            assert.equal(row.content_hash, sha256(row.text), 'content_hash is sha256 of the chapter slice');
        }

        const source = FIXTURE['.devbook/domain/inbox/domain.md'];
        const stats = await stat(join(root, '.devbook', 'domain', 'inbox', 'domain.md'));
        assert.equal(file.source_hash, sha256(source), 'source_hash is sha256 of the whole file');
        assert.equal(file.size, stats.size);
        assert.equal(file.mtime, Math.round(stats.mtimeMs));
        // The file-level facts are what the drift check compares, so they must be
        // on every chapter of the file rather than only on its first.
        assert.equal(aggregate.source_hash, file.source_hash);
        assert.equal(aggregate.mtime, file.mtime);
    });
});

test('FTS5 matches a phrase and names the chapter it came from', async () => {
    await withFixture(({ all }) => {
        const hits = all(`
            SELECT c.path, c.slug, c.title
            FROM chapter_fts f JOIN chapter c ON c.id = f.rowid
            WHERE chapter_fts MATCH ?
        `, '"waits here until it is triaged"');

        assert.equal(hits.length, 1);
        assert.equal(hits[0].path, '.devbook/domain/inbox/domain.md');
        assert.equal(hits[0].slug, 'aggregate-inbox-item');

        // A phrase in no chapter is an empty result, not an error — the search
        // surface's "nothing found" is a different state from "no database".
        assert.equal(all('SELECT rowid FROM chapter_fts WHERE chapter_fts MATCH ?', 'nonexistentphrase').length, 0);
    });
});

test('search_text is the chapter as prose: fences dropped, heading text kept', async () => {
    await withFixture(({ all }) => {
        const [file, aggregate] = all("SELECT * FROM chapter WHERE path = '.devbook/domain/inbox/domain.md' ORDER BY line");

        // `text` is still the chapter as authored — a hash is taken over it, so
        // nothing may be missing.
        assert.match(aggregate.text, /```meta/);
        assert.match(aggregate.text, /stateDiagram-v2/);

        // `search_text` is the same slice with every fenced block gone and the
        // heading's `##` off the front of its words.
        assert.equal(
            aggregate.search_text,
            'Aggregate: Inbox Item\n\nA captured note waits here until it is triaged.');
        assert.equal(file.search_text, 'Inbox');
    });
});

test('a word that only appears inside a fence no longer matches', async () => {
    await withFixture(({ all }) => {
        const matches = (query) => all('SELECT rowid FROM chapter_fts WHERE chapter_fts MATCH ?', query).length;

        // `rating: adopted` sits in every `tech/` metadata block and in none of
        // its prose. Before `search_text`, each was a hit — which is the noisy
        // half of the same defect the excerpts showed: a reader asking for
        // "adopted" got every chapter whose metadata happened to say so.
        assert.equal(matches('adopted'), 0);
        assert.equal(matches('rating'), 0);
        assert.equal(matches('aliases'), 0);
        assert.equal(matches('statediagram'), 0, 'diagram source is not prose');

        // The prose beside those fences is still there, so this is a narrower
        // index and not an emptier one.
        assert.equal(matches('"waits here until it is triaged"'), 1);
    });
});

test('an excerpt reads as prose rather than as fence debris', async () => {
    await withFixture(({ all }) => {
        const [hit] = all(`
            SELECT chapter.slug, snippet(chapter_fts, 1, '', '', '...', 24) AS excerpt
            FROM chapter_fts JOIN chapter ON chapter.id = chapter_fts.rowid
            WHERE chapter_fts MATCH 'captured'
        `);

        assert.equal(hit.slug, 'aggregate-inbox-item');
        assert.equal(
            hit.excerpt,
            'Aggregate: Inbox Item\n\nA captured note waits here until it is triaged.');
        // `snippet()` returns the indexed column, so this is the assertion that
        // the fix is at the index and not post-processed on the way out.
        assert.doesNotMatch(hit.excerpt, /```/);
        assert.doesNotMatch(hit.excerpt, /aliases:/);
    });
});

test('a heading line inside a fence is no chapter, and the prose around it stays in one', async () => {
    await withFixture(({ all }) => {
        // `# Regenerate the index` sits inside the bash fence. Since devbook 1.19
        // `parseDocument` skips fenced blocks when it looks for headings, so it
        // starts no chapter: the prose on both sides of the fence is the one
        // chapter's, and the fence lines are still not prose.
        const rows = all("SELECT * FROM chapter WHERE path = '.devbook/domain/inbox/features.md' ORDER BY line");
        assert.equal(rows.length, 1);

        const [file] = rows;
        assert.equal(
            file.search_text,
            'Inbox Features\n\nRouting moves a triaged item onward.\n\nMore prose after the fence.');
        assert.match(file.text, /Update-KnowledgeIndex/, 'the verbatim slice keeps the command');
        assert.equal(all("SELECT 1 FROM chapter WHERE slug = 'regenerate-the-index'").length, 0);
        assert.equal(all("SELECT rowid FROM chapter_fts WHERE chapter_fts MATCH 'ps1'").length, 0);
    });
});

test('the domain outline follows the convention: no root document since contract 39, the contexts by name', async () => {
    await withFixture(({ all }) => {
        const top = all(`
            SELECT name, type, is_root FROM outline_entry
            WHERE scope = '.devbook/domain' AND parent_id IS NULL ORDER BY ordinal
        `);

        // Not the stray file's legacy, inbox, billing.
        assert.deepEqual(top.map((row) => row.name), ['billing', 'inbox', 'legacy']);
        assert.deepEqual(top.map((row) => row.is_root), [0, 0, 0]);
        assert.deepEqual(top.map((row) => row.type), ['directory', 'directory', 'directory']);
    });
});

test('within a context, context.md is the root, then the convention slots, then the rest by name', async () => {
    await withFixture(({ all }) => {
        // Not the stray file's notes.md root and features-before-domain order.
        assert.deepEqual(namesUnder(all, '.devbook/domain', 'inbox'), [
            'context.md', 'domain.md', 'features.md', 'dependencies.md', 'notes.md',
        ]);

        const root = all(`
            SELECT e.name FROM outline_entry e JOIN outline_entry p ON p.id = e.parent_id
            WHERE e.scope = '.devbook/domain' AND p.name = 'inbox' AND e.is_root = 1
        `);
        assert.deepEqual(root.map((row) => row.name), ['context.md']);

        // A directory is titled by its own root document.
        const inbox = all("SELECT title FROM outline_entry WHERE scope = '.devbook/domain' AND name = 'inbox'")[0];
        assert.equal(inbox.title, 'Inbox');
    });
});

test('index: root wins over the convention root', async () => {
    await withFixture(({ all }) => {
        assert.deepEqual(namesUnder(all, '.devbook/domain', 'billing'), ['overview.md', 'context.md']);

        const rows = all(`
            SELECT e.name, e.is_root FROM outline_entry e JOIN outline_entry p ON p.id = e.parent_id
            WHERE e.scope = '.devbook/domain' AND p.name = 'billing' ORDER BY e.ordinal
        `);
        assert.deepEqual(rows.map((row) => row.is_root), [1, 0]);
    });
});

test('a numbered set sorts by number, unnumbered entries after it', async () => {
    await withFixture(({ all }) => {
        // Filename sort would put 10-quality.md before 9-risks.md.
        assert.deepEqual(namesUnder(all, '.devbook/architecture', null), [
            '01-introduction.md', '9-risks.md', '10-quality.md', 'about.md',
        ]);
    });
});

test('tech/ reads its root, its pinned first file, the rest, then its pinned last file', async () => {
    await withFixture(({ all }) => {
        assert.deepEqual(namesUnder(all, '.devbook/tech', null), [
            'technology-graph.md', 'shared.md', 'desktop.md', 'tooling.md',
        ]);
    });
});

test('the repository scope lists the areas in the generator order, not a stray file\'s', async () => {
    await withFixture(({ all }) => {
        const areas = all(`
            SELECT name, kind, title FROM outline_entry
            WHERE scope = '.' AND parent_id IS NULL ORDER BY ordinal
        `);
        assert.deepEqual(areas.map((row) => row.name), ['.devbook/architecture', '.devbook/domain', '.devbook/tech']);
        assert.deepEqual(areas.map((row) => row.kind), ['architecture', 'domain', 'tech']);
        // domain/ has no root document since contract 39, so its area takes the folder's name.
        assert.equal(areas[1].title, '.devbook/domain');
    });
});

test('outline rows carry a tech/ rating in status and the entry kind', async () => {
    await withFixture(({ all }) => {
        const row = (path) => all('SELECT status, kind FROM outline_entry WHERE path = ?', path)[0];

        // A `tech/` file's `rating` (contract 38), in the column `status` filled.
        assert.equal(row('.devbook/tech/shared.md').status, 'adopted');
        // No other folder carries one, and nothing rests at a folder value.
        assert.equal(row('.devbook/domain/inbox/context.md').status, null);
        assert.equal(row('.devbook/domain/legacy/domain.md').status, null);
        // A file's resolved `type` is its kind.
        assert.equal(row('.devbook/domain/inbox/context.md').kind, 'context');
        // A directory has no kind of its own, so it takes its folder's.
        assert.equal(row('.devbook/domain/inbox').kind, 'domain');
    });
});

test('a directory with no root is an outline problem, and a stray _reading-order.json is none', async () => {
    await withFixture(({ all }) => {
        const problems = all("SELECT scope, severity, path, message FROM problem WHERE path LIKE '%legacy%' AND scope = '.devbook/domain'");
        assert.equal(problems.length, 1, JSON.stringify(problems));
        assert.equal(problems[0].severity, 'warning');
        assert.equal(problems[0].path, '.devbook/domain/legacy');
        assert.match(problems[0].message, /context\.md/);

        assert.equal(all("SELECT 1 FROM problem WHERE message LIKE '%_reading-order%'").length, 0);
        assert.equal(all("SELECT 1 FROM problem WHERE path LIKE '.devbook/tech/%' OR path LIKE '.devbook/architecture/%'").length, 0);
    });
});

test('a tech/ rating lands in the status columns, and no other folder carries one', async () => {
    await withFixture(({ all }) => {
        const chapter = all("SELECT status FROM chapter WHERE path = '.devbook/tech/desktop.md'")[0];
        assert.equal(chapter.status, 'adopted');
        const node = all("SELECT status FROM node WHERE id = '.devbook/tech/desktop.md'")[0];
        assert.equal(node.status, 'adopted');

        assert.deepEqual(all('SELECT DISTINCT folder FROM chapter WHERE status IS NOT NULL').map((row) => row.folder), ['tech']);
        assert.deepEqual(
            all('SELECT DISTINCT folder FROM node WHERE status IS NOT NULL AND folder IS NOT NULL').map((row) => row.folder),
            ['tech']);
        assert.equal(all('SELECT 1 FROM chapter WHERE sync IS NOT NULL').length, 0);
        assert.equal(all('SELECT 1 FROM node WHERE sync IS NOT NULL').length, 0);
    });
});

test('open_annotations is zero: contract 38 retired the annotation fence', async () => {
    await withFixture(({ all, counts }) => {
        assert.equal(all('SELECT 1 FROM chapter WHERE open_annotations <> 0').length, 0);
        assert.equal(counts.open_annotations, 0);
    });
});

test('a scope filter returns only that folder', async () => {
    await withFixture(({ all }) => {
        const paths = all("SELECT DISTINCT path FROM node WHERE folder = 'tech' ORDER BY path").map((r) => r.path);
        assert.ok(paths.length > 0);
        assert.ok(paths.every((p) => p.startsWith('.devbook/tech/')), `leaked out of tech: ${paths}`);

        const chapters = all("SELECT DISTINCT path FROM chapter WHERE folder = 'domain'").map((r) => r.path);
        assert.ok(chapters.length > 0);
        assert.ok(chapters.every((p) => p.startsWith('.devbook/domain/')), `leaked out of domain: ${chapters}`);

        const outline = all("SELECT DISTINCT path FROM outline_entry WHERE scope = '.devbook/tech'").map((r) => r.path);
        assert.ok(outline.every((p) => p.startsWith('.devbook/tech/')), `leaked out of tech: ${outline}`);
    });
});

test('list-valued metadata becomes attribute rows, references become edges', async () => {
    await withFixture(({ all }) => {
        const aliases = all("SELECT value FROM node_attribute WHERE name = 'aliases' ORDER BY value");
        assert.deepEqual(aliases.map((row) => row.value), ['Entry', 'Inbox Entry']);

        const tests = all("SELECT node_id, value FROM node_attribute WHERE name = 'tests' ORDER BY rowid");
        assert.deepEqual(tests.map((row) => ({ ...row })), [
            { node_id: '.devbook/domain/inbox/domain.md#aggregate-inbox-item', value: 'unit:dotnet:Inbox.Tests.Keeps_text' },
            { node_id: '.devbook/domain/inbox/domain.md#aggregate-inbox-item', value: 'e2e:playwright:inbox.spec.ts#capture' },
        ]);

        const related = all("SELECT target FROM edge WHERE type = 'related' AND source = '.devbook/domain/inbox/domain.md'");
        assert.deepEqual(related.map((row) => row.target), ['.devbook/tech/shared.md']);
    });
});

test('an _archify folder is skipped and has no table', async () => {
    await withFixture(({ all }) => {
        assert.deepEqual(all("SELECT path FROM chapter WHERE path LIKE '%/_archify/%'"), []);
        assert.deepEqual(all("SELECT name FROM sqlite_master WHERE name LIKE 'archify%'"), []);
    });
});

test('every demo is a row, paired with the page its name says when that page is there', async () => {
    await withFixture(({ all, counts }) => {
        const rows = all('SELECT path, folder, page_path, size FROM demo ORDER BY path');
        assert.deepEqual(rows.map((row) => [row.path, row.page_path]), [
            ['.devbook/domain/billing/refunds.demo.html', null],
            ['.devbook/domain/inbox/demo.html', '.devbook/domain/inbox/context.md'],
            ['.devbook/domain/inbox/features.demo.html', '.devbook/domain/inbox/features.md'],
            ['.devbook/domain/inbox/triage.demo.html', null],
        ]);
        assert.ok(rows.every((row) => row.folder === 'domain' && row.size > 0), JSON.stringify(rows));
        assert.equal(counts.demo, 4);

        // A demo has no reading position.
        assert.equal(all("SELECT 1 FROM outline_entry WHERE name LIKE '%.html'").length, 0);
        assert.equal(all("SELECT 1 FROM chapter WHERE path LIKE '%.html'").length, 0);
    });
});

test("a chapter's demo field is one link per place, a quoted address kept whole and a split one joined back", async () => {
    await withFixture(({ all, counts }) => {
        const rows = all('SELECT chapter_path, slug, line, ordinal, demo_path, address FROM demo_link ORDER BY ordinal');
        assert.deepEqual(rows.map((row) => [row.ordinal, row.demo_path, row.address]), [
            [0, '.devbook/domain/inbox/features.demo.html', 'capture?flags=starred,pinned'],
            [1, '.devbook/domain/inbox/triage.demo.html', 'queue/row?role=owner&flags=bulk,undo'],
            [2, '.devbook/domain/inbox/missing.demo.html', null],
        ]);
        assert.ok(rows.every((row) => row.chapter_path === '.devbook/domain/inbox/features.md' && row.slug === 'inbox-features' && row.line === 1));
        assert.equal(counts.demo_link, 3);
    });
});

test('a demo nothing pairs with is a problem; one only a field names is not', async () => {
    await withFixture(({ all }) => {
        // Reported once, by the generator's own demo lint: the database build
        // adds no second row for a generator that checks demos itself.
        const problems = all("SELECT scope, severity, path, message FROM problem WHERE path LIKE '%.demo.html'");
        assert.deepEqual(problems.map((row) => row.path), ['.devbook/domain/billing/refunds.demo.html']);
        assert.equal(problems[0].severity, 'error');
        assert.match(problems[0].message, /no page beside it and no chapter's `demo` field names it/);
    });
});

test('the database holds no chapter_embedding table: search is full-text alone', async () => {
    await withFixture(({ all, counts }) => {
        assert.equal(all("SELECT count(*) AS c FROM sqlite_master WHERE name = 'chapter_embedding'")[0].c, 0);
        assert.equal(counts.chapter_embedding, undefined);
    });
});

test('the build leaves no temporary file and no journal sidecar behind', async () => {
    await withFixture(async ({ root }) => {
        const written = await readdir(join(root, '_meta'));
        assert.deepEqual(written.sort(), ['devbook.db']);
    });
});

test("this repository's own corpus builds", async () => {
    // Built into a temp file: nothing this suite builds belongs anywhere else.
    const scratch = await mkdtemp(join(tmpdir(), 'devbook-db-repo-'));
    const target = join(scratch, 'devbook.db');
    try {
        const counts = await buildDatabase(DEFAULT_ROOT, target);

        assert.ok(counts.files > 100, `only ${counts.files} markdown files were indexed`);
        assert.ok(counts.chapter > counts.files, 'every file should contribute at least one chapter');
        assert.ok(counts.node > 0 && counts.edge > 0, 'the graph came out empty');
        assert.ok(counts.outline_entry > 0, 'the outline came out empty');

        const db = new DatabaseSync(target, { readOnly: true });
        try {
            const blocking = db.prepare("SELECT scope, path, message FROM problem WHERE severity = 'error'").all();
            assert.equal(blocking.length, 0, `errors recorded:\n${blocking.map((p) => `${p.path}: ${p.message}`).join('\n')}`);

            // Every scope the repository adopts produced an outline, so a folder
            // that quietly stopped resolving cannot pass as "nothing to order".
            const scopes = db.prepare('SELECT DISTINCT scope FROM outline_entry ORDER BY scope').all().map((r) => r.scope);
            assert.deepEqual(scopes, ['.', '.devbook/ai', '.devbook/architecture', '.devbook/design', '.devbook/domain', '.devbook/tech']);

            // The domain folder has no root document since contract 39: it opens on its first context by name.
            const first = db.prepare("SELECT name, is_root FROM outline_entry WHERE scope = '.devbook/domain' AND parent_id IS NULL AND ordinal = 0").get();
            assert.deepEqual({ ...first }, { name: 'brain', is_root: 0 });
        } finally {
            db.close();
        }
    } finally {
        await rm(scratch, { recursive: true, force: true });
    }
});

/**
 * This repository's own corpus, built once and shared by the cases below it.
 *
 * A fixture cannot answer what these ask. "Does an excerpt read as prose" is a
 * question about seventy-two authored documents whose metadata blocks are the
 * densest thing in them, and the defect this pair pins was reported against the
 * real corpus rather than against anything a test wrote.
 */
let repositoryCorpus = null;

function withRepositoryCorpus() {
    repositoryCorpus ??= (async () => {
        // Into a temp file, for the reason the case above gives.
        const scratch = await mkdtemp(join(tmpdir(), 'devbook-db-corpus-'));
        const target = join(scratch, 'devbook.db');
        await buildDatabase(DEFAULT_ROOT, target);
        const db = new DatabaseSync(target, { readOnly: true });
        return { scratch, db, all: (sql, ...p) => db.prepare(sql).all(...p) };
    })();

    return repositoryCorpus;
}

after(async () => {
    if (!repositoryCorpus) return;
    const { scratch, db } = await repositoryCorpus;
    db.close();
    await rm(scratch, { recursive: true, force: true });
});

test("an excerpt from this repository's corpus reads as prose, not fence debris", async () => {
    const { all } = await withRepositoryCorpus();

    // The chapter QA reported, since folded from `naming.md` into the aggregate it
    // named. Searching for a word in its first sentence used to return the tail
    // of its ```meta block:
    //   "...draft aliases: [KnowledgeNote, Note] related: [...] ``` The durable"
    // A phrase rather than the word: since its lifecycle moved into the
    // chapter, "organized" also names a state the diagram's notes list first.
    const [hit] = all(`
        SELECT snippet(chapter_fts, 1, '', '', '...', 24) AS excerpt
        FROM chapter_fts JOIN chapter ON chapter.id = chapter_fts.rowid
        WHERE chapter_fts MATCH '"organized unit"' AND chapter.path = '.devbook/domain/brain/domain.md'
            AND chapter.slug = 'knowledge-note'
    `);

    assert.ok(hit, 'expected .devbook/domain/brain/domain.md#knowledge-note to match "organized unit"');
    assert.match(hit.excerpt, /An organized unit of project knowledge/);
    assert.doesNotMatch(hit.excerpt, /```/);
    assert.doesNotMatch(hit.excerpt, /\b(status|aliases|related|type):/);

    // And not that one chapter only: an excerpt is a window onto the indexed
    // column, so no fenced block anywhere in the corpus may still be in one.
    // A line that *opens or closes* a fence is the test — prose that mentions
    // ```meta mid-sentence, or a table cell holding ``` as inline code, is a
    // reader's own words and stays.
    const fenced = all('SELECT path, slug, search_text FROM chapter')
        .filter((row) => /^ {0,3}(```|~~~)/m.test(row.search_text))
        .map((row) => `${row.path}#${row.slug}`);
    assert.deepEqual(fenced, [], 'a fenced block survived into the search text');
});

test("`adopted` no longer matches a chapter that only says so in its metadata", async () => {
    const { all } = await withRepositoryCorpus();

    const metadataOnly = all(`
        SELECT path, slug FROM chapter
        WHERE text LIKE '%rating: adopted%' AND lower(search_text) NOT LIKE '%adopted%'
    `);
    assert.ok(
        metadataOnly.length > 20,
        `only ${metadataOnly.length} chapters carry "rating: adopted" without saying "adopted" in prose; the case has no teeth`);

    const matched = new Set(all(`
        SELECT chapter.path || '#' || chapter.slug AS reference
        FROM chapter_fts JOIN chapter ON chapter.id = chapter_fts.rowid
        WHERE chapter_fts MATCH 'adopted'
    `).map((row) => row.reference));

    const leaked = metadataOnly
        .map((row) => `${row.path}#${row.slug}`)
        .filter((reference) => matched.has(reference));

    assert.deepEqual(leaked, [], 'these chapters match "adopted" on their metadata block alone');

    // The measured effect, not just the absence of one: before contract 38,
    // 444 of 1124 chapters matched "draft" when the fence was indexed as prose.
    assert.ok(
        matched.size < metadataOnly.length,
        `"adopted" still matches ${matched.size} chapters, more than the ${metadataOnly.length} whose fence says so`);
});

test('the repository root is where this file thinks it is', () => {
    assert.equal(DEFAULT_ROOT, REPO);
});

// Devbook contract 39 adds the C4 `image` view: a component's code, drawn from a
// generated Mermaid file. The installed generator's `c4-graph.mjs` gives its view
// node `kind: "image"` and the file as `source`, read here from a workspace
// written into the fixture, and the writer must keep that source as an attribute —
// the one the C# builder writes (DevbookBuilderParityTests'
// The_app_matches_the_node_writer_on_an_image_view_with_its_generated_source).
const IMAGE_VIEW = {
    '.devbook/architecture/workspace.dsl': [
        'workspace "Image" {',
        '    !identifiers hierarchical',
        '    model {',
        '        shop = softwareSystem "Shop" "Sells things." {',
        '            api = container "API" "Takes orders." {',
        '                orders = component "Orders" "Order handling."',
        '            }',
        '        }',
        '    }',
        '    views {',
        '        image shop.api.orders orders-code {',
        '            title "Orders code"',
        '            mermaid c4/generated/code/orders.mmd',
        '        }',
        '    }',
        '}',
        '',
    ].join('\n'),
    '.devbook/architecture/c4/generated/code/orders.mmd': 'classDiagram\n    class Order\n',
    '.devbook/architecture/building-blocks/orders.md':
        `# Orders\n\n${meta({ c4: '[shop.api.orders]' })}\n\n## Structure\n\n![Orders code](c4:orders-code)\n`,
};

/** An invariant naming the code rule that enforces it (devbook contract 41), and one that names none. */
const RULE_INVARIANTS = {
    '.devbook/domain/inbox/domain.inbox-item.invariants.md': [
        '# Inbox item invariants',
        '',
        meta({ type: 'invariants' }),
        '',
        '## Invariant: A captured item keeps its text',
        '',
        meta({ type: 'invariant', tests: 'unit:dotnet:Inbox.Tests.Keeps_text', rule: 'inbox.inbox-item.keeps-text' }),
        '',
        '## Invariant: An item is triaged once',
        '',
        meta({ type: 'invariant' }),
        '',
    ].join('\n'),
};

test('an invariant\'s rule is a node attribute, queryable by its id', async () => {
    const root = await writeFixture();
    const target = join(root, '_meta', 'devbook.db');
    try {
        for (const [relPath, content] of Object.entries(RULE_INVARIANTS)) {
            const file = join(root, ...relPath.split('/'));
            await mkdir(dirname(file), { recursive: true });
            await writeFile(file, content, 'utf8');
        }
        await buildDatabase(root, target, await fixtureGenerator(root));

        const db = new DatabaseSync(target, { readOnly: true });
        try {
            const rules = db.prepare("SELECT node_id, value FROM node_attribute WHERE name = 'rule'").all();
            assert.deepEqual(rules.map((row) => ({ ...row })), [
                {
                    node_id: '.devbook/domain/inbox/domain.inbox-item.invariants.md#invariant-a-captured-item-keeps-its-text',
                    value: 'inbox.inbox-item.keeps-text',
                },
            ]);
        } finally {
            db.close();
        }
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});

test('a C4 image view keeps its generated source as a node attribute', async () => {
    const root = await writeFixture();
    const target = join(root, '_meta', 'devbook.db');
    try {
        for (const [relPath, content] of Object.entries(IMAGE_VIEW)) {
            const file = join(root, ...relPath.split('/'));
            await mkdir(dirname(file), { recursive: true });
            await writeFile(file, content, 'utf8');
        }
        await buildDatabase(root, target, await fixtureGenerator(root));

        const db = new DatabaseSync(target, { readOnly: true });
        try {
            const node = db.prepare("SELECT type, kind, label FROM node WHERE id = 'c4-view:orders-code'").get();
            assert.deepEqual({ ...node }, { type: 'view', kind: 'image', label: 'Orders code' });
            const sources = db.prepare("SELECT node_id, value FROM node_attribute WHERE name = 'source'").all();
            assert.deepEqual(sources.map((row) => ({ ...row })), [
                { node_id: 'c4-view:orders-code', value: '.devbook/architecture/c4/generated/code/orders.mmd' },
            ]);
            // The release's other view fields are the graph's, not the database's.
            const others = db.prepare("SELECT name FROM node_attribute WHERE node_id = 'c4-view:orders-code' AND name != 'source'").all();
            assert.deepEqual(others, []);
        } finally {
            db.close();
        }
    } finally {
        await rm(root, { recursive: true, force: true });
    }
});
