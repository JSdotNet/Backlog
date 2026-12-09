#!/usr/bin/env node
// journey-run.mjs — the Node step of Backlog's `journey-run` procedure
// (.agents/skills/journey-run.md): turns the result an xUnit journey class
// writes into the journey's run.json version 3 and its PNGs, through devbook's
// own `writeRun` (.devbook/_tools/scenarios/report.mjs, README "The run").
//
//   node tools/devbook/journey-run.mjs <result.json>
//
// The result is `{ journey, signature, ranAt, parts, captured, failures }`:
// `journey` the address `<scenarios file>#<journey>`, `signature` the one the
// class's [Journey] attribute carries, `parts` per part anchor `{ outcome:
// passed|failed, durationMs, failure: { step, message } }`, `captured` per label
// and `failures` per part anchor a PNG path, absolute or repository-relative. A
// part absent from `parts` is not-run.
//
// It refuses — exit 1, nothing written — a signature that is not the journey's
// current one (the spec is stale: bring it to the journey), a part or label the
// journey does not have, and a relative PNG path that climbs out of the
// repository; an absolute one is copied from wherever the suite wrote it. A result that
// executed no part writes nothing and exits 0, as devbook's reporter does for a
// listing. The profile resolves as the reporter resolves it: SCENARIO_PROFILE,
// else the journey's `profile`, else `default`; run.json records no portal URL,
// so an unset `env:` portal changes nothing here.
//
// Everything under `.devbook/_tools/` is the devbook plugin's and refreshed by
// `devbook:update`, so this step lives here, as evidence-run.mjs does.

