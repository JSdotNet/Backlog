#!/usr/bin/env node
// check-metadata.mjs — the metadata half of the devbook gate.
//
//   node tools/devbook/check-metadata.mjs [--root <path>]
//
// `.devbook/_tools/devbook-meta/metadata.mjs` exports `validateDocument`, which
// is what knows a folder's `status` ladder, its `type` vocabulary, and which
// fields a `meta` block may carry. `build.mjs --check` beside it resolves
// references and says nothing about values — which is how a chapter once
// carried `status: idea`, a word in no folder's vocabulary, through every run of
// a workflow step named "Check references and metadata blocks" (issue #241).
//
// This is the caller, and it is deliberately a separate file rather than an
// edit to the generator: everything under `.devbook/_tools/` is materialized by
// the devbook plugin and refreshed by `devbook:update`, never edited here. So
// the CI wiring is repo-native too: `.github/workflows/devbook-metadata.yml`.
//
// It also holds local ADR 0079 §6, which no installed checker knows: every
// `### Invariant:` chapter under `.devbook/domain/` is ruled (`rule:` in its
// meta), open (`Enforced at: open`) or structure (`Enforced at: structure — …`,
// and then no `rule:`), exactly one of the three. One that is none of them
// blocks: the baseline that once excused the last fourteen is gone. A
// structure line whose holder is a computed shape names its ordinary test on
// the same line — `; its ordinary test is `<Class>`` or `<Class.Method>`` —
// and that test must be declared in a test source of this repository.
//
// The root-level layout (`.domain/`, `.arc42/`, ...) and the predecessor
// generator that validated it are retired (local ADR 0016); only the folders
// under `.devbook/` are gated.

import { readdir, readFile, stat } from 'node:fs/promises';
import { dirname, join, resolve, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

import * as installedChecker from '../../.devbook/_tools/devbook-meta/metadata.mjs';
import { DEVBOOK_FOLDERS } from '../../.devbook/_tools/devbook-meta/graph.mjs';

const { validateDocument } = installedChecker;

const HERE = dirname(fileURLToPath(import.meta.url));

/** The repository root, two levels up from `tools/devbook/`. */
export const DEFAULT_ROOT = resolve(HERE, '..', '..');

/** The folders under `.devbook/`, as the installed devbook generator at
 *  `.devbook/_tools/devbook-meta/` names them. Only the ones present are
 *  scanned. */
export { DEVBOOK_FOLDERS };

/** Generated output and vendored trees hold no authored `meta` blocks. `_meta`
 *  is JSON rather than Markdown and `_archify` is another repository's leftover
 *  Archify renders (local ADR 0057 §4), but both are skipped by name so a future
 *  `.md` in either cannot quietly join the corpus. */
const SKIPPED_DIRECTORIES = new Set(['_meta', '_archify', 'node_modules', '.git']);

/** A field the folder's schema does not list.
 *
 *  `validateDocument` reports it at warning severity, and this gate treats it as
 *  blocking anyway: a field the schema does not know is the same class of defect
 *  as a value the schema does not know, and issue #241 is about that whole class
 *  passing silently, not about `status` alone. */
const UNRECOGNIZED_FIELD = /has unrecognized field `([^`]+)`/;

/** The fields that place an `ai/` chapter on the delivery path (devbook
 *  contract 35): `stage` and `layer` from fixed vocabularies, `substage` as
 *  `<stage>/<word>` under a stage the chapter lists, `feeds` as
 *  `"<path>#<anchor>: <label>"`, and `evidence` as one word.
 *
 *  The checks themselves are the installed checker's `aiChapterIssues`, reached
 *  through `validateDocument`, and they keep its severities: a word outside a
 *  vocabulary, a malformed `substage`, an unlabelled `feeds` entry, a list or
 *  unknown `evidence`, and any of the five on a file-level block are errors and
 *  block here; a chapter placed nowhere and a missing **Moves up when** bullet
 *  are warnings and stay advisory, as they do in `build.mjs --check`. None of
 *  the five reaches `UNRECOGNIZED_FIELD`, because the `ai` schema lists them. */
export const AI_PLACEMENT_FIELDS = ['stage', 'substage', 'layer', 'feeds', 'evidence'];

/** The installed checker's placement vocabularies, or a thrown error naming
 *  `devbook:update` when `.devbook/_tools/devbook-meta/` predates contract 35.
 *  A stale checker would report `substage`, `layer`, `feeds` and `evidence` as
 *  unrecognized fields — blocking here — and still accept a DevOps loop word in
 *  `stage`, which is the wrong verdict both ways rather than a missing one. */
export function placementVocabulary(checker = installedChecker) {
    const { AI_STAGES, AI_LAYERS, AI_EVIDENCE, aiChapterIssues } = checker;
    if (!Array.isArray(AI_STAGES) || !Array.isArray(AI_LAYERS) || !Array.isArray(AI_EVIDENCE)
        || typeof aiChapterIssues !== 'function') {
        throw new Error(
            'The installed devbook checker at .devbook/_tools/devbook-meta/ predates contract 35 '
            + `and cannot check ${AI_PLACEMENT_FIELDS.join(', ')}. Run devbook:update.`
        );
    }
    return { stages: AI_STAGES, layers: AI_LAYERS, evidence: AI_EVIDENCE };
}

/** The folder whose `### Invariant:` chapters must say how they are enforced. */
const DOMAIN_FOLDER = '.devbook/domain';

