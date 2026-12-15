// Moved here from .devbook/_tools/scenarios/ by devbook migration 038-journey-specs-own-runner.
// The repository owns this file: devbook no longer ships or updates it.
// setup.ts — the scenario runner a derived spec imports.
//
//   // scenario: .devbook/domain/work/scenarios.md#set-up-and-fill-the-backlog
//   // signature: 9c41e2a0
//   import { scenario, shot } from '../../../.devbook/_tools/scenarios/setup';
//
//   scenario('set-up-and-fill-the-backlog', ({ part }) => {
//     part('Statuses are set up', async ({ page, step }) => { … await shot(page, 'statuses-set-up'); });
//   });
//
// One serial group per journey, one test per part. Before the first part it
// reads the journey the spec header names, resolves the effective configuration, calls the repository's setup
// hook — tenant, data sets, flags, settings, then sign-in per portal — and
// opens `start`. It keeps one browser context per portal for the whole
// journey, so moving between portals keeps each session. A part that fails
// leaves a screenshot of the page it was on.
//
// Options, set under `use` in the Playwright config:
//   scenarioHook    the setup hook, from the repository root; default e2e/scenario-setup.ts
//   scenarioFolder  where profiles.json and data/ live; default .devbook/scenarios
// SCENARIO_PROFILE in the environment runs every journey under that profile instead of its own.

import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import type { Browser, BrowserContext, BrowserContextOptions, Page } from '@playwright/test';
import { dataFolder, listJourneys, parseSpecHeader, readProfiles, resolveInside, SCENARIO_FOLDER, splitAddress } from '../../../.devbook/_tools/scenarios/parse.mjs';
import { playwrightTest } from '../../../.devbook/_tools/scenarios/playwright.mjs';
import { effectiveConfig, findRepoRoot, resolveEnv, runSetup, specFile } from './setup.mjs';
import { failureShot, shot } from '../../../.devbook/_tools/scenarios/shot';

export { shot };

// The suite's own copy, not one resolved from this folder; see playwright.mjs.
const { test: base } = playwrightTest() as typeof import('@playwright/test');

type Options = { scenarioHook: string; scenarioFolder: string };

export const test = base.extend<{}, Options>({
  scenarioHook: ['e2e/scenario-setup.ts', { option: true, scope: 'worker' }],
  scenarioFolder: [SCENARIO_FOLDER, { option: true, scope: 'worker' }],
});

export type PartArgs = {
  /** The page of the portal the journey is on now. */
  page: Page;
  /** Move to another portal's signed-in page; later parts continue there. */
  portal: (name: string) => Promise<Page>;
  step: <T>(title: string, body: () => Promise<T>) => Promise<T>;
};

type Part = (title: string, body: (args: PartArgs) => Promise<void>) => void;

// The project `use` options a browser context takes. A context made in beforeAll
// does not get them from Playwright's own `context` fixture, so they are passed on.
const CONTEXT_KEYS = [
  'acceptDownloads', 'bypassCSP', 'colorScheme', 'deviceScaleFactor', 'extraHTTPHeaders', 'geolocation',
  'hasTouch', 'httpCredentials', 'ignoreHTTPSErrors', 'isMobile', 'javaScriptEnabled', 'locale', 'offline',
  'permissions', 'proxy', 'reducedMotion', 'screen', 'storageState', 'timezoneId', 'userAgent', 'viewport',
];

function contextOptionsOf(use: Record<string, unknown>): BrowserContextOptions {
  const options: Record<string, unknown> = { ...((use.contextOptions as object) ?? {}) };
  for (const key of CONTEXT_KEYS) if (use[key] !== undefined) options[key] = use[key];
  return options as BrowserContextOptions;
}

/** Declare a journey's spec: `name` is the journey's anchor; the header's address finds it. */
export function scenario(name: string, body: (api: { part: Part }) => void): void {
  test.describe.serial(name, () => {
    const pages = new Map<string, Page>();
    const contexts: BrowserContext[] = [];
    let browser: Browser | undefined;
    let portals: Record<string, string> = {};
    let current: Page | undefined;
    let contextOptions: BrowserContextOptions = {};

    const open = async (portal: string): Promise<Page> => {
      const existing = pages.get(portal);
      if (existing) return existing;
      if (!browser) throw new Error('the scenario has not been set up');
      if (!(portal in portals)) throw new Error(`portal "${portal}" is not in the profile`);
      const context = await browser.newContext({ ...contextOptions, baseURL: resolveEnv(portals[portal]) });
      contexts.push(context);
      const page = await context.newPage();
      pages.set(portal, page);
      return page;
    };

    test.beforeAll(async ({ browser: shared, scenarioHook, scenarioFolder }, info) => {
      browser = shared;
      contextOptions = contextOptionsOf(info.project.use as Record<string, unknown>);
      const root = findRepoRoot(process.cwd());
      // The journey the spec header names, as `<scenarios file>#<journey>`.
      const header = parseSpecHeader(await readFile(specFile(info), 'utf8'));
      if (!header.page) throw new Error('the spec has no `// scenario: <scenarios file>#<journey>` header');
      const { path: file, anchor } = splitAddress(header.page);
      const journey = (await listJourneys(root)).find((candidate) => candidate.path === file && candidate.slug === anchor);
      if (!journey) throw new Error(`no journey at ${header.page}`);
      const profiles = await readProfiles(root, scenarioFolder);
      if (!profiles.map) throw new Error(`${path.join(scenarioFolder, 'profiles.json')} ${profiles.error ?? 'does not exist'}`);
      const config = effectiveConfig(journey, profiles.map, { override: process.env.SCENARIO_PROFILE });
      portals = config.portals;

      let hookPath: string;
      try {
        hookPath = resolveInside(root, scenarioHook);
      } catch {
        throw new Error(`the scenario setup hook ${scenarioHook} resolves outside the repository; set scenarioHook under use in the Playwright config`);
      }
      await readFile(hookPath).catch(() => {
        throw new Error(`the scenario setup hook ${scenarioHook} does not exist; set scenarioHook under use in the Playwright config`);
      });
      const loaded = await import(pathToFileURL(hookPath).href);
      const hook = loaded.default ?? loaded;

      await runSetup({ hook, config, open, dataFolder: (name: string) => dataFolder(root, scenarioFolder, name) });
      if (config.start) {
        current = await open(config.start.portal);
        await current.goto(config.start.route);
      } else if (config.defaultPortal) {
        current = await open(config.defaultPortal);
      }
    });

    test.afterEach(async ({}, info) => {
      await failureShot(current, info);
    });

    test.afterAll(async () => {
      for (const context of contexts) await context.close();
    });

    body({
      part: (title, run) =>
        test(title, async () => {
          if (!current) throw new Error(`scenario "${name}" has no page open: its profile defines no portal`);
          await run({
            page: current,
            portal: async (name) => (current = await open(name)),
            step: (stepTitle, stepBody) => test.step(stepTitle, stepBody),
          });
        }),
    });
  });
}
