#!/usr/bin/env node
// comment-blocks.mjs — where the code's comments run long or narrate history.
//
//   node tools/devbook/comment-blocks.mjs --min-lines <n> [--history] <path>...
//
// Prints `path:line:length` for every run of consecutive `///` lines at least
// `n` long in the `.cs`, `.razor`, `.mjs`, `.js` and `.ts` files under the given
// paths (a file or a folder), and with `--history` also `path:line` for each
// comment line that narrates history (`HISTORY` below), which belongs in git and
// the pull request rather than in the code. It reports and never fails: the
// plan steps that trim comments read it.
//
// `commentLines` is also what `check-metadata.mjs` reads a file's comments with.

import { readdir, readFile, stat } from 'node:fs/promises';
import { extname, join, relative, resolve, sep } from 'node:path';
import { pathToFileURL } from 'node:url';

/** The source files whose comments are read. */
export const COMMENTED_EXTENSIONS = new Set(['.cs', '.razor', '.mjs', '.js', '.ts']);

const SKIPPED_DIRECTORIES = new Set(['bin', 'obj', 'node_modules', '.git']);

/** A comment line that tells how the code used to be. */
export const HISTORY = /used to|was renamed|no longer|back when|previously|formerly|the old /i;

/**
 * The comment lines of one source text, each `{ line, text }` with `line`
 * counted from 1: lines that open with `//` (and so `///`), `/*`, `*` or `@*`,
 * and every line inside a `/* … *\/` or `@* … *@` block until it closes. A `//`
 * comment after code on the same line is one too, its `text` the comment alone
 * (`trailingComment` below); a block comment that opens after code is not read.
 */
export function commentLines(source) {
    const found = [];
    let closer = null;
    let open = null;
    source.split(/\r?\n/).forEach((text, index) => {
        const line = index + 1;
        if (closer) {
            found.push({ line, text });
            if (text.includes(closer)) closer = null;
            return;
        }
        const wasOpen = open;
        const trailing = trailingComment(text, open);
        open = trailing.open;
        const trimmed = text.trimStart();
        if (trimmed.startsWith('//') || trimmed.startsWith('*')) {
            found.push({ line, text });
            return;
        }
        for (const [opener, close] of [['/*', '*/'], ['@*', '*@']]) {
            if (!trimmed.startsWith(opener)) continue;
            found.push({ line, text });
            if (!trimmed.slice(opener.length).includes(close)) closer = close;
            // A block comment's text opens no string; only one already open goes on.
            if (!wasOpen) open = null;
            return;
        }
        if (trailing.at !== -1) found.push({ line, text: text.slice(trailing.at) });
    });
    return found;
}

/** A `/…/` regex literal, recognised only where a value can start. */
const REGEX_LITERAL = /\/(?![/*])(?:\\.|\[(?:\\.|[^\]\\])*\]|[^/\\[])+\//y;
const BEFORE_A_VALUE = /(?:^|[=(,:;!&|?{}[]|=>|\breturn)\s*$/;

/** A `'…'` closed on its line: a C# character or a JavaScript string. An
 *  apostrophe in Razor text closes nothing and is passed over. */
const SINGLE_QUOTED = /'(?:\\.|[^'\\])*'/y;

/**
 * Where a `//` comment opens on one line of C#, Razor or JavaScript, outside
 * every string literal: `{ at, open }`, `at` being -1 without one. `open` is the
 * string a line leaves open — a C# raw `"""` or verbatim `@"`, a JavaScript
 * template — and is handed back in for the next line; any other string ends with
 * its line. One reading serves the three languages: an interpolation's code is
 * read as part of its string, and a `//` right after `word:` is a URL's.
 */
