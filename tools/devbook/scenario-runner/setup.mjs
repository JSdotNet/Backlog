// Moved here from .devbook/_tools/scenarios/ by devbook migration 038-journey-specs-own-runner.
// The repository owns this file: devbook no longer ships or updates it.
// setup.mjs — what runs before a journey's first part, without a
// browser: the effective configuration (the profile, then the journey's `flags`
// and `settings` on top) and the order the repository's setup hook is called
// in. `setup.ts` binds it to Playwright; keeping the logic here keeps it
// testable with plain `node --test`.
//
// keyOf, settingValue, resolveEnv, effectiveConfig, recordedConfig, and
// findRepoRoot mirror devbook's vendored .devbook/_tools/scenarios/setup.mjs,
// which report.mjs reads; their bodies are identical, so change both together —
// tools/devbook/scenario-runner-setup.test.mjs fails when they differ.
// They are copied, not imported: devbook migration 038's --check reads any
// import of that module as a runner still to migrate, and would move this one.
// What this file adds is runSetup and specFile.

import { existsSync } from "node:fs";
import path from "node:path";
import { resolveInside, splitPortal } from "../../../.devbook/_tools/scenarios/parse.mjs";

/** The reference's last segment: `context.md#new-board` → `new-board`. */
export function keyOf(reference) {
    const text = String(reference).trim();
    const at = text.lastIndexOf("#");
    return at >= 0 ? text.slice(at + 1) : text;
}

/**
 * A setting value as written: `true`/`false`, a plain decimal that reads back
 * the same as a number (`5`, `-2`, `0.5`), or else the string untouched —
 * `1.10`, `007`, and `0x10` stay strings, because a number would change them.
 */
export function settingValue(raw) {
    const text = String(raw).trim();
    if (text === "true") return true;
    if (text === "false") return false;
    if (/^-?(?:0|[1-9]\d*)(?:\.\d+)?$/.test(text) && String(Number(text)) === text) return Number(text);
    return text;
}

/**
 * A value that may name an environment variable: `env:<NAME>` reads it from
 * `env`, and an unset one is an error rather than an empty URL or secret.
 */
export function resolveEnv(value, env = process.env) {
    if (typeof value !== "string" || !value.startsWith("env:")) return value;
    const name = value.slice(4);
    if (env[name] === undefined || env[name] === "") throw new Error(`environment variable ${name} is not set (named as "${value}")`);
    return env[name];
}

/**
 * The effective configuration a journey runs under.
 *
 * The profile is `override`, else the journey's `profile`, else `default`; it must
 * exist in `profiles`. Its tenant, portals, flags, and settings come first; the
 * journey's `flags` switch a flag on (`-` switches it off) and its `settings` set
 * `<chapter>#<key>=<value>` on top. `start` and each `actor` name a portal, or
 * the profile's first one.
 */
export function effectiveConfig(journey, profiles, { override } = {}) {
    const name = override || journey.setup.profile || "default";
    const profile = profiles?.[name];
    if (!profile || typeof profile !== "object") {
        throw new Error(`profile "${name}" is not defined — profiles: ${Object.keys(profiles ?? {}).join(", ") || "none"}`);
    }
    const portals = { ...(profile.portals ?? {}) };
    const defaultPortal = Object.keys(portals)[0] ?? null;
    const portalOf = (entry) => {
        const { portal, rest } = splitPortal(entry);
        if (!portal && !defaultPortal) throw new Error(`${journey.id} names "${entry}" without a portal, and profile "${name}" defines none`);
        return { portal: portal ?? defaultPortal, rest };
    };

    const flags = { ...(profile.flags ?? {}) };
    for (const entry of journey.setup.flags) {
        const off = entry.trim().startsWith("-");
        flags[keyOf(entry.trim().replace(/^-/, ""))] = !off;
    }
    const settings = { ...(profile.settings ?? {}) };
    for (const entry of journey.setup.settings) {
        const at = entry.indexOf("=");
        if (at <= 0) throw new Error(`setting "${entry}" on ${journey.id} is not <chapter>=<value>`);
        settings[keyOf(entry.slice(0, at))] = settingValue(entry.slice(at + 1));
    }

    let start = null;
    if (journey.setup.start) {
        const { portal, rest } = portalOf(journey.setup.start);
        start = { portal, route: rest };
    }
    const actors = {};
    for (const entry of journey.setup.actor) {
        const { portal, rest } = portalOf(entry);
        if (portal in actors) throw new Error(`${journey.id} names two actors on portal "${portal}"; each portal signs in one actor`);
        actors[portal] = keyOf(rest);
    }
    for (const portal of [start?.portal, ...Object.keys(actors)]) {
        if (portal && !(portal in portals)) {
            throw new Error(`${journey.id} names portal "${portal}", which profile "${name}" does not define — portals: ${Object.keys(portals).join(", ") || "none"}`);
        }
    }

    return {
        profile: name,
        tenant: profile.tenant ?? null,
        portals,
        defaultPortal,
        flags,
        settings,
        data: [...journey.setup.data],
        start,
        actors,
    };
}

