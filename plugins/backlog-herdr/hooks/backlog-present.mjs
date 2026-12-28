#!/usr/bin/env node
// Whether the Backlog app is there for a skill of this plugin, asked before the skill does anything:
//
//   node backlog-present.mjs <grant>
//
// <grant> is a key of mcpServer.grants in the app's settings.json: `manager` for the orchestrator,
// `delivery` for execute-plan. The project manager's grant is its repository's, so
// `pm-call.mjs present <owner/name>` asks for it through presenceOf.
//
// Prints { "answer", "sentence" } and exits 0, the sentence for the skill to say as it stands:
//   present        the app answers under the grant, or answers that it refuses it, which the
//                  sentence says: the skill's own calls then report the refusal
//   not-running    settings.json records the grant, and there is no headers helper or no token broker
//   not-answering  the broker is not known to be gone but gave no token, or it gave one and nothing
//                  answers JSON-RPC on the app's MCP port; the sentence says which
//   no-grant       settings.json records no such grant; BACKLOG_MCP_TOKEN does not stand in
//   not-installed  no settings.json, neither the installed app's nor a Debug build's
// Exits 2 without a grant to ask for. Writes nothing.

import { existsSync } from "node:fs";
import { setTimeout as sleep } from "node:timers/promises";
import { pathToFileURL } from "node:url";

import { authorization, readEndpoint, settingsPath } from "./backlog-grant.mjs";

// The app answers a ping at once; one that takes longer than this is not answering.
const PING_TIMEOUT_MS = 5000;
// The app writes settings.json in place, so a read can meet a half-written file, which holds no grant.
const REREAD_AFTER_MS = 500;

export const NOT_RUNNING = "Backlog is not running: start the Backlog app.";
export const NOT_INSTALLED = "This needs the Backlog app, which is not set up on this machine.";
// The port is matched, not parsed: BACKLOG_MCP_PORT can make a url that URL refuses.
export const notAnswering = (url) =>
    `Backlog is running but does not answer on its MCP port ${/:([^/]+)/.exec(url)?.[1]}: another program may hold that port.`;
// For a grant the app makes on start, once; a repository's own needs the repository registered too.
export const noGrant = (label) => `Backlog has made no ${label} grant: restart the Backlog app, and update it if that does not help.`;

const notRunning = { answer: "not-running", sentence: NOT_RUNNING };
const refused = (label, why) => ({ answer: "present", sentence: `Backlog is running but refused the ${label} grant: ${why}` });

// { answer, sentence } for the endpoint `read` answers: its MCP url and the grant's id, null when
// settings.json records none, which is read twice before it counts. `label` names the grant in a
// sentence; `missing` is the one for a grant settings.json does not record.
export async function presenceOf(read, label, { env = process.env, missing = noGrant(label) } = {}) {
    let { url, grant } = await read();
    if (!grant) {
        await sleep(REREAD_AFTER_MS);
        ({ url, grant } = await read());
    }
    if (!grant) {
        return existsSync(settingsPath(env)) ? { answer: "no-grant", sentence: missing } : { answer: "not-installed", sentence: NOT_INSTALLED };
    }
    const { header, error } = await authorization({ grant, token: null }, label, { env });
    if (!header) {
        // A refusal is the app's own answer, so the app runs.
        if (/broker refused/.test(error)) return refused(label, error);
        if (/^No headers helper|broker is not running/.test(error)) return notRunning;
        // A busy broker, or a helper that failed: neither shows whether the app runs.
        return { answer: "not-answering", sentence: `Backlog gave no ${label} token: ${error}` };
    }
    const unanswered = { answer: "not-answering", sentence: notAnswering(url) };
    try {
        const response = await fetch(url, {
            method: "POST",
            headers: { "content-type": "application/json", accept: "application/json, text/event-stream", authorization: header },
            body: JSON.stringify({ jsonrpc: "2.0", id: 1, method: "ping" }),
            signal: AbortSignal.timeout(PING_TIMEOUT_MS),
        });
        if ([401, 403, 429].includes(response.status)) return refused(label, `it answered ${response.status}.`);
        // Another program may hold the port.
        const isRpc = response.ok && /"jsonrpc"\s*:\s*"2\.0"/.test(await response.text());
        return isRpc ? { answer: "present", sentence: "Backlog is running." } : unanswered;
    } catch {
        return unanswered;
    }
}

// presenceOf for the grant settings.json records under mcpServer.grants[key].
export async function presence(key, { env = process.env } = {}) {
    return presenceOf(() => readEndpoint(key, "/mcp", env), key, { env });
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const key = process.argv[2];
    if (key) {
        process.stdout.write(`${JSON.stringify(await presence(key))}\n`);
    } else {
        process.stderr.write("usage: backlog-present.mjs <grant>\n");
        process.exitCode = 2;
    }
}
