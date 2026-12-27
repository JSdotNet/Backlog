// Whether the Backlog app is there (hooks/backlog-present.mjs), asked against a temporary
// settings.json, a stand-in headers helper and a local server, and how the orchestrator,
// project-manager and execute-plan skills ask it. The sequencer's reasons are in sequencer.test.mjs.
//   node --test plugins/backlog-herdr/tests/backlog-present.test.mjs
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import fs from "node:fs";
import http from "node:http";
import os from "node:os";
import path from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";

import { NOT_INSTALLED, NOT_RUNNING, presenceOf } from "../hooks/backlog-present.mjs";

const ROOT = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");
const PRESENT = path.join(ROOT, "hooks", "backlog-present.mjs");
const PM_CALL = path.join(ROOT, "skills", "project-manager", "assets", "pm-call.mjs");
const REPO = "acme/widgets";
const GRANTS = { manager: "g-manager", delivery: "g-delivery", projectManagers: { [REPO]: "g-pm" } };

const pong = (request, response) => {
    response.writeHead(200, { "content-type": "text/event-stream" });
    response.end(`event: message\ndata: ${JSON.stringify({ jsonrpc: "2.0", id: 1, result: {} })}\n\n`);
};
const mint = `console.log(JSON.stringify({ Authorization: "Bearer t-" + process.argv[3] }));`;

// Runs `body` with a stand-in app: `reply` answers its listener (null: nothing listens), `settings`
// is its settings.json given the port (null: no file), `helper` its headers helper's source.
async function withApp({ reply = pong, settings = (port) => ({ mcpServer: { port, grants: GRANTS } }), helper = mint }, body) {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "present-"));
    const seen = [];
    const server = http.createServer((request, response) => {
        seen.push(request.headers.authorization);
        reply(request, response);
    });
    await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
    const { port } = server.address();
    const stop = () => new Promise((resolve) => server.close(resolve));
    if (!reply) await stop();
    // The folder settingsPath reads on each platform, macOS' under the home.
    const app = path.join(process.platform === "darwin" ? path.join(root, "Library", "Application Support") : root, "Backlog");
    fs.mkdirSync(path.join(app, "hooks"), { recursive: true });
    if (settings) fs.writeFileSync(path.join(app, "settings.json"), JSON.stringify(settings(port)));
    if (helper) fs.writeFileSync(path.join(app, "hooks", "backlog-mcp-headers.mjs"), helper);
    const env = { ...process.env, HOME: root, USERPROFILE: root, LOCALAPPDATA: root, XDG_DATA_HOME: root, BACKLOG_MCP_PORT: "", BACKLOG_MCP_TOKEN: "dev" };
    // Not spawnSync: the listener answers from this process.
    const run = (...args) =>
        new Promise((resolve) => {
            const child = spawn(process.execPath, args, { env });
            let stdout = "";
            let stderr = "";
            child.stdout.on("data", (chunk) => (stdout += chunk));
            child.stderr.on("data", (chunk) => (stderr += chunk));
            child.on("close", (status) => resolve({ status, stderr, out: stdout ? JSON.parse(stdout) : null }));
        });
    try {
        await body({ run, seen });
    } finally {
        if (server.listening) await stop();
        fs.rmSync(root, { recursive: true, force: true });
    }
}

// Each skill's own command, and the token its grant gives.
const COMMANDS = [
    ["the orchestrator's", [PRESENT, "manager"], "Bearer t-g-manager"],
    ["execute-plan's", [PRESENT, "delivery"], "Bearer t-g-delivery"],
    ["the project manager's", [PM_CALL, "present", REPO], "Bearer t-g-pm"],
];

