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

/** An invariant's `rule` (devbook contract 41): the id of the code rule that
 *  enforces it, `<context>.<aggregate>.<rule>`, each segment kebab-case, which
 *  the chapter, the rule in code and its `[ProofFact]` test share (local ADR 0079
 *  §6). Ported here while the installed checker predates the release that defines
 *  it — devbook 1.40.0 — and mirrored from that release's `metadata.mjs`: the
 *  field is a `domain/` `type: invariant` chapter's alone, never a file-level
 *  block's, and holds one id. Once `devbook:update` installs a checker that
 *  exports `RULE_FIELD`, that checker is the judge and this port stands down. */
export const RULE_FIELD = 'rule';
export const RULE_ID = /^[a-z0-9]+(-[a-z0-9]+)*(\.[a-z0-9]+(-[a-z0-9]+)*){2}$/;

/** Whether the installed checker knows `rule` itself. */
export function checkerKnowsRule(checker = installedChecker) {
    return typeof checker.RULE_FIELD === 'string';
}

/** The `rule` findings the installed checker cannot make yet, as blocking
 *  errors in its own message shape: the field outside a `domain/` invariant
 *  chapter, and a value that is not one rule id. */
export function ruleFieldIssues(relPath, markdown, checker = installedChecker) {
    if (checkerKnowsRule(checker)) return [];

    const issues = [];
    const inDomain = checker.folderKindForPath(relPath) === 'domain';
    for (const chapter of checker.parseDocument(markdown).chapters) {
        if (chapter.meta?.[RULE_FIELD] == null) continue;

        const label = `${relPath} ${'#'.repeat(chapter.level)} ${chapter.text} (line ${chapter.line})`;
        const rule = chapter.meta[RULE_FIELD];
        if (!inDomain || chapter.level === 1 || chapter.meta.type !== 'invariant') {
            issues.push({
                severity: 'error',
                message: `${label} has \`rule\`, which only a \`domain/\` \`type: invariant\` chapter carries.`,
            });
        } else if (Array.isArray(rule) || !RULE_ID.test(String(rule))) {
            issues.push({
                severity: 'error',
                message: `${label} has \`rule\` ${JSON.stringify(rule)}, which is not one rule id — write \`<context>.<aggregate>.<rule>\`, each segment kebab-case, e.g. \`work.task.status-lifecycle\`.`,
            });
        }
    }
    return issues;
}

/** Whether the installed checker's finding is the `rule` field it does not know
 *  yet, which `ruleFieldIssues` judges in its place. */
function isPortedRuleWarning(issue, checker = installedChecker) {
    return !checkerKnowsRule(checker) && UNRECOGNIZED_FIELD.exec(issue.message)?.[1] === RULE_FIELD;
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
export async function checkRepository(root = DEFAULT_ROOT) {
    const repoRoot = resolve(root);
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
            const issues = [
                ...validateDocument(relPath, markdown).filter((issue) => !isPortedRuleWarning(issue)),
                ...ruleFieldIssues(relPath, markdown),
            ];
            for (const issue of issues) {
                const verdict = classify(issue);
                if (verdict === 'blocking') {
                    result.blocking.push({ folder, path: relPath, message: issue.message });
                }
                tally[verdict]++;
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