import { readFile } from 'node:fs/promises';
import { isAbsolute, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

import { labelsOf, parseScenariosFile, readProfiles, resolveInside, SCENARIO_FOLDER, splitAddress } from '../../.devbook/_tools/scenarios/parse.mjs';
import { writeRun } from '../../.devbook/_tools/scenarios/report.mjs';
import { effectiveConfig, findRepoRoot, recordedConfig } from '../../.devbook/_tools/scenarios/setup.mjs';
import { journeySignature } from '../../.devbook/_tools/scenarios/signature.mjs';

const OUTCOMES = new Set(['passed', 'failed']);

/** A refusal: the result cannot become a run, and nothing was written. */
export class RefusedError extends Error {}

/** The journey `address` names, parsed from its scenarios file under `repoRoot`. */
export async function readJourney(repoRoot, address) {
  const { path: file, anchor } = splitAddress(String(address ?? ''));
  if (!file || !anchor) throw new RefusedError(`journey "${address ?? ''}" is not <scenarios file>#<journey>`);
  let text;
  try {
    text = await readFile(resolveInside(repoRoot, file), 'utf8');
  } catch (error) {
    throw new RefusedError(`${file}: ${error.code === 'ENOENT' ? 'does not exist' : error.message}`);
  }
  const scenarios = parseScenariosFile(text, file);
  const journey = scenarios.isScenarios ? scenarios.journeys.find((candidate) => candidate.isScenario && candidate.slug === anchor) : null;
  if (!journey) throw new RefusedError(`${address} names no journey — a journey is a \`##\` typed \`scenario\` in a scenarios file`);
  return journey;
}

/**
 * A PNG path from the result. An absolute one is taken wherever it is — the
 * suite may write its shots under BACKLOG_E2E_EVIDENCE, in %TEMP% — since
 * writeRun copies it into the run folder; a relative one that climbs out of the
 * repository is refused.
 */
function imageAt(repoRoot, given, what) {
  if (typeof given !== 'string' || !given) throw new RefusedError(`${what} names no PNG path`);
  if (isAbsolute(given)) return { path: given };
  try {
    return { path: resolveInside(repoRoot, given) };
  } catch {
    throw new RefusedError(`${what}: ${given.replace(/\\/g, '/')} resolves outside the repository`);
  }
}

/**
 * Write one journey's run from an xUnit result. Returns `{ folder, written,
 * pruned }` from `writeRun`, or `{ skipped }` with the reason nothing was
 * written; throws `RefusedError` for a result that must not become a run.
 */
export async function journeyRun({ repoRoot, result, env = process.env }) {
  if (!result || typeof result !== 'object') throw new RefusedError('the result is not a JSON object');
  const journey = await readJourney(repoRoot, result.journey);

  const current = await journeySignature(journey, repoRoot, SCENARIO_FOLDER);
  if (result.signature !== current) {
    throw new RefusedError(
      `${journey.id}: the spec carries signature ${result.signature ?? '(none)'}, the journey's is ${current} — the spec is stale; bring it to the journey`,
    );
  }
  if (typeof result.ranAt !== 'string' || Number.isNaN(Date.parse(result.ranAt))) throw new RefusedError(`ranAt "${result.ranAt ?? ''}" is not an ISO date`);

  const anchors = new Set(journey.parts.map((part) => part.anchor));
  const labels = new Set(labelsOf(journey));
  const parts = {};
  for (const [anchor, part] of Object.entries(result.parts ?? {})) {
    if (!anchors.has(anchor)) throw new RefusedError(`part "${anchor}" is not a part of ${journey.id}`);
    if (!OUTCOMES.has(part?.outcome)) throw new RefusedError(`part "${anchor}" has outcome "${part?.outcome}", not passed or failed`);
    parts[anchor] = { outcome: part.outcome, durationMs: part.durationMs, failure: part.failure ?? undefined };
  }
  const captured = {};
  for (const [label, file] of Object.entries(result.captured ?? {})) {
    if (!labels.has(label)) throw new RefusedError(`label "${label}" is not a shot of ${journey.id}`);
    captured[label] = imageAt(repoRoot, file, `label "${label}"`);
  }
  const failures = {};
  for (const [anchor, file] of Object.entries(result.failures ?? {})) {
    if (!anchors.has(anchor)) throw new RefusedError(`failure shot "${anchor}" is not a part of ${journey.id}`);
    failures[anchor] = imageAt(repoRoot, file, `failure shot "${anchor}"`);
  }

  if (!Object.keys(parts).length) return { skipped: `${journey.id}: the result executed no part, so no run is written` };

  // As the reporter resolves it: a profile that does not resolve records no configuration.
  const profiles = await readProfiles(repoRoot, SCENARIO_FOLDER);
  let profile = env.SCENARIO_PROFILE || journey.setup.profile || 'default';
  let config = null;
  try {
    const resolved = effectiveConfig(journey, profiles.map, { override: env.SCENARIO_PROFILE });
    profile = resolved.profile;
    config = recordedConfig(resolved);
  } catch {
    config = null;
  }

  return writeRun({ repoRoot, journey, signature: result.signature, ranAt: result.ranAt, profile, effectiveConfig: config, parts, captured, failures });
}

async function main(args) {
  if (args.length !== 1) {
    console.error('usage: node tools/devbook/journey-run.mjs <result.json>');
    return 2;
  }
  const repoRoot = findRepoRoot(process.cwd());
  let result;
  try {
    result = JSON.parse(await readFile(resolve(args[0]), 'utf8'));
  } catch (error) {
    console.error(`${args[0]}: ${error.message}`);
    return 1;
  }
  try {
    const run = await journeyRun({ repoRoot, result });
    if (run.skipped) {
      console.log(run.skipped);
      return 0;
    }
    console.log(relative(repoRoot, run.folder).split(sep).join('/'));
    for (const name of run.written) console.log(`  wrote ${name}`);
    for (const name of run.pruned) console.log(`  pruned ${name}`);
    return 0;
  } catch (error) {
    if (!(error instanceof RefusedError)) throw error;
    console.error(`refused: ${error.message}`);
    return 1;
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main(process.argv.slice(2)).then(
    (code) => process.exit(code),
    (error) => {
      console.error(error.message);
      process.exit(1);
    },
  );
}
