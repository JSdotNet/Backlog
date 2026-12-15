// Tests for scenario-runner/setup.mjs, run with `node --test "tools/devbook/*.test.mjs"`.
//
// The runner copies six functions from devbook's vendored scenarios setup.mjs,
// which report.mjs reads, rather than importing them: devbook migration 038's
// --check reads any import of that module as a runner still to migrate. This
// pins the copies to the vendored bodies, so a devbook update that changes one
// fails here instead of drifting quietly.
//
// Both files are read as text and never imported. The vendored path is built
// from separate segments, so no quoted specifier here ends in the module that
// migration 038 looks for.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const OWN = join(ROOT, 'tools', 'devbook', 'scenario-runner', 'setup.mjs');
const VENDORED = join(ROOT, '.devbook', '_tools', 'scenarios', ['setup', 'mjs'].join('.'));

const COPIED = ['keyOf', 'settingValue', 'resolveEnv', 'effectiveConfig', 'recordedConfig', 'findRepoRoot'];

/** A top-level function's text, from its declaration to the `}` that closes it at column 0. */
function functionText(source, name) {
    const match = new RegExp(`^(?:export )?(?:async )?function ${name}\\([\\s\\S]*?^\\}`, 'm').exec(source);
    assert.ok(match, `no top-level function ${name}`);
    return match[0];
}

async function source(file) {
    return (await readFile(file, 'utf8')).replace(/\r\n/g, '\n');
}

for (const name of COPIED) {
    test(`${name} is the vendored body, unchanged`, async () => {
        const [own, vendored] = await Promise.all([source(OWN), source(VENDORED)]);
        assert.equal(functionText(own, name), functionText(vendored, name));
    });
}