export function trailingComment(text, open = null) {
    let i = 0;
    while (i < text.length) {
        if (open) {
            const end = closingQuote(text, i, open);
            if (end === -1) return { at: -1, open: open.multiline ? open : null };
            i = end;
            open = null;
            continue;
        }
        const char = text[i];
        if (char === '"') {
            const verbatim = /(?:@\$?|\$@)$/.test(text.slice(0, i));
            const run = /^"+/.exec(text.slice(i))[0].length;
            if (verbatim) open = { quote: '"', doubled: true, multiline: true };
            else if (run >= 3) open = { quote: '"'.repeat(run), raw: true, multiline: true };
            else open = { quote: '"' };
            i += open.quote.length;
        } else if (char === '`') {
            open = { quote: '`', multiline: true };
            i++;
        } else if (char === "'") {
            SINGLE_QUOTED.lastIndex = i;
            i += SINGLE_QUOTED.exec(text)?.[0].length ?? 1;
        } else if (text.startsWith('//', i)) {
            if (!/\w:$/.test(text.slice(0, i))) return { at: i, open: null };
            i += 2;
        } else if (text.startsWith('/*', i) || text.startsWith('@*', i)) {
            const end = text.indexOf(char === '/' ? '*/' : '*@', i + 2);
            if (end === -1) return { at: -1, open: null };
            i = end + 2;
        } else if (char === '/' && BEFORE_A_VALUE.test(text.slice(0, i))) {
            REGEX_LITERAL.lastIndex = i;
            i += REGEX_LITERAL.exec(text)?.[0].length ?? 1;
        } else {
            i++;
        }
    }
    return { at: -1, open: open?.multiline ? open : null };
}

/** The index after the quote that closes `open`, read from `from`, or -1. */
function closingQuote(text, from, open) {
    for (let i = from; i < text.length; i++) {
        if (text[i] === '\\' && !open.raw && !open.doubled) i++;
        else if (open.doubled && text.startsWith('""', i)) i++;
        else if (text.startsWith(open.quote, i)) return i + open.quote.length;
    }
    return -1;
}

/** Every run of consecutive `///` lines, as `{ line, length }` with `line` its first. */
export function xmlDocRuns(source) {
    const runs = [];
    let current = null;
    source.split(/\r?\n/).forEach((text, index) => {
        if (text.trimStart().startsWith('///')) {
            if (current) current.length++;
            else runs.push((current = { line: index + 1, length: 1 }));
        } else {
            current = null;
        }
    });
    return runs;
}

/** Every commented source file at or under `target`, sorted. */
export async function sourceFiles(target, found = []) {
    let info;
    try {
        info = await stat(target);
    } catch {
        return found;
    }
    if (info.isFile()) {
        if (COMMENTED_EXTENSIONS.has(extname(target))) found.push(target);
        return found;
    }
    const entries = await readdir(target, { withFileTypes: true });
    for (const entry of entries.sort((a, b) => a.name.localeCompare(b.name))) {
        if (entry.isDirectory() && SKIPPED_DIRECTORIES.has(entry.name)) continue;
        await sourceFiles(join(target, entry.name), found);
    }
    return found;
}

/** The report's lines for the given paths, relative to `cwd` with forward slashes. */
export async function report(paths, { minLines, history = false, cwd = process.cwd() }) {
    const lines = [];
    for (const target of paths) {
        for (const file of await sourceFiles(resolve(cwd, target))) {
            const shown = relative(cwd, file).split(sep).join('/');
            const source = await readFile(file, 'utf8');
            for (const run of xmlDocRuns(source)) {
                if (run.length >= minLines) lines.push(`${shown}:${run.line}:${run.length}`);
            }
            if (!history) continue;
            for (const comment of commentLines(source)) {
                if (HISTORY.test(comment.text)) lines.push(`${shown}:${comment.line}`);
            }
        }
    }
    return lines;
}

/** The command's arguments, or an error message. */
export function parseArguments(argv) {
    const paths = [];
    let minLines = null;
    let history = false;
    for (let i = 0; i < argv.length; i++) {
        if (argv[i] === '--min-lines') minLines = Number(argv[++i]);
        else if (argv[i] === '--history') history = true;
        else paths.push(argv[i]);
    }
    if (!Number.isInteger(minLines) || minLines < 1) return { error: '--min-lines <n> takes a whole number of at least 1.' };
    if (!paths.length) return { error: 'Name at least one path.' };
    return { paths, minLines, history };
}

const runAsCommand = process.argv[1] && pathToFileURL(resolve(process.argv[1])).href === import.meta.url;

if (runAsCommand) {
    const parsed = parseArguments(process.argv.slice(2));
    if (parsed.error) {
        console.error(`${parsed.error}\nUsage: node tools/devbook/comment-blocks.mjs --min-lines <n> [--history] <path>...`);
        process.exitCode = 2;
    } else {
        const lines = await report(parsed.paths, parsed);
        if (lines.length) console.log(lines.join('\n'));
    }
}
