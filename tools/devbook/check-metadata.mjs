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
// Every `dotnet` entry of a chapter's `tests` field must name a real test too:
// a test class under `tests/` that declares a `[Fact]` or `[Theory]` method, or
// `Class.Method` where that method carries one, by namespace, class and method
// as the source reads now. The installed checker reads the entry's form only,
// so renaming a test namespace would leave its chapters naming tests that no
// longer existed.
//
// And it checks the links that point the other way, code → devbook, which no
// installed checker reads: every `.devbook/<path>[#anchor]` and every `local ADR
// nnnn`, with the `§n` after it, in a comment of a tracked `.cs`, `.razor`, `.mjs`,
// `.js` or `.ts` file under `src/` and `tests/` must resolve. A test's deliberately fake path is
// listed, exactly, in `comment-link-fixtures.json` beside this file.
//
// The root-level layout (`.domain/`, `.arc42/`, ...) and the predecessor
// generator that validated it are retired (local ADR 0089 §2); only the folders
// under `.devbook/` are gated.

import { execFileSync } from 'node:child_process';
import { realpathSync } from 'node:fs';
import { readdir, readFile, stat } from 'node:fs/promises';
import { dirname, join, resolve, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

import * as installedChecker from '../../.devbook/_tools/devbook-meta/metadata.mjs';
import { parseDocument } from '../../.devbook/_tools/devbook-meta/metadata.mjs';
import { COMMENTED_EXTENSIONS, commentLines, sourceFiles } from './comment-blocks.mjs';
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
 *  Archify renders (local ADR 0091 §3), but both are skipped by name so a future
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
 *  under `tests/`. */
const TEST_SOURCE_ROOTS = ['tests'];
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
 * class's files), else `no-class` or `no-method`. Read from `tests/`.
 */
export async function indexTestSources(root = DEFAULT_ROOT) {
    const repoRoot = resolve(root);
    const directories = TEST_SOURCE_ROOTS.map((folder) => join(repoRoot, folder));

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

/** The `tests` runner whose selectors this gate resolves: `dotnet`, whose
 *  selector is a fully qualified test class or `Class.Method` (the installed
 *  checker's `TEST_RUNNERS`). Other runners name files this gate does not read. */
const RESOLVED_TEST_RUNNER = 'dotnet';

const NAMESPACE_DECLARATION = /^[ \t]*namespace\s+([A-Za-z_][\w.]*)/gm;
/** A method declaration on one line: a return type (`void`, `Task`, `ValueTask`
 *  or a generic's `>`, never the `=>` of an expression body) before the name. */
const METHOD_DECLARATION = /(?:\b(?:void|Task|ValueTask)|[^=]>)[ \t]+([A-Za-z_]\w*)\s*\(/g;

/** An xUnit test attribute: `[Fact]`, `[Theory]`, and any attribute named for
 *  one, such as JSdotNet.Domain.Testing's `[ProofFact("…")]`. */
const TEST_ATTRIBUTE = /\[\s*(?:[\w.]+\.)?\w*(?:Fact|Theory)\s*[\](,]/;

/** A line that ends the member before a declaration: a closing brace, a
 *  statement, or the class's opening brace. An attribute line and a comment
 *  line never do. */
const ENDS_MEMBER = /[;{}]$/;

/** Whether the method declared on line `at` of `lines` carries a test
 *  attribute: one before it on its own line (`before`), or in the lines between
 *  the member before it and its declaration. */
function isTestMethod(lines, at, before) {
    if (TEST_ATTRIBUTE.test(before)) return true;
    for (let line = at - 1; line >= 0; line--) {
        const trimmed = lines[line].trim();
        if (trimmed.startsWith('[')) {
            if (TEST_ATTRIBUTE.test(trimmed)) return true;
            continue;
        }
        if (trimmed.startsWith('//')) continue;
        // A member ending above it, even one that carries a test attribute itself.
        if (ENDS_MEMBER.test(trimmed)) return false;
    }
    return false;
}

/**
 * Index this repository's test sources by fully qualified class name and answer
 * whether a `dotnet` `tests` selector names a real test: `resolved` when it
 * names a test class that declares a test method, or `Class.Method` where the
 * class declares that method with a test attribute; else `no-class`, `no-test`
 * (a class with no test method in it) or `no-method`. A class's namespace is the
 * last `namespace` declared above it in its file; partial classes span files,
 * and a file's test methods count for every class it declares, as
 * `indexTestSources` reads them. So the index is lenient where a file holds
 * more than its test class: a double or nested class beside the tests resolves
 * as a class with tests, registered under its namespace rather than its outer
 * class, and a raw-string C# fixture adds the classes it spells out. It is
 * strict where it matters for a rename: the namespace and class must be
 * declared, and a method must be one carrying a test attribute. Read from
 * `tests/`.
 */
export async function indexTestIds(root = DEFAULT_ROOT) {
    const repoRoot = resolve(root);

    /** fully qualified class name -> the names of the test methods its files declare. */
    const classes = new Map();
    for (const folder of TEST_SOURCE_ROOTS) {
        for (const file of await csharpUnder(join(repoRoot, folder))) {
            const text = await readFile(file, 'utf8');
            const namespaces = [...text.matchAll(NAMESPACE_DECLARATION)].map((found) => [found.index, found[1]]);
            const lines = text.split('\n');
            const lineStarts = [];
            for (let at = 0, start = 0; at < lines.length; start += lines[at].length + 1, at++) lineStarts.push(start);
            const lineOf = (index) => {
                let low = 0;
                let high = lineStarts.length - 1;
                while (low < high) {
                    const middle = (low + high + 1) >> 1;
                    if (lineStarts[middle] <= index) low = middle;
                    else high = middle - 1;
                }
                return low;
            };
            const tests = [...text.matchAll(METHOD_DECLARATION)]
                .filter((found) => {
                    const line = lineOf(found.index);
                    return isTestMethod(lines, line, text.slice(lineStarts[line], found.index));
                })
                .map((found) => found[1]);
            for (const found of text.matchAll(TYPE_DECLARATION)) {
                const namespace = namespaces.filter(([at]) => at < found.index).at(-1)?.[1];
                const name = namespace ? `${namespace}.${found[1]}` : found[1];
                if (!classes.has(name)) classes.set(name, new Set());
                for (const test of tests) classes.get(name).add(test);
            }
        }
    }

    return (selector) => {
        const asClass = classes.get(selector);
        if (asClass) return asClass.size > 0 ? 'resolved' : 'no-test';
        const dot = selector.lastIndexOf('.');
        const owner = dot === -1 ? undefined : classes.get(selector.slice(0, dot));
        if (!owner) return 'no-class';
        return owner.has(selector.slice(dot + 1)) ? 'resolved' : 'no-method';
    };
}

/** What is wrong with one `tests` entry, or `null`: an entry of the resolved
 *  runner whose selector `resolveTestId` cannot place. An entry of another
 *  runner, or one the installed checker already rejects as malformed, is left
 *  to the installed checker. */
export function testIdIssue(entry, resolveTestId) {
    const parsed = installedChecker.parseTestReference(entry);
    if (!parsed || parsed.runner !== RESOLVED_TEST_RUNNER) return null;
    const found = resolveTestId(parsed.selector);
    if (found === 'resolved') return null;
    const why = {
        'no-class': 'no test source under tests/ declares that class',
        'no-test': 'that class declares no [Fact] or [Theory] method',
        'no-method': `that class declares no test method \`${parsed.selector.slice(parsed.selector.lastIndexOf('.') + 1)}\``
    }[found];
    return `has \`tests\` entry "${entry}", which names no real test: ${why}. `
        + 'Point it at the test as its namespace, class and method read now, or drop it.';
}

/** The trees whose comments are checked for devbook links. */
const COMMENTED_ROOTS = ['src', 'tests'];

/** The deliberately fake `.devbook/` paths tests cite, an array of exact paths. */
export const COMMENT_LINK_FIXTURES = 'tools/devbook/comment-link-fixtures.json';

/** A `.devbook/` path in a comment, with its optional `#anchor`. Ends before a
 *  character no path here uses: whitespace, a backtick, a quote, `<`, `)`. */
const DEVBOOK_LINK = /\.devbook\/[\p{L}\p{N}_.\/-]*(?:#[\p{L}\p{N}_-]+)?/gu;

/** `local ADR 0038`, `local ADR 0038 §6`, and each number of `local ADRs 0004 and 0015`. */
const LOCAL_ADR = /\blocal ADRs?\s+(\d{4}(?![\d-])(?:(?:\s*,\s*|,?\s+and\s+|\s+or\s+)\d{4}(?![\d-]))*)/gi;

/** A decision record cited by its number as a path — `.devbook/architecture/adr/0005`,
 *  or a slug cut short as `.devbook/architecture/adr/0012-….md`: resolved as a `local
 *  ADR` citation rather than as a file name. */
const ADR_BY_NUMBER = /^\.devbook\/architecture\/adr\/(\d{4})-?$/;

/** The same citation by its record's whole file name. */
const ADR_FILE = /^\.devbook\/architecture\/adr\/(\d{4})-.+\.md$/;

/** The first `§n` right after a decision record is named, over a shortened
 *  slug's `….md`, a closing `</c>` or backtick, and a comma. */
const FIRST_SECTION = /(?:…(?:\.md)?)?(?:<\/c>|`)?,?\s*(§{1,2})(\d{1,2}(?:\.\d+)*)(?!\d)/y;

/** Each further section: `, §5`, `and §5`, `to §7`, `–6`. */
const NEXT_SECTION = /(\s*,\s*(?:(?:and|or)\s+)?|\s+(?:and|or|to)\s+|[–-])(§{0,2})(\d{1,2}(?:\.\d+)*)(?!\d)/y;

/** An ADR heading that carries a section number: `### 5. What is sent`. */
const NUMBERED_HEADING = /^(\d+(?:\.\d+)*)\.\s/;

/** The folders a comment's `.devbook/` path is resolved in: the chapter folders.
 *  A path elsewhere under `.devbook/` — `config.json`, `factory.json`, `_meta/`,
 *  `_tools/` — names the layout a devbook repository has, which this one need
 *  not, rather than a chapter. */
const CHAPTER_FOLDERS = DEVBOOK_FOLDERS.map((folder) => `${folder}/`);

/**
 * The section numbers cited at `from`, right after a decision record is named:
 * `§5`, `, §5 and §6`, `§§4 and 5`, and each number of a range such as `§4 to §7`.
 * A bare number counts only after `§§` or a dash. A section cited by its name,
 * `§Identity`, carries no number and answers none, and neither does one the line
 * wraps before.
 */
function citedSections(text, from) {
    FIRST_SECTION.lastIndex = from;
    const first = FIRST_SECTION.exec(text);
    if (!first) return [];
    const plural = first[1] === '§§';
    const sections = [first[2]];
    NEXT_SECTION.lastIndex = FIRST_SECTION.lastIndex;
    for (let next; (next = NEXT_SECTION.exec(text));) {
        const [, separator, sign, number] = next;
        const dash = /[–-]/.test(separator);
        if (!sign && !plural && !dash) break;
        if (dash || separator.trim() === 'to') {
            for (let between = Number(sections.at(-1)) + 1; between < Number(number); between++) sections.push(String(between));
        }
        sections.push(number);
    }
    return sections;
}

/**
 * The devbook links one comment line carries: `{ kind: 'path', target, path,
 * anchor }` for each `.devbook/…` path and `{ kind: 'adr', target, number,
 * sections }` for each number a `local ADR` names, the `§n` after a list of them
 * belonging to the last. A path's trailing `.` or `/`-less punctuation
 * is a sentence's, not the path's.
 */
export function commentLinks(text) {
    const links = [];
    for (const found of text.matchAll(DEVBOOK_LINK)) {
        const [match] = found;
        const sections = citedSections(text, found.index + match.length);
        const target = match.replace(/[.]+$/, '');
        if (!CHAPTER_FOLDERS.some((folder) => target.startsWith(folder))) continue;
        const byNumber = ADR_BY_NUMBER.exec(target);
        if (byNumber) {
            links.push({ kind: 'adr', target, number: byNumber[1], sections });
            continue;
        }
        const adrFile = ADR_FILE.exec(target);
        if (adrFile && sections.length) links.push({ kind: 'adr', target, number: adrFile[1], sections });
        const hash = target.indexOf('#');
        links.push({
            kind: 'path',
            target,
            path: hash === -1 ? target : target.slice(0, hash),
            anchor: hash === -1 ? null : target.slice(hash + 1)
        });
    }
    for (const found of text.matchAll(LOCAL_ADR)) {
        const [match, list] = found;
        const numbers = list.match(/\d{4}/g);
        const sections = citedSections(text, found.index + match.length);
        numbers.forEach((number, index) => links.push({
            kind: 'adr', target: match.trim(), number, sections: index === numbers.length - 1 ? sections : []
        }));
    }
    return links;
}

/** The anchors a chapter file addresses: each heading's slug, as the installed
 *  graph resolves a `related` anchor — a second heading with the same slug adds
 *  nothing, since the graph drops it. */
export function headingAnchors(markdown) {
    return new Set(parseDocument(markdown).chapters.map(({ slug }) => slug));
}

/** The section numbers a decision record's headings carry. */
export function headingSections(markdown) {
    return new Set(parseDocument(markdown).chapters.map(({ text }) => NUMBERED_HEADING.exec(text)?.[1]).filter(Boolean));
}

/** The tracked commented files under `src/` and `tests/`, repository-relative
 *  with forward slashes; outside a git work tree, every one on disk. */
async function commentedFiles(repoRoot) {
    try {
        const tracked = execFileSync('git', ['ls-files', '-z', '--', ...COMMENTED_ROOTS], {
            cwd: repoRoot, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, stdio: ['ignore', 'pipe', 'ignore']
        });
        const inThisRepository = execFileSync('git', ['rev-parse', '--show-toplevel'], {
            cwd: repoRoot, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore']
        }).trim();
        const same = process.platform === 'win32'
            ? (a, b) => a.toLowerCase() === b.toLowerCase()
            : (a, b) => a === b;
        if (same(realpathSync(resolve(inThisRepository)), realpathSync(repoRoot))) {
            return tracked.split('\0').filter((file) => {
                const dot = file.lastIndexOf('.');
                return dot !== -1 && COMMENTED_EXTENSIONS.has(file.slice(dot));
            });
        }
    } catch {
        // Not a git work tree: a test's temp root. Walk the disk instead.
    }
    const files = [];
    for (const folder of COMMENTED_ROOTS) {
        for (const file of await sourceFiles(join(repoRoot, folder))) {
            files.push(file.slice(repoRoot.length + 1).split(sep).join('/'));
        }
    }
    return files;
}

/** The repository's comment-link fixtures, or a finding when the file is not an array of strings. */
async function readFixtures(repoRoot) {
    let text;
    try {
        text = await readFile(join(repoRoot, COMMENT_LINK_FIXTURES), 'utf8');
    } catch {
        return { paths: [] };
    }
    try {
        const paths = JSON.parse(text);
        if (Array.isArray(paths) && paths.every((path) => typeof path === 'string')) return { paths };
    } catch {
        // Reported below.
    }
    return { paths: [], problem: `${COMMENT_LINK_FIXTURES} is not a JSON array of exact paths` };
}

/**
 * Check every devbook link in a comment under `src/` and `tests/`: each
 * `.devbook/<path>` exists, its `#anchor` is a heading the file renders, and
 * each `local ADR nnnn` has its `.devbook/architecture/adr/nnnn-*.md`, with a numbered
 * heading for each `§n` cited after it on the same line. A path listed in
 * `comment-link-fixtures.json` is a test's deliberate fake and is skipped; a
 * listed path that exists, or that no comment cites, is itself a finding, so
 * the list holds real fixtures and nothing else.
 *
 * Answers `{ files, links, blocking }`, `blocking` as `{ path, message }` with
 * `path` the citing `file:line`.
 */
export async function checkCommentLinks(root = DEFAULT_ROOT) {
    const repoRoot = resolve(root);
    const result = { files: 0, links: 0, blocking: [] };

    const fixtures = await readFixtures(repoRoot);
    if (fixtures.problem) result.blocking.push({ path: COMMENT_LINK_FIXTURES, message: fixtures.problem });
    const fixtureSet = new Set(fixtures.paths);
    const citedFixtures = new Set();

    /** decision record number -> its path. */
    const adrFiles = new Map();
    try {
        for (const name of await readdir(join(repoRoot, '.devbook', 'architecture', 'adr'))) {
            const number = /^(\d{4})-.+\.md$/.exec(name)?.[1];
            if (number) adrFiles.set(number, `.devbook/architecture/adr/${name}`);
        }
    } catch {
        // No decision records: every `local ADR` citation is a finding.
    }

    const existence = new Map();
    const exists = async (relPath) => {
        if (!existence.has(relPath)) {
            existence.set(relPath, stat(join(repoRoot, relPath)).then((info) => info, () => null));
        }
        return existence.get(relPath);
    };
    const anchorsOf = new Map();
    const anchors = async (relPath) => {
        if (!anchorsOf.has(relPath)) {
            anchorsOf.set(relPath, readFile(join(repoRoot, relPath), 'utf8').then(headingAnchors));
        }
        return anchorsOf.get(relPath);
    };
    const sectionsOf = new Map();
    const numberedSections = async (relPath) => {
        if (!sectionsOf.has(relPath)) {
            sectionsOf.set(relPath, readFile(join(repoRoot, relPath), 'utf8').then(headingSections));
        }
        return sectionsOf.get(relPath);
    };

    for (const file of await commentedFiles(repoRoot)) {
        result.files++;
        let source;
        try {
            source = await readFile(join(repoRoot, file), 'utf8');
        } catch {
            continue;
        }
        if (!source.includes('.devbook/') && !/local ADR/i.test(source)) continue;
        for (const comment of commentLines(source)) {
            for (const link of commentLinks(comment.text)) {
                result.links++;
                const at = `${file}:${comment.line}`;
                if (link.kind === 'adr') {
                    const adrFile = adrFiles.get(link.number);
                    if (!adrFile) {
                        result.blocking.push({ path: at, message: `"${link.target}" cites local ADR ${link.number}, and no .devbook/architecture/adr/${link.number}-*.md exists` });
                        continue;
                    }
                    if (!link.sections.length) continue;
                    const numbered = await numberedSections(adrFile);
                    for (const section of link.sections.filter((cited) => !numbered.has(cited))) {
                        result.blocking.push({
                            path: at,
                            message: `"${link.target}" cites §${section}, and ${adrFile} has `
                                + (numbered.size ? `no section ${section}` : 'no numbered sections')
                        });
                    }
                    continue;
                }
                if (fixtureSet.has(link.target)) {
                    citedFixtures.add(link.target);
                    continue;
                }
                const info = await exists(link.path);
                if (!info) {
                    result.blocking.push({ path: at, message: `"${link.target}" does not exist` });
                    continue;
                }
                if (!link.anchor) continue;
                if (!info.isFile()) {
                    result.blocking.push({ path: at, message: `"${link.target}" carries an anchor, and ${link.path} is a folder` });
                    continue;
                }
                // Outside Markdown an anchor is the file's own business — a
                // `workspace.dsl` view key — and, as the installed graph does
                // for a prose link, the file is checked for existence alone.
                if (!link.path.endsWith('.md')) continue;
                const rendered = await anchors(link.path);
                if (!rendered.has(link.anchor)) {
                    result.blocking.push({ path: at, message: `"${link.target}": no heading in ${link.path} renders the anchor "#${link.anchor}"` });
                }
            }
        }
    }

    for (const path of fixtures.paths) {
        if (await exists(path.split('#')[0])) {
            result.blocking.push({ path: COMMENT_LINK_FIXTURES, message: `"${path}" exists, so it is no fixture; drop it from the list` });
        } else if (!citedFixtures.has(path)) {
            result.blocking.push({ path: COMMENT_LINK_FIXTURES, message: `"${path}" is cited by no comment; drop it from the list` });
        }
    }

    return result;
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
export async function checkRepository(root = DEFAULT_ROOT, { resolveTest, resolveTestId } = {}) {
    const repoRoot = resolve(root);
    // Built on the first computed-shape line only, so a run with none reads no C#.
    let testResolver = resolveTest;
    // Built on the first `dotnet` `tests` entry only, likewise.
    let testIdResolver = resolveTestId;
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

            for (const { line, meta } of parseDocument(markdown).chapters) {
                for (const entry of [].concat(meta?.tests ?? [])) {
                    if (installedChecker.parseTestReference(entry)?.runner !== RESOLVED_TEST_RUNNER) continue;
                    testIdResolver ??= await indexTestIds(repoRoot);
                    const message = testIdIssue(entry, testIdResolver);
                    if (!message) continue;
                    result.blocking.push({ folder, path: `${relPath}:${line}`, message });
                    tally.blocking++;
                }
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

    result.commentLinks = await checkCommentLinks(repoRoot);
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

    const comments = result.commentLinks;
    if (comments) {
        lines.push('', `  comment links    ${String(comments.files).padStart(4)} files  `
            + `${String(comments.links).padStart(4)} links  ${String(comments.blocking.length).padStart(4)} blocking`);
        if (comments.blocking.length) {
            lines.push('');
            for (const finding of comments.blocking) lines.push(`  ${finding.path}: ${finding.message}`);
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
    } else {
        if (result.blocking.length) {
            console.error(
                `
${result.blocking.length} metadata block(s) do not match the schema. `
                + 'Fix the Markdown above; regenerating the indexes will not clear them.'
            );
            process.exitCode = 1;
        }
        if (result.commentLinks.blocking.length) {
            console.error(
                `
${result.commentLinks.blocking.length} devbook link(s) in code comments do not resolve. `
                + `Point each at the chapter that holds the content now, drop it, or — a test's deliberate fake only — list it in ${COMMENT_LINK_FIXTURES}.`
            );
            process.exitCode = 1;
        }
    }

    // `process.exitCode` rather than `process.exit`: under GitHub Actions stdout
    // is a pipe, and exiting the moment after writing truncates the report on
    // exactly the run where somebody needs to read it.
}