const INVARIANT_HEADING = /^###\s+Invariant:\s*(.+?)\s*$/;
const ENDS_SECTION = /^#{1,3}\s/;
const FENCE = /^\s*(`{3,}|~{3,})/;
const RULE_FIELD = /^rule\s*:/;
const ENFORCED_AT = /^Enforced at:\s*(.*)$/;
const STRUCTURE_HOLDER = /^structure\s+—\s+(\S.*)$/;

/** A holder that says it is a computed shape: it says "computed" or
 *  "computes", or it already carries an ordinary-test clause. ADR 0079 §6's
 *  other structure kinds — a type's shape, a negative, a default value — say
 *  neither and are never asked for a test. */
const COMPUTED_SHAPE = /\bcomput(?:ed|es)\b|\bordinary tests?\b/i;

/** The one form that names the ordinary test: `Class` or `Class.Method`,
 *  backticked, after `; its ordinary test is`. */
const ORDINARY_TEST = /;\s*its ordinary test is `([A-Za-z_]\w*)(?:\.([A-Za-z_]\w*))?`/;

/** The test source trees a named ordinary test is looked up in: every project
 *  under `tests/`, and each library's own `tests/` under `src/Libraries/`. */
const TEST_SOURCE_ROOTS = ['tests'];
const LIBRARY_ROOT = join('src', 'Libraries');
const SKIPPED_SOURCE_DIRECTORIES = new Set(['bin', 'obj', 'node_modules', '.git']);
const TYPE_DECLARATION = /\b(?:record\s+(?:class|struct)|class|record|struct)\s+([A-Za-z_]\w*)/g;

/**
 * What a structure holder claims about its ordinary test (local ADR 0079 §6):
 * `null` when it is no computed shape, else `{ test }` — the named test as
 * written with its `className` and optional `methodName`, or `test: null` when
 * it says it is computed but carries no well-formed clause.
 */
export function ordinaryTestClaim(holder) {
    if (!holder || !COMPUTED_SHAPE.test(holder)) return null;
    const named = ORDINARY_TEST.exec(holder);
    if (!named) return { test: null };
    const [, className, methodName] = named;
    return { test: methodName ? `${className}.${methodName}` : className, className, methodName };
}

/**
 * The `### Invariant:` chapters of one Markdown document, each with the states
 * it carries (local ADR 0079 §6): `rule` when its first `meta` block has a
 * `rule:` field, `open` and `structure` when an `Enforced at:` line outside a
 * fence opens with that word. `structureNamesNothing` is a `structure` line with
 * no `— <what holds it>` after it; `structureHolder` is that `<what holds it>`.
 */
export function invariantChapters(markdown) {
    const chapters = [];
    let current = null;
    let fence = null;

    markdown.split(/\r?\n/).forEach((line, index) => {
        const fenceMatch = FENCE.exec(line);
        if (fence) {
            if (fenceMatch && fenceMatch[1][0] === fence.marker[0] && fenceMatch[1].length >= fence.marker.length && line.trim() === fenceMatch[1]) {
                if (current && fence.meta) current.metaSeen = true;
                fence = null;
            } else if (current && fence.meta && !current.metaSeen && RULE_FIELD.test(line.trim())) {
                current.rule = true;
            }
            return;
        }
        if (fenceMatch) {
            fence = { marker: fenceMatch[1], meta: /^\s*(`{3,}|~{3,})\s*meta\s*$/.test(line) };
            return;
        }

        const heading = INVARIANT_HEADING.exec(line);
        if (heading) {
            current = {
                title: heading[1], line: index + 1,
                rule: false, open: false, structure: false, structureNamesNothing: false, structureHolder: null,
                metaSeen: false
            };
            chapters.push(current);
            return;
        }
        if (ENDS_SECTION.test(line)) {
            current = null;
            return;
        }

        const enforced = current && ENFORCED_AT.exec(line);
        if (!enforced) return;
        const value = enforced[1].trim();
        if (/^open(\s|$)/.test(value)) current.open = true;
        if (/^structure(\s|$)/.test(value)) {
            current.structure = true;
            const holder = STRUCTURE_HOLDER.exec(value);
            if (holder) current.structureHolder = holder[1];
            else current.structureNamesNothing = true;
        }
    });

    return chapters.map(({ metaSeen, ...chapter }) => chapter);
}

/** What is wrong with one invariant chapter's enforcement, or `null`. `unmarked`
 *  says it carries none of the three states. `resolveTest(className,
 *  methodName)` answers `resolved`, `no-class` or `no-method` for a computed
 *  shape's named ordinary test; without it the name is checked for form only. */
export function enforcementIssue(chapter, resolveTest) {
    const states = ['rule', 'open', 'structure'].filter((state) => chapter[state]);
    if (states.length === 0) {
        return {
            unmarked: true,
            message: `invariant "${chapter.title}" carries none of a \`rule:\` meta field, `
                + '`Enforced at: open` or `Enforced at: structure — <what holds it>` (local ADR 0079 §6)'
        };
    }
    if (chapter.rule && chapter.structure) {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" carries both a \`rule:\` meta field and \`Enforced at: structure\`; `
                + 'a structure invariant has no rule — drop one (local ADR 0079 §6)'
        };
    }
    if (states.length > 1) {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" carries more than one of ${states.map((state) => `\`${state}\``).join(', ')}; `
                + 'it is ruled, open or structure, exactly one (local ADR 0079 §6)'
        };
    }
    if (chapter.structureNamesNothing) {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" reads \`Enforced at: structure\` without \`— <what holds it>\` (local ADR 0079 §6)`
        };
    }
    const claim = chapter.structure ? ordinaryTestClaim(chapter.structureHolder) : null;
    if (!claim) return null;
    if (!claim.test) {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" is held by a computed shape without \`; its ordinary test is \`<Test>\`\` `
                + 'on its `Enforced at: structure` line — one backticked `Class` or `Class.Method` (local ADR 0079 §6)'
        };
    }
    const found = resolveTest ? resolveTest(claim.className, claim.methodName) : 'resolved';
    if (found === 'no-class') {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" names the ordinary test \`${claim.test}\`, and no test source declares `
                + `the class \`${claim.className}\` (local ADR 0079 §6)`
        };
    }
    if (found === 'no-method') {
        return {
            unmarked: false,
            message: `invariant "${chapter.title}" names the ordinary test \`${claim.test}\`, and \`${claim.className}\` `
                + `declares no method \`${claim.methodName}\` (local ADR 0079 §6)`
        };
    }
    return null;
}

