#!/usr/bin/env node
// evidence-run.mjs — Backlog's recipe for devbook's `test-evidence` map step and
// `publish-evidence` assemble step (.agents/skills/test-evidence.md,
// .agents/skills/publish-evidence.md).
//
//   node tools/devbook/evidence-run.mjs --out <run folder> [--trx <folder>]
//        [--capture <folder>] [--claims <file>] [--journeys [<root>]]
//        [--branch <name>] [--depth <depth>] [--ran-at <iso>]
//
// Copies every TRX file under --trx into <out>/tests/, every picture under
// --capture into <out>/capture/ at its path below --capture, and every journey run folder under --journeys —
// each `<root>/.devbook/domain/**/scenarios*/<journey>/` holding a run.json,
// <root> the worktree root when omitted — into <out>/journeys/ at its path below
// <root>, then writes <out>/manifest.json in the version 1 shape
// `.devbook/_tools/devbook-meta/evidence-manifest.schema.json` fixes: one `test`
// item per TRX result a chapter's `dotnet` link names, claiming that chapter —
// except a journey class's derived `e2e` entry, which the journey's own run
// answers — one `screenshot` item per picture, claiming the chapter address the
// --claims file gives its path below --capture, and per journey run the items
// .agents/skills/journey-run.md "Return" lists, claiming the journey — a run whose
// journey is gone or whose signature is no longer the journey's is left out, so
// an edited journey never keeps an old run's `passed`. The nightly
// passes --journeys the runs it carried forward from evidence/main with the ones
// its Linux e2e job walked that night laid over them. The links are read from the
// graph `build.mjs --print` writes; no runner format reaches devbook, which reads
// the manifest alone. It prints the links no result answered, one per line, and
// never drops a failed result.
//
// Everything under `.devbook/_tools/` is the devbook plugin's and refreshed by
// `devbook:update`, so this recipe lives here, as check-metadata.mjs does.