for (const [whose, command, bearer] of COMMANDS) {
    test(`${whose} check reads present when the app answers under its grant`, () =>
        withApp({}, async ({ run, seen }) => {
            assert.deepEqual(await run(...command), { status: 0, stderr: "", out: { answer: "present", sentence: "Backlog is running." } });
            assert.deepEqual(seen, [bearer]);
        }));

    test(`${whose} check reads not-running when the grant is recorded and nothing answers`, () =>
        withApp({ reply: null }, async ({ run }) => {
            assert.deepEqual((await run(...command)).out, { answer: "not-running", sentence: NOT_RUNNING });
        }));

    test(`${whose} check reads not-installed with no settings.json, or no such grant in it, BACKLOG_MCP_TOKEN set or not`, async () => {
        for (const settings of [null, (port) => ({ mcpServer: { port, grants: {} } })]) {
            await withApp({ settings }, async ({ run, seen }) => {
                assert.deepEqual((await run(...command)).out, { answer: "not-installed", sentence: NOT_INSTALLED });
                assert.deepEqual(seen, []);
            });
        }
    });
}

test("the sentences are the ones the skills promise", () => {
    assert.equal(NOT_RUNNING, "Backlog is not running: start the Backlog app.");
    assert.equal(NOT_INSTALLED, "This needs the Backlog app, which is not set up on this machine.");
});

test("no headers helper, no broker behind it, or another program on the port reads not-running", async () => {
    const down = `process.stderr.write("The Backlog token broker is not running: start the Backlog desktop app.\\n"); process.exit(1);`;
    const page = (request, response) => response.end("<html>hello</html>");
    for (const app of [{ helper: null }, { helper: down }, { reply: page }]) {
        await withApp(app, async ({ run }) => assert.equal((await run(PRESENT, "manager")).out.answer, "not-running"));
    }
});

test("an app that refuses the grant is running, and the sentence says it refused", async () => {
    const revoked = `process.stderr.write("The Backlog token broker refused grant g-manager: revoked.\\n"); process.exit(1);`;
    const refuse = (request, response) => response.writeHead(403).end();
    for (const app of [{ helper: revoked }, { reply: refuse }]) {
        await withApp(app, async ({ run }) => {
            const { out } = await run(PRESENT, "manager");
            assert.equal(out.answer, "present");
            assert.match(out.sentence, /^Backlog is running but refused the manager grant: /);
        });
    }
});

test("a settings.json caught half written is read again before it reads not-installed", async () => {
    const reads = [{ url: "", grant: null }, { url: "", grant: "g-manager" }];
    const env = { LOCALAPPDATA: os.tmpdir(), XDG_DATA_HOME: os.tmpdir() };
    assert.equal((await presenceOf(async () => reads.shift(), "manager", { env })).answer, "not-running");
    assert.equal(reads.length, 0);
});

test("no grant named is a usage error", () =>
    withApp({}, async ({ run }) => {
        const { status, stderr } = await run(PRESENT);
        assert.equal(status, 2);
        assert.match(stderr, /usage/);
    }));

const skillOf = (name) => fs.readFileSync(path.join(ROOT, "skills", name, "SKILL.md"), "utf8");

test("both loops check before their check-in: not-installed ends the loop, not-running waits for the next tick", () => {
    for (const [name, command] of [["orchestrator", "backlog-present.mjs manager"], ["project-manager", "pm-call.mjs present <repo>"]]) {
        const step = skillOf(name).match(/^1\. \*\*Check in\*\*.*$/m)?.[0] ?? "";
        assert.ok(step.includes(command), `${name}'s first step never runs ${command}`);
        assert.ok(step.indexOf(command) < step.indexOf("standing-session.md#check-in"), `${name} checks in first`);
        assert.match(step, /`not-installed` → say its `sentence` and end the loop/);
        assert.match(step, /`not-running` → say its `sentence` once as the whole reply, a quiet tick after that, do no step and end the turn/);
    }
});

test("execute-plan checks the delivery grant before it reads the plan, and stops on any answer but present", () => {
    const text = skillOf("execute-plan");
    const check = text.indexOf("backlog-present.mjs delivery");
    assert.ok(check > 0 && check < text.indexOf("`get_plan_items`"));
    assert.match(text, /any `answer` but `present` → say its `sentence` and stop, with nothing started/);
});