/** Every `.cs` beneath `directory`, skipping build output. */
async function csharpUnder(directory, found = []) {
    let entries;
    try {
        entries = await readdir(directory, { withFileTypes: true });
    } catch {
        return found;
    }
    for (const entry of entries) {
        if (entry.isDirectory()) {
            if (!SKIPPED_SOURCE_DIRECTORIES.has(entry.name)) await csharpUnder(join(directory, entry.name), found);
        } else if (entry.name.endsWith('.cs')) {
            found.push(join(directory, entry.name));
        }
    }
    return found;
}

/**
 * Index this repository's test sources once and answer the resolver
 * `enforcementIssue` takes: `resolved` when a class of that name is declared in
 * a test source (and, with a method, the method is declared in one of that
 * class's files), else `no-class` or `no-method`. Read from `tests/` and each
 * `src/Libraries/<library>/tests/`.
 */
export async function indexTestSources(root = DEFAULT_ROOT) {
    const repoRoot = resolve(root);
    const directories = TEST_SOURCE_ROOTS.map((folder) => join(repoRoot, folder));
    try {
        const libraries = await readdir(join(repoRoot, LIBRARY_ROOT), { withFileTypes: true });
        for (const library of libraries) {
            if (library.isDirectory()) directories.push(join(repoRoot, LIBRARY_ROOT, library.name, 'tests'));
        }
    } catch {
        // No libraries folder: only `tests/` is indexed.
    }

    /** class name -> the texts of the files that declare it (partials span several). */
    const classes = new Map();
    for (const directory of directories) {
        for (const file of await csharpUnder(directory)) {
            const text = await readFile(file, 'utf8');
            for (const [, name] of text.matchAll(TYPE_DECLARATION)) {
                if (!classes.has(name)) classes.set(name, []);
                classes.get(name).push(text);
            }
        }
    }

    return (className, methodName) => {
        const texts = classes.get(className);
        if (!texts) return 'no-class';
        if (!methodName) return 'resolved';
        // A declaration, not a call: a return type (`void`, `Task`, `ValueTask` or a generic's `>`) before the name.
        const declared = new RegExp(`(?:\\b(?:void|Task|ValueTask)|>)\\s+${methodName}\\s*\\(`);
        return texts.some((text) => declared.test(text)) ? 'resolved' : 'no-method';
    };
}