import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { copyFile, cp, mkdir, readdir, readFile, writeFile } from 'node:fs/promises';
import { basename, dirname, extname, join, posix, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

import { parseScenariosFile, resolveInside, SCENARIO_FOLDER, splitAddress } from '../../.devbook/_tools/scenarios/parse.mjs';
import { journeySignature } from '../../.devbook/_tools/scenarios/signature.mjs';
import { validateManifest } from '../../.devbook/_tools/devbook-meta/evidence-manifest.mjs';
import { specJourneys } from '../../.devbook/_tools/devbook-meta/scenario.mjs';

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

/**
 * Each chapter's `dotnet` selectors: `[{ claim, selector, entry }]`, `entry` the
 * link as the chapter writes it. An entry in
 * `journeyEntries` is left out: it is the `e2e` entry devbook derives from a
 * journey's `[Journey]` class, which the trace answers with that journey's
 * `journey` item and never with a `test` item, so the class's TRX result is not
 * this link's evidence: on the Windows nightly it is a skip, and from the Linux e2e
 * job it is the same walk the journey's run.json already reports part by part.
 */
export function dotnetLinks(graph, journeyEntries = new Set()) {
  // A chapter appears in every scope that holds it; its links count once.
  const links = [];
  const seen = new Set();
  for (const scope of Object.values(graph.scopes ?? {})) {
    for (const element of scope.graph?.elements?.nodes ?? []) {
      const node = element.data ?? element;
      if (node.type !== 'chapter') continue;
      for (const entry of Array.isArray(node.tests) ? node.tests : node.tests ? [node.tests] : []) {
        if (journeyEntries.has(String(entry).trim())) continue;
        const match = /^[^:]+:dotnet:(.+)$/.exec(String(entry).trim());
        const key = match && `${node.id}\u0000${match[0]}`;
        if (match && !seen.has(key)) {
          seen.add(key);
          links.push({ claim: node.id, selector: match[1].trim(), entry });
        }
      }
    }
  }
  return links;
}

const SOURCE_SKIP = new Set(['bin', 'obj', 'node_modules']);

/**
 * The `e2e:dotnet:<class>` entries devbook derives from the `[Journey]` classes
 * under `root`, found as its checker finds them (`specJourneys`). Build output
 * and dot-folders are skipped.
 */
export async function journeyEntries(root) {
  const entries = new Set();
  // Skipped folders are never entered, so build output and .git cost nothing.
  async function walk(rel) {
    let found;
    try {
      found = await readdir(rel ? join(root, rel) : root, { withFileTypes: true });
    } catch {
      return;
    }
    for (const entry of found) {
      const child = rel ? `${rel}/${entry.name}` : entry.name;
      if (entry.isDirectory()) {
        if (!SOURCE_SKIP.has(entry.name) && !entry.name.startsWith('.')) await walk(child);
        continue;
      }
      if (!entry.isFile() || extname(entry.name) !== '.cs') continue;
      const source = await readFile(join(root, child), 'utf8');
      if (!source.includes('Journey')) continue;
      for (const spec of specJourneys(child, source)) if (spec.runner === 'dotnet') entries.add(`e2e:dotnet:${spec.selector}`);
    }
  }
  await walk('');
  return entries;
}

/**
 * The manifest items the results answer: one per (claim, TRX file, outcome), so
 * a chapter whose tests sit in one project reads as one passed item, and a failed
 * result is never folded into a passed one. With `withLink` it is one per link
 * as well, each item naming the `tests` entry it answers, so the trace sees which of
 * a chapter's links went unanswered. `unanswered` lists each link no result answered.
 */
export function mapResults(links, files, { withLink = false } = {}) {
  const items = new Map();
  const unanswered = [];
  for (const { claim, selector, entry } of links) {
    let answered = false;
    for (const { path, results } of files) {
      for (const result of results) {
        if (!result.names.some((name) => selects(selector, name))) continue;
        answered = true;
        const link = withLink ? { link: entry } : {};
        const key = `${claim}\u0000${path}\u0000${result.outcome}\u0000${link.link ?? ''}`;
        if (!items.has(key)) items.set(key, { claim, ...link, kind: 'test', path, outcome: result.outcome });
      }
    }
    if (!answered) unanswered.push(`${claim} ${selector}`);
  }
  return { items: [...items.values()], unanswered };
}

/** Whether the vendored manifest takes an item's `link`; one from before it refuses the field. */
export function manifestTakesLink(validate = validateManifest) {
  const item = { claim: 'a.md#b', link: 'unit:dotnet:A', kind: 'test', path: 'a.trx', outcome: 'passed' };
  return !validate({ version: 1, branch: 'main', commit: 'abcdef1', ranAt: '2026-01-01T00:00:00Z', depth: 'full', items: [item] }).length;
}

/** Whether a run.json's path below a root is a journey run's: `.devbook/domain/<context>/scenarios<.name>/<journey>/run.json`. */
export function isJourneyRun(relPath) {
  const segments = relPath.split(/[\\/]/);
  return (
    segments.length >= 6 &&
    segments[0] === '.devbook' &&
    segments[1] === 'domain' &&
    segments.at(-1) === 'run.json' &&
    /^scenarios(?:\.[^./]+)*$/i.test(segments.at(-3))
  );
}

/**
 * The manifest items of one journey run, as .agents/skills/journey-run.md
 * "Return" lists them: the run, `failed` when a part failed, `skipped` when none
 * did and one is `not-run` or it records no part, else `passed`; each label this run took, `captured`
 * — a label whose shot an earlier run took is left out — and each failed part's
 * failure screenshot, `failed`. `folder` is the run folder's path relative to the
 * manifest; `exists(name)` says whether a file the run names is in it.
 */
export function journeyItems(run, folder, exists = () => true) {
  const claim = run.journey;
  const parts = Array.isArray(run.parts) ? run.parts : [];
  const outcome = parts.some((part) => part.outcome === 'failed')
    ? 'failed'
    : !parts.length || parts.some((part) => part.outcome !== 'passed')
      ? 'skipped'
      : 'passed';
  const items = [{ claim, kind: 'journey', path: `${folder}/run.json`, outcome }];
  for (const shot of Object.values(run.shots ?? {})) {
    if (shot?.file && shot.ranAt === run.ranAt && exists(shot.file)) {
      items.push({ claim, kind: 'screenshot', path: `${folder}/${shot.file}`, outcome: 'captured' });
    }
  }
  for (const part of parts) {
    if (part.outcome === 'failed' && part.failureShot && exists(part.failureShot)) {
      items.push({ claim, kind: 'screenshot', path: `${folder}/${part.failureShot}`, outcome: 'failed' });
    }
  }
  return items;
}

/**
 * Why a run no longer proves its journey, or null when it still does: the
 * journey is gone from its scenarios file under `repoRoot`, or the run's
 * signature is not the journey's current one. A run carried forward from an
 * earlier publish would otherwise keep showing an edited journey `passed`.
 */
export async function staleReason(run, repoRoot) {
  const { path: file, anchor } = splitAddress(run.journey);
  let journey = null;
  try {
    const scenarios = parseScenariosFile(await readFile(resolveInside(repoRoot, file), 'utf8'), file);
    journey = scenarios.isScenarios ? scenarios.journeys.find((candidate) => candidate.isScenario && candidate.slug === anchor) : null;
  } catch {
    journey = null;
  }
  if (!journey) return `${run.journey} is no longer a journey`;
  const current = await journeySignature(journey, repoRoot, SCENARIO_FOLDER);
  return run.signature === current ? null : `ran signature ${run.signature ?? '(none)'}, the journey's is now ${current}`;
}

/**
 * Copy every journey run folder under `root` into `<runFolder>/journeys/`, at its
 * path below `root`, and return their manifest items. A run.json that is not
 * version 3 or names no journey, and a run `staleReason` refuses against the
 * journeys under `repoRoot`, is reported on one line and left out.
 */
export async function collectJourneys(root, runFolder, repoRoot = root) {
  const items = [];
  for (const file of await filesUnder(join(root, '.devbook', 'domain'), (name) => name === 'run.json')) {
    const rel = relative(root, file).split(sep).join('/');
    if (!isJourneyRun(rel)) continue;
    let run;
    try {
      run = JSON.parse(await readFile(file, 'utf8'));
    } catch (error) {
      console.error(`${rel}: ${error.message}; left out`);
      continue;
    }
    if (run?.version !== 3 || typeof run.journey !== 'string' || !run.journey) {
      console.error(`${rel}: not a run.json version 3 naming its journey; left out`);
      continue;
    }
    const stale = await staleReason(run, repoRoot);
    if (stale) {
      console.error(`${rel}: ${stale}; left out`);
      continue;
    }
    const source = dirname(file);
    const folder = `journeys/${dirname(rel)}`;
    await cp(source, join(runFolder, folder), { recursive: true });
    items.push(...journeyItems(run, folder, (name) => existsSync(join(source, name))));
  }
  return items;
}

/**
 * The claims file's object: each picture's path below the capture folder to the
 * chapter address it shows. `name` is the file as the error messages name it.
 */
export function readClaims(text, name) {
  let claims;
  try {
    claims = JSON.parse(text);
  } catch (error) {
    throw new Error(`${name}: ${error.message}`);
  }
  if (!claims || typeof claims !== 'object' || Array.isArray(claims)) throw new Error(`${name} must be a JSON object from a picture's path to a chapter address`);
  for (const [path, claim] of Object.entries(claims)) {
    if (typeof claim !== 'string' || !claim.trim()) throw new Error(`${name}: ${path} must name a chapter address`);
    claims[path] = claim.trim();
  }
  return claims;
}

/**
 * The pictures' manifest items, each one `claims` names given that address as
 * its `claim`. `pictures` is `{ source, item }`, `source` the path below the
 * capture folder; a claims path matches with either slash and a leading `./`.
 * A claims path that names no picture throws, so a claim never silently lands
 * on nothing.
 */
export function applyClaims(pictures, claims = {}) {
  const slash = (path) => posix.normalize(path.replaceAll('\\', '/'));
  const byPath = new Map(Object.entries(claims).map(([path, claim]) => [slash(path), claim]));
  const missing = [...byPath.keys()].filter((path) => !pictures.some((picture) => slash(picture.source) === path));
  if (missing.length) throw new Error(`--claims names ${missing.join(', ')}, but the capture folder holds no picture there`);
  return pictures.map(({ source, item }) => (byPath.has(slash(source)) ? { claim: byPath.get(slash(source)), ...item } : item));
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

/** An option whose value may be left out: `fallback` when it is, undefined when the option is absent. */
function optionalValue(args, name, fallback) {
  const at = args.indexOf(name);
  if (at < 0) return undefined;
  const value = args[at + 1];
  return value === undefined || value.startsWith('--') ? fallback : value;
}

function inside(root, given, name) {
  const folder = resolve(root, given);
  if (folder !== root && !folder.startsWith(root + sep)) throw new Error(`${name} ${given} is outside the worktree`);
  return folder;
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
  const { items, unanswered } = trxFolder ? mapResults(dotnetLinks(printGraph(root), await journeyEntries(root)), files, { withLink: manifestTakesLink() }) : { items: [], unanswered: [] };

  const captureFolder = option(args, '--capture');
  const claimsFile = option(args, '--claims');
  if (claimsFile && !captureFolder) throw new Error('--claims names pictures below --capture, so it needs --capture');
  if (captureFolder) {
    const claims = claimsFile ? readClaims(await readFile(inside(root, claimsFile, '--claims'), 'utf8'), claimsFile) : {};
    const from = resolve(root, captureFolder);
    // Kept at its path below --capture: two sequences both number their shots
    // from 01, and a flat copy would put one claim beside the other's frame.
    const pictures = (await filesUnder(from, (name) => PICTURES.has(extname(name).toLowerCase()))).map((source) => {
      const below = relative(from, source).split(sep).join('/');
      return { source: below, file: source, item: { kind: 'screenshot', path: `capture/${below}`, outcome: /^fail/i.test(basename(source)) ? 'failed' : 'captured' } };
    });
    // Claims are checked before a picture is copied, so a refused file leaves no capture behind.
    const claimed = applyClaims(pictures, claims);
    for (const { file, item } of pictures) {
      await mkdir(dirname(join(runFolder, item.path)), { recursive: true });
      await copyFile(file, join(runFolder, item.path));
    }
    items.push(...claimed);
  }

  const journeysRoot = optionalValue(args, '--journeys', '.');
  let journeys = 0;
  if (journeysRoot !== undefined) {
    const found = await collectJourneys(inside(root, journeysRoot, '--journeys'), runFolder, root);
    journeys = found.filter((item) => item.kind === 'journey').length;
    items.push(...found);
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
  console.log(`${shown}/manifest.json: ${items.length} items from ${files.length} TRX files and ${journeys} journey runs`);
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