/** The part of the effective configuration `run.json` records: no URLs, nothing resolved from the environment. */
export function recordedConfig(config) {
    return { tenant: config.tenant, flags: config.flags, settings: config.settings, data: config.data };
}

/**
 * Call the repository's setup hook in order: apply the tenant, import each
 * data set, set each flag and setting, then sign in once per portal an actor
 * names. `open(portal)` returns the signed-in page for a portal — one browser
 * context each, kept for the whole journey. `dataFolder(name)` is where a data
 * set lives. A hook method the journey needs and the hook lacks is an error; one
 * the journey does not need may be absent.
 *
 * The parameter type is written out because a consumer's `tsc` reads this
 * file through `setup.ts`, and would otherwise infer `dataFolder` as `() => null`.
 *
 * @param {{
 *   hook: any,
 *   config: any,
 *   open: (portal: string) => Promise<any>,
 *   dataFolder?: (name: string) => string | null,
 *   env?: Record<string, string | undefined>,
 * }} options
 * @returns {Promise<void>}
 */
export async function runSetup({ hook, config, open, dataFolder = () => null, env = process.env }) {
    const need = (method, why) => {
        if (typeof hook?.[method] !== "function") throw new Error(`the scenario setup hook has no ${method}(), which ${why}`);
        return hook[method].bind(hook);
    };
    const tenant = resolveEnv(config.tenant, env);
    if (tenant !== null) await need("applyTenant", `tenant "${tenant}" needs`)(tenant);
    for (const name of config.data) await need("importData", `data set "${name}" needs`)(name, tenant, dataFolder(name));
    for (const [flag, on] of Object.entries(config.flags)) await need("setFlag", `flag "${flag}" needs`)(tenant, flag, on);
    for (const [setting, value] of Object.entries(config.settings)) await need("setSetting", `setting "${setting}" needs`)(tenant, setting, value);
    for (const [portal, actor] of Object.entries(config.actors)) {
        const signIn = need("signIn", `actor "${actor}" on portal "${portal}" needs`);
        await signIn(await open(portal), portal, actor);
    }
}

/**
 * The spec file a test or hook belongs to. Not `info.file`: that is where the
 * test or hook is declared, which for a spec built by `scenario()` is setup.ts.
 * The first entry of `titlePath` is the spec, relative to `config.rootDir` — the
 * top-level testDir, else the config's folder — never to the project's testDir,
 * which may lie below it.
 */
export function specFile({ titlePath, config }) {
    if (!titlePath?.[0]) throw new Error("the test has no title path to find its spec file by");
    return path.resolve(config.rootDir, titlePath[0]);
}

/** The repository root: the nearest folder from `start` upward that holds `.devbook/`. */
export function findRepoRoot(start = process.cwd()) {
    let current = path.resolve(start);
    for (;;) {
        if (existsSync(resolveInside(current, ".devbook"))) return current;
        const parent = path.dirname(current);
        if (parent === current) throw new Error(`no .devbook/ folder at or above ${start}`);
        current = parent;
    }
}