/** Whether a finding blocks the build or is only worth printing. */
export function classify(issue) {
    if (issue.severity === 'error') return 'blocking';
    if (issue.severity === 'warning' && UNRECOGNIZED_FIELD.test(issue.message)) return 'blocking';
    return 'advisory';
}

/** Whether `directory` exists and is one. A knowledge folder this repository has
 *  not adopted is skipped; one it *has* adopted that yields no files is a walker
 *  fault, and the two have to be told apart before the tally is built. */
async function isDirectory(directory) {
    try {
        return (await stat(directory)).isDirectory();
    } catch {
        return false;
    }
}

/** Every `.md` beneath `directory`, depth first, skipping generated trees.
 *
 *  An unreadable sub-directory is skipped rather than thrown, so one permission
 *  fault deep in a tree cannot take the whole gate down. The top-level folder is
 *  not covered by that: `checkRepository` checks it with `isDirectory` first, and
 *  a folder that is present but scans nothing is reported — silently covering
 *  four folders instead of five is the failure mode this gate exists to prevent. */
async function markdownUnder(directory, found = []) {
    let entries;
    try {
        entries = await readdir(directory, { withFileTypes: true });
    } catch {
        return found;
    }

    for (const entry of entries.sort((a, b) => a.name.localeCompare(b.name))) {
        if (entry.isDirectory()) {
            if (SKIPPED_DIRECTORIES.has(entry.name)) continue;
            await markdownUnder(join(directory, entry.name), found);
        } else if (entry.name.endsWith('.md')) {
            found.push(join(directory, entry.name));
        }
    }

    return found;
}

/**
 * Validate every chapter in every adopted knowledge folder under `root`.
 *
 * Returns the findings split three ways plus a per-folder tally, rather than a
 * pass/fail: the caller decides what to print and what to exit on, and the tests
 * assert on the parts separately.
 */
