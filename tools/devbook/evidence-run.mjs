#!/usr/bin/env node
// evidence-run.mjs — Backlog's recipe for devbook's `test-evidence` map step and
// `publish-evidence` assemble step (.agents/skills/test-evidence.md,
// .agents/skills/publish-evidence.md).
//
//   node tools/devbook/evidence-run.mjs --out <run folder> [--trx <folder>]
//        [--capture <folder>] [--branch <name>] [--depth <depth>] [--ran-at <iso>]
//
// Copies every TRX file under --trx into <out>/tests/ and every picture under
// --capture into <out>/capture/, then writes <out>/manifest.json in the version 1
// shape `.devbook/_tools/devbook-meta/evidence-manifest.schema.json` fixes: one
// `test` item per TRX result a chapter's `dotnet` link names, claiming that
// chapter, and one `screenshot` item per picture. The links are read from the
// graph `build.mjs --print` writes; no runner format reaches devbook, which reads
// the manifest alone. It prints the links no result answered, one per line, and
// never drops a failed result.
//
// Everything under `.devbook/_tools/` is the devbook plugin's and refreshed by
// `devbook:update`, so this recipe lives here, as check-metadata.mjs does.

import { execFileSync, spawnSync } from 'node:child_process';
import { copyFile, mkdir, readdir, readFile, writeFile } from 'node:fs/promises';
import { basename, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const PICTURES = new Set(['.png', '.jpg', '.jpeg', '.webp']);

/** Whether a file is one project's TRX: `dotnet test --solution` also writes a
 * `merged-*.trx` repeating every project's results, which would count each twice. */
export function isResultFile(name) {
  return extname(name).toLowerCase() === '.trx' && !/^merged-/i.test(name);
}

/** TRX `outcome` as the manifest spells it. */
export function outcomeOf(trxOutcome) {
  switch (String(trxOutcome ?? '').toLowerCase()) {
    case 'passed':
      return 'passed';
    case 'notexecuted':
    case 'inconclusive':
    case 'skipped':
      return 'skipped';
    default:
      return 'failed';
  }
}

const decode = (text) =>
  text.replaceAll('&quot;', '"').replaceAll('&apos;', "'").replaceAll('&lt;', '<').replaceAll('&gt;', '>').replaceAll('&amp;', '&');

const attributes = (tag) => {
  const found = {};
  for (const match of tag.matchAll(/([\w:]+)="([^"]*)"/g)) found[match[1]] = decode(match[2]);
  return found;
};

/** A test's name without the argument list a theory case carries. */
const bare = (name) => name.replace(/\s*\(.*$/s, '').trim();

/**
 * Every result in one TRX document: `{ names, outcome }`, `names` the fully
 * qualified spellings the result answers to — its `testName` and the
 * `className.name` of the test definition it points at.
 */
export function parseTrx(xml) {
  const methods = new Map();
  for (const match of xml.matchAll(/<UnitTest\s[^>]*?id="([^"]+)"[^>]*>[\s\S]*?<TestMethod\s([^>]*)\/?>/g)) {
    const method = attributes(match[2]);
    if (method.className && method.name) {
      const name = bare(method.name);
      methods.set(match[1], name.startsWith(`${method.className}.`) ? name : `${method.className}.${name}`);
    }
  }
  const results = [];
  for (const match of xml.matchAll(/<UnitTestResult\s([^>]*?)\/?>/g)) {
    const result = attributes(match[1]);
    const names = new Set();
    if (result.testName) names.add(bare(result.testName));
    if (result.testId && methods.has(result.testId)) names.add(methods.get(result.testId));
    if (names.size) results.push({ names: [...names], outcome: outcomeOf(result.outcome) });
  }
  return results;
}

/** Whether a `dotnet` selector names a test: the name itself, or a namespace or class prefix of it. */
export function selects(selector, name) {
  return name === selector || name.startsWith(`${selector}.`);
}

/** Each chapter's `dotnet` selectors: `[{ claim, selector }]`. */
export function dotnetLinks(graph) {
  // A chapter appears in every scope that holds it; its links count once.
  const links = [];
  const seen = new Set();
  for (const scope of Object.values(graph.scopes ?? {})) {
    for (const element of scope.graph?.elements?.nodes ?? []) {
      const node = element.data ?? element;
      if (node.type !== 'chapter') continue;
      for (const entry of Array.isArray(node.tests) ? node.tests : node.tests ? [node.tests] : []) {
        const match = /^[^:]+:dotnet:(.+)$/.exec(String(entry).trim());
        const key = match && `${node.id}\u0000${match[1].trim()}`;
        if (match && !seen.has(key)) {
          seen.add(key);
          links.push({ claim: node.id, selector: match[1].trim() });
        }
      }
    }
  }
  return links;
}

/**
 * The manifest items the results answer: one per (claim, TRX file, outcome), so
 * a chapter whose tests sit in one project reads as one passed item, and a failed
 * result is never folded into a passed one. `unanswered` lists each link no
 * result answered.
 */
export function mapResults(links, files) {
  const items = new Map();
  const unanswered = [];
  for (const { claim, selector } of links) {
    let answered = false;
    for (const { path, results } of files) {
      for (const result of results) {
        if (!result.names.some((name) => selects(selector, name))) continue;
        answered = true;
        const key = `${claim}\u0000${path}\u0000${result.outcome}`;
        if (!items.has(key)) items.set(key, { claim, kind: 'test', path, outcome: result.outcome });
      }
    }
    if (!answered) unanswered.push(`${claim} ${selector}`);
  }
  return { items: [...items.values()], unanswered };
}

async function filesUnder(folder, keep) {
  const found = [];
  let entries;
  try {
    entries = await readdir(folder, { withFileTypes: true, recursive: true });
  } catch {
    return found;
  }
  for (const entry of entries) {
    if (entry.isFile() && keep(entry.name)) found.push(join(entry.parentPath ?? entry.path, entry.name));
  }
  return found.sort();
}

/**
 * The graph `build.mjs --print` writes. It exits non-zero when the devbook has an
 * error, yet still prints the whole graph: a broken reference on the default
 * branch must not stop the evidence from landing, so its output is read anyway
 * and its problems are passed through.
 */
function printGraph(root) {
  const run = spawnSync(process.execPath, ['.devbook/_tools/devbook-meta/build.mjs', '--print'], { cwd: root, maxBuffer: 1 << 30, encoding: 'utf8' });
  if (run.status !== 0) process.stderr.write(run.stderr ?? '');
  try {
    return JSON.parse(run.stdout);
  } catch {
    throw new Error(`build.mjs --print wrote no graph (exit ${run.status}): ${(run.stderr ?? '').trim().split('\n').slice(-3).join(' ')}`);
  }
}

function option(args, name) {
  const at = args.indexOf(name);
  return at >= 0 ? args[at + 1] : undefined;
}

async function main(args) {
  const root = process.cwd();
  const out = option(args, '--out');
  if (!out) throw new Error('--out <run folder> is required');
  const runFolder = resolve(root, out);
  if (!runFolder.startsWith(root + sep)) throw new Error(`--out ${out} is outside the worktree`);
  await mkdir(runFolder, { recursive: true });

  const trxFolder = option(args, '--trx');
  const files = [];
  if (trxFolder) {
    await mkdir(join(runFolder, 'tests'), { recursive: true });
    const seen = new Set();
    for (const source of await filesUnder(resolve(root, trxFolder), isResultFile)) {
      let name = basename(source);
      for (let n = 2; seen.has(name.toLowerCase()); n++) name = `${basename(source, '.trx')}-${n}.trx`;
      seen.add(name.toLowerCase());
      await copyFile(source, join(runFolder, 'tests', name));
      files.push({ path: `tests/${name}`, results: parseTrx(await readFile(source, 'utf8')) });
    }
  }

  // Without --trx no test ran, so no link went unanswered: only the pictures are indexed.
  const { items, unanswered } = trxFolder ? mapResults(dotnetLinks(printGraph(root)), files) : { items: [], unanswered: [] };

  const captureFolder = option(args, '--capture');
  if (captureFolder) {
    await mkdir(join(runFolder, 'capture'), { recursive: true });
    for (const source of await filesUnder(resolve(root, captureFolder), (name) => PICTURES.has(extname(name).toLowerCase()))) {
      const name = basename(source);
      await copyFile(source, join(runFolder, 'capture', name));
      items.push({ kind: 'screenshot', path: `capture/${name}`, outcome: /^fail/i.test(name) ? 'failed' : 'captured' });
    }
  }

  const git = (...rest) => execFileSync('git', rest, { cwd: root }).toString('utf8').trim();
  const manifest = {
    version: 1,
    branch: option(args, '--branch') ?? git('rev-parse', '--abbrev-ref', 'HEAD'),
    commit: git('rev-parse', 'HEAD'),
    ranAt: option(args, '--ran-at') ?? new Date().toISOString(),
    depth: option(args, '--depth') ?? 'full',
    items,
  };
  await writeFile(join(runFolder, 'manifest.json'), `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');

  const shown = relative(root, runFolder).split(sep).join('/');
  console.log(`${shown}/manifest.json: ${items.length} items from ${files.length} TRX files`);
  if (unanswered.length) {
    console.log(`${unanswered.length} tests links no result answered:`);
    for (const line of unanswered) console.log(`  ${line}`);
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).catch((error) => {
    console.error(error.message);
    process.exit(1);
  });
}