export async function checkRepository(root = DEFAULT_ROOT, { resolveTest } = {}) {
    const repoRoot = resolve(root);
    // Built on the first computed-shape line only, so a run with none reads no C#.
    let testResolver = resolveTest;
    placementVocabulary();
    const result = { root: repoRoot, files: 0, blocking: [], advisory: 0, folders: [] };

    for (const folder of DEVBOOK_FOLDERS) {
        const directory = join(repoRoot, folder);
        if (!(await isDirectory(directory))) continue;

        // Adopted, so it gets a tally even when it holds nothing. `folders` is
        // what the report and the tests read, and dropping an empty entry here
        // is what would let a renamed or unreadable folder go quietly ungated.
        const files = await markdownUnder(directory);

        const tally = { folder, files: files.length, blocking: 0, advisory: 0 };

        for (const file of files) {
            // `folderKindForPath` normalises separators itself, so this is for
            // the paths that end up in `blocking` and in the report: a finding
            // reads with forward slashes whichever platform produced it.
            const relPath = file.slice(repoRoot.length + 1).split(sep).join('/');

            const markdown = await readFile(file, 'utf8');
            for (const issue of validateDocument(relPath, markdown)) {
                const verdict = classify(issue);
                if (verdict === 'blocking') {
                    result.blocking.push({ folder, path: relPath, message: issue.message });
                }
                tally[verdict]++;
            }

            if (folder !== DOMAIN_FOLDER) continue;
            for (const invariant of invariantChapters(markdown)) {
                if (!testResolver && invariant.structure && ordinaryTestClaim(invariant.structureHolder)?.test) {
                    testResolver = await indexTestSources(repoRoot);
                }
                const issue = enforcementIssue(invariant, testResolver);
                if (!issue) continue;
                result.blocking.push({ folder, path: `${relPath}:${invariant.line}`, message: issue.message });
                tally.blocking++;
            }
        }

        result.files += tally.files;
        result.advisory += tally.advisory;
        result.folders.push(tally);
    }

    return result;
}

/** One line per folder plus a total, followed by every blocking finding. */
export function formatReport(result) {
    const lines = [`Devbook metadata check — ${result.root}`, ''];

    const row = (label, files, blocking, advisory) =>
        `  ${label.padEnd(17)}${String(files).padStart(4)} files  `
        + `${String(blocking).padStart(4)} blocking  `
        + `${String(advisory).padStart(4)} advisory`;

    for (const folder of result.folders) {
        lines.push(row(folder.folder, folder.files, folder.blocking, folder.advisory));
    }
    lines.push(row('total', result.files, result.blocking.length, result.advisory));

    if (result.blocking.length) {
        lines.push('');
        for (const finding of result.blocking) {
            lines.push(`  ${finding.path}: ${finding.message}`);
        }
    }

    return lines.join('\n');
}

function optionValue(name) {
    const index = process.argv.indexOf(name);
    return index !== -1 ? process.argv[index + 1] : null;
}

// Only when run as the command; importing this file from a test must not check
// anything or exit.
const runAsCommand = process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url;

/** The stale-checker refusal as the command's own exit 2 rather than an
 *  unhandled rejection: like an empty root, it is a gate that cannot check. */
function installedCheckerIsCurrent() {
    try {
        placementVocabulary();
        return true;
    } catch (error) {
        console.error(error.message);
        process.exitCode = 2;
        return false;
    }
}

if (runAsCommand && installedCheckerIsCurrent()) {
    const result = await checkRepository(optionValue('--root') ?? DEFAULT_ROOT);
    console.log(formatReport(result));

    // A gate that silently passes because it looked in the wrong place is worse
    // than no gate, and `--root` is the one way to point it at nothing.
    const empty = result.folders.filter((folder) => folder.files === 0);

    if (!result.folders.length) {
        console.error(
            `
No devbook folders found under ${result.root}. `
            + `Expected at least one of: ${DEVBOOK_FOLDERS.join(', ')}.`
        );
        process.exitCode = 2;
    } else if (empty.length) {
        console.error(
            `
${empty.map((folder) => folder.folder).join(', ')} exists but holds no Markdown. `
            + 'The gate scanned nothing there, which is indistinguishable from a pass.'
        );
        process.exitCode = 2;
    } else if (result.blocking.length) {
        console.error(
            `
${result.blocking.length} metadata block(s) do not match the schema. `
            + 'Fix the Markdown above; regenerating the indexes will not clear them.'
        );
        process.exitCode = 1;
    }

    // `process.exitCode` rather than `process.exit`: under GitHub Actions stdout
    // is a pipe, and exiting the moment after writing truncates the report on
    // exactly the run where somebody needs to read it.
}
