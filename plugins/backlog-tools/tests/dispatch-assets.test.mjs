// The shared dispatch assets' processes (resources/dispatch/assets), run for real: the wait script against a
// stand-in for the app's /session-requests/wait route, manager-call.mjs against a stand-in /mcp,
// and the PowerShell capacity probe. They spawn processes, which `claude plugin test`'s sandbox
// cannot, so they run under
//   node --test plugins/backlog-tools/tests/dispatch-assets.test.mjs
// backlog-desktop's dispatch-sessions runs byte-identical copies of them (its shared-copies test).
// Each runs in a fake app data folder (fake-backlog-app.mjs) whose settings.json records the
// Manager grant and whose headers helper mints "minted-<grant>".

import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { createServer } from "node:http";
import os from "node:os";
import path from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";

import { checkState, fixBrief, fixTitle, isUpdater, redBotPullRequests, skipReason, updateTitle, withRepositories } from "../resources/dispatch/assets/mend-logic.mjs";
import { dispatcherName } from "../resources/dispatch/assets/wait-logic.mjs";
import { fakeBacklogApp } from "./fake-backlog-app.mjs";

const ASSETS = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "resources", "dispatch", "assets");
const request = (id) => ({ kind: "request", id, requestKind: "entry", repository: "JSdotNet/Backlog", brief: "/backlog-tools:run-plan-item entry `x`:" });
const delivery = (id) => ({ kind: "delivery", id, sessionId: "cli-1", desktopSessionId: "local_1", question: "Which database?", answer: "Postgres" });
const grants = { delivery: "g_delivery", questionHook: "g_hook", telemetry: "g_telemetry", manager: "g_manager" };

// A stand-in route answering `handle(req, body)` → { status, json }, recording each call.
async function stand(handle) {
    const calls = [];
    const server = createServer((req, res) => {
        let body = "";
        req.on("data", (chunk) => (body += chunk));
        req.on("end", () => {
            calls.push({ method: req.method, url: req.url, authorization: req.headers.authorization, body: body ? JSON.parse(body) : null });
            const { status = 200, json } = handle(req, body) ?? {};
            res.statusCode = status;
            if (json !== undefined) {
                res.setHeader("content-type", "application/json");
                res.write(JSON.stringify(json));
            }
            res.end();
        });
    });
    await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
    return { calls, port: server.address().port, close: () => server.close() };
}

// Runs the wait script until `until(lines)` holds, then `lingerMs` longer, and answers its lines.
async function waitLines(env, until, lingerMs = 0) {
    const child = spawn(process.execPath, [path.join(ASSETS, "wait-requests.mjs"), "--retry", "50"], { env });
    const lines = [];
    try {
        await new Promise((resolve, reject) => {
            const timer = setTimeout(() => reject(new Error(`timed out after ${JSON.stringify(lines)}`)), 15_000);
            let buffer = "";
            child.stdout.on("data", (chunk) => {
                buffer += chunk;
                const parts = buffer.split(/\r?\n/);
                buffer = parts.pop();
                lines.push(...parts);
                if (until(lines)) {
                    clearTimeout(timer);
                    resolve();
                }
            });
        });
        await new Promise((resolve) => setTimeout(resolve, lingerMs));
    } finally {
        child.kill();
    }
    return lines;
}

test("the wait script sends the Manager grant's token and prints one line per delivery and per request", async () => {
    const answers = [delivery("d1"), delivery("d1"), request("r1"), null, request("r1"), request("r2")];
    const route = await stand(() => {
        const next = answers.shift();
        if (next === undefined) return { status: 404 };
        if (next === null) return { status: 204 };
        return { json: next };
    });
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants } } });
    try {
        const lines = await waitLines({ ...app.env, BACKLOG_MCP_TOKEN: "not-sent" }, (seen) => seen.includes("flag-off"));
        assert.deepEqual(lines, [
            `ready dispatcher=${dispatcherName(os.hostname())} url=http://127.0.0.1:${route.port}/session-requests/wait`,
            "delivery d1 local_1",
            "request r1 entry JSdotNet/Backlog",
            "request r2 entry JSdotNet/Backlog",
            "flag-off",
        ]);
        assert.ok(route.calls.every((call) => call.authorization === "Bearer minted-g_manager"));
    } finally {
        route.close();
        await app.cleanup();
    }
});

test("the wait script says once that the route refused the Manager grant (401)", async () => {
    const route = await stand(() => ({ status: 401 }));
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants } } });
    try {
        // The script keeps asking, each time under a fresh token, and says it once.
        const lines = await waitLines(app.env, (seen) => seen.includes("unauthorized"), 2_000);
        assert.deepEqual(lines.slice(1), ["unauthorized"]);
        assert.ok(route.calls.length >= 3, `only ${route.calls.length} calls`);
        assert.ok(route.calls.every((call) => call.authorization === "Bearer minted-g_manager"));
    } finally {
        route.close();
        await app.cleanup();
    }
});

test("the wait script says once why it has no Manager token, and calls nothing without one", async () => {
    const route = await stand(() => ({ status: 204 }));
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants: { ...grants, manager: "g_refused" } } } });
    try {
        const lines = await waitLines(app.env, (seen) => seen.length >= 2);
        assert.match(lines[1], /^no-token The Backlog token broker refused grant g_refused: revoked\.$/);
        assert.equal(route.calls.length, 0);
    } finally {
        route.close();
        await app.cleanup();
    }
});

test("the wait script prints the dispatcher name alone with --name", () => {
    const run = spawnSync(process.execPath, [path.join(ASSETS, "wait-requests.mjs"), "--name"], { encoding: "utf8" });
    assert.equal(run.status, 0);
    assert.equal(run.stdout.trim(), dispatcherName(os.hostname()));
});

test("the wait script names the Manager's session on every wait with --session", async () => {
    const paths = [];
    const server = createServer((req, res) => {
        paths.push(req.url);
        res.statusCode = paths.length < 3 ? 204 : 404;
        res.end();
    });
    await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
    const { port } = server.address();
    const app = await fakeBacklogApp({ settings: { mcpServer: { port, grants } } });

    const child = spawn(process.execPath, [path.join(ASSETS, "wait-requests.mjs"), "--retry", "50", "--session", "sess-42"], { env: app.env });
    let out = "";
    try {
        await new Promise((resolve, reject) => {
            const timer = setTimeout(() => reject(new Error(`timed out after ${out}`)), 10_000);
            child.stdout.on("data", (chunk) => {
                out += chunk;
                if (out.includes("flag-off")) {
                    clearTimeout(timer);
                    resolve();
                }
            });
        });
    } finally {
        child.kill();
        server.close();
        await app.cleanup();
    }

    assert.ok(paths.length >= 3);
    assert.ok(paths.every((url) => url === "/session-requests/wait?sessionId=sess-42"), JSON.stringify(paths));
    assert.match(out, /^ready dispatcher=\S+ url=http:\/\/127\.0\.0\.1:\d+\/session-requests\/wait\?sessionId=sess-42$/m);
});

test("the wait script says once that the app is unreachable", async () => {
    // A port nothing listens on: bind one, then free it.
    const probe = createServer();
    await new Promise((resolve) => probe.listen(0, "127.0.0.1", resolve));
    const { port } = probe.address();
    await new Promise((resolve) => probe.close(resolve));

    const app = await fakeBacklogApp({ settings: { mcpServer: { port, grants } } });
    try {
        const child = spawn(process.execPath, [path.join(ASSETS, "wait-requests.mjs"), "--retry", "50"], { env: app.env });
        let out = "";
        child.stdout.on("data", (chunk) => (out += chunk));
        await new Promise((resolve) => setTimeout(resolve, 2_000));
        child.kill();
        assert.deepEqual(out.trim().split(/\r?\n/).slice(1), ["unreachable"]);
    } finally {
        await app.cleanup();
    }
});

function managerCall(env, ...args) {
    return new Promise((resolve) => {
        const child = spawn(process.execPath, [path.join(ASSETS, "manager-call.mjs"), ...args], { env });
        let stdout = "";
        let stderr = "";
        child.stdout.on("data", (chunk) => (stdout += chunk));
        child.stderr.on("data", (chunk) => (stderr += chunk));
        child.on("exit", (code) => resolve({ code, stdout, stderr }));
    });
}

test("manager-call sends one tools/call to /mcp under the Manager grant and prints the result", async () => {
    const route = await stand(() => ({
        json: { jsonrpc: "2.0", id: 1, result: { content: [{ type: "text", text: "{}" }], structuredContent: { claimed: true, id: "r1" } } },
    }));
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants } } });
    try {
        const run = await managerCall(app.env, "claim_session_request", JSON.stringify({ id: "r1", dispatcher: "dispatch-sessions-pc" }));
        assert.equal(run.code, 0, run.stderr);
        assert.deepEqual(JSON.parse(run.stdout), { claimed: true, id: "r1" });
        assert.equal(route.calls.length, 1);
        assert.equal(route.calls[0].url, "/mcp");
        assert.equal(route.calls[0].authorization, "Bearer minted-g_manager");
        assert.deepEqual(route.calls[0].body.params, { name: "claim_session_request", arguments: { id: "r1", dispatcher: "dispatch-sessions-pc" } });
    } finally {
        route.close();
        await app.cleanup();
    }
});

test("manager-call reads a server-sent-event answer too", async () => {
    const sse = createServer((req, res) => {
        req.resume();
        req.on("end", () => {
            res.setHeader("content-type", "text/event-stream");
            res.end(`event: message\ndata: ${JSON.stringify({ jsonrpc: "2.0", id: 1, result: { content: [{ type: "text", text: '{"requests":[]}' }] } })}\n\n`);
        });
    });
    await new Promise((resolve) => sse.listen(0, "127.0.0.1", resolve));
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: sse.address().port, grants } } });
    try {
        const run = await managerCall(app.env, "list_session_requests", '{"state":"requested"}');
        assert.equal(run.code, 0, run.stderr);
        assert.deepEqual(JSON.parse(run.stdout), { requests: [] });
    } finally {
        sse.close();
        await app.cleanup();
    }
});

test("manager-call exits 1 with the reason on a 401, a tool error, or no Manager token", async () => {
    const answers = [{ status: 401 }, { json: { jsonrpc: "2.0", id: 1, result: { isError: true, content: [{ type: "text", text: "unknown request r9" }] } } }];
    const route = await stand(() => answers.shift());
    const app = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants } } });
    const refusedApp = await fakeBacklogApp({ settings: { mcpServer: { port: route.port, grants: { ...grants, manager: "g_refused" } } } });
    try {
        const unauthorized = await managerCall(app.env, "list_deliveries", "{}");
        assert.equal(unauthorized.code, 1);
        assert.equal(unauthorized.stdout, "");
        assert.match(unauthorized.stderr, /list_deliveries: Backlog refused the Manager grant \(401\)/);

        const toolError = await managerCall(app.env, "mark_session_request", '{"id":"r9"}');
        assert.equal(toolError.code, 1);
        assert.match(toolError.stderr, /mark_session_request: unknown request r9/);

        const noToken = await managerCall(refusedApp.env, "list_deliveries", "{}");
        assert.equal(noToken.code, 1);
        assert.match(noToken.stderr, /refused grant g_refused/);
        assert.equal(route.calls.length, 2);
    } finally {
        route.close();
        await app.cleanup();
        await refusedApp.cleanup();
    }
});

test("manager-call says how to call it, and refuses arguments that are not JSON", async () => {
    const app = await fakeBacklogApp({ settings: { mcpServer: { grants } } });
    try {
        assert.equal((await managerCall(app.env)).code, 1);
        const bad = await managerCall(app.env, "list_deliveries", "{ half");
        assert.equal(bad.code, 1);
        assert.match(bad.stderr, /not JSON/);
    } finally {
        await app.cleanup();
    }
});

const shell = process.platform === "win32" ? "powershell.exe" : "pwsh";
const probe = (...args) => {
    const run = spawnSync(shell, ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", path.join(ASSETS, "capacity.ps1"), "-Seconds", "1", ...args], {
        encoding: "utf8",
    });
    assert.equal(run.status, 0, run.stderr);
    return JSON.parse(run.stdout.trim());
};

test("the capacity probe reports CPU and free memory against the thresholds", { skip: process.platform !== "win32" && "CIM is Windows-only" }, () => {
    const roomy = probe("-MaxCpu", "100", "-MinFreeGb", "0");
    assert.equal(typeof roomy.cpuPercent, "number");
    assert.ok(roomy.freeGb > 0);
    assert.equal(roomy.fits, roomy.cpuPercent < 100);
    assert.deepEqual(roomy.heldBy, roomy.fits ? [] : ["cpu"]);

    const short = probe("-MaxCpu", "100", "-MinFreeGb", "1024");
    assert.equal(short.fits, false);
    assert.ok(short.heldBy.includes("memory"));
    assert.equal(short.minFreeGb, 1024);

    const busy = probe("-MaxCpu", "1", "-MinFreeGb", "0");
    assert.equal(busy.fits, busy.cpuPercent < 1);
});

// The mend step's decisions (local ADR 0094 §6), from mend-logic.mjs.

const run = (conclusion, status = "COMPLETED") => ({ __typename: "CheckRun", status, conclusion });
const pr = (number, checks, extra = {}) => ({ number, isDraft: false, isCrossRepository: false, author: { is_bot: true, login: "app/dependabot" }, headRefOid: "a68212eb6a1c", statusCheckRollup: checks, ...extra });

test("a check is red on a failed conclusion, pending until it completes, and a status context by its state", () => {
    assert.equal(checkState(run("FAILURE")), "red");
    assert.equal(checkState(run("TIMED_OUT")), "red");
    assert.equal(checkState(run("NEUTRAL")), "green");
    assert.equal(checkState(run("SKIPPED")), "green");
    assert.equal(checkState(run(null, "IN_PROGRESS")), "pending");
    assert.equal(checkState({ __typename: "StatusContext", state: "PENDING" }), "pending");
    assert.equal(checkState({ __typename: "StatusContext", state: "ERROR" }), "red");
});

test("only a bot's settled red pull request on the repository's own branch, no draft, is mended, by number", () => {
    const person = { is_bot: false, login: "JSdotNet" };
    const listed = redBotPullRequests([
        pr(1938, [run("SUCCESS"), run("FAILURE")]),
        pr(1931, [run("FAILURE")], { author: { login: "renovate[bot]" } }),
        pr(1937, [run("FAILURE"), run(null, "IN_PROGRESS")]),
        pr(1936, [run("SUCCESS"), run("NEUTRAL")]),
        pr(1935, [run("FAILURE")], { isDraft: true }),
        pr(1940, [run("FAILURE")], { author: person }),
        pr(1942, [run("FAILURE")], { isCrossRepository: true, author: { login: "someapp[bot]" } }),
    ]);
    assert.deepEqual(listed, [{ number: 1931, head: "a68212e" }, { number: 1938, head: "a68212e" }]);
});

test("a pull request a session watches, a fixer still holds, or two fixers tried gets no fixer", () => {
    const title = fixTitle("JSdotNet/Backlog", 1938);
    assert.equal(title, "CI fix JSdotNet/Backlog#1938");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, []), null);
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: "x", prNumber: 1938, isArchived: false }]), "watched");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: "x", prNumber: 1938, isArchived: true }]), null);
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title, isArchived: false }]), "fixing");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title, isArchived: true }]), null);
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title, isArchived: true }, { title, isArchived: true }]), "gave-up");
});

test("a session watches a pull request only in its own repository; a row that names none still holds it", () => {
    const repository = "JSdotNet/Backlog";
    assert.equal(skipReason(repository, 1938, [{ title: "x", prNumber: 1938, isArchived: false, repository: "other/repo" }]), null, "other/repo#1938 never holds JSdotNet/Backlog#1938");
    assert.equal(skipReason(repository, 1938, [{ name: "x", prNumber: 1938, archived: false, repository: "jsdotnet/backlog" }]), "watched", "the same repository, whatever its case");
    assert.equal(skipReason(repository, 1938, [{ title: "x", prNumber: 1938, isArchived: false }]), "watched", "a row that names no repository still counts");
});

test("the mend reads an open bound row's repository from its cwd, once per folder, and leaves it unknown when the read fails", () => {
    const asked = [];
    const repositoryOf = (cwd) => {
        asked.push(cwd);
        if (cwd === "D:/gone") throw new Error("no such folder");
        return cwd === "D:/a" ? "o/a" : null;
    };
    const rows = withRepositories([
        { title: "1", prNumber: 1, isArchived: false, cwd: "D:/a" },
        { title: "2", prNumber: 2, isArchived: false, cwd: "D:/a" },
        { title: "3", prNumber: 3, isArchived: false, cwd: "D:/b", repository: "kept/one" },
        { title: "4", prNumber: 4, isArchived: true, cwd: "D:/b" },
        { title: "5", isArchived: false, cwd: "D:/b" },
        { title: "6", prNumber: 6, isArchived: false, cwd: "D:/gone" },
        { title: "7", prNumber: 7, isArchived: false, cwd: "D:/c" },
        { title: "8", prNumber: 8, isArchived: false },
    ], repositoryOf);
    assert.deepEqual(rows.map((r) => r.repository ?? null), ["o/a", "o/a", "kept/one", null, null, null, null, null]);
    assert.deepEqual(asked, ["D:/a", "D:/gone", "D:/c"]);
    assert.equal(skipReason("o/b", 1, rows), null, "a desktop session on o/a#1 never holds o/b#1");
    assert.equal(skipReason("o/b", 6, rows), "watched", "a folder that cannot be read still holds");
});

test("an update fixer still open holds a red pull request too, so two sessions never push to its branch", () => {
    const update = updateTitle("JSdotNet/Backlog", 1938);
    assert.equal(update, "Update JSdotNet/Backlog#1938");
    assert.ok(isUpdater(update));
    assert.ok(!isUpdater("Update the devbook"), "an entry titled Update is no fixer");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: update, isArchived: false }]), "fixing");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ name: update, archived: false }]), "fixing", "the port's shape reads the same");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: update, isArchived: true }]), null, "an archived update fixer holds nothing");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: updateTitle("JSdotNet/Backlog", 1939), isArchived: false }]), null, "another pull request's update fixer holds nothing");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ title: update, isArchived: true }, { title: update, isArchived: true }]), null, "update fixers never count toward the CI fixers' two");
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ name: update, prNumber: 1938, archived: false }]), "fixing", "a fixer that records its pull request still reads as fixing");
});

test("a Claude Desktop row is matched by its title, not a linked session's short name", () => {
    const title = fixTitle("JSdotNet/Backlog", 1938);
    assert.equal(skipReason("JSdotNet/Backlog", 1938, [{ name: "ci-fix-backlog", title, isArchived: false }]), "fixing");
});

test("the fixer's brief names only the repository, the number and the commit", () => {
    const brief = fixBrief("JSdotNet/Backlog", 1938, "a68212e");
    assert.match(brief, /JSdotNet\/Backlog#1938/);
    assert.match(brief, /a68212e/);
    assert.match(brief, /never merge/);
    assert.match(brief, /Keep this session's title/);
    assert.match(brief, /Hold this run for the person: it runs at autonomy level `manual`/);
    const draft = brief.indexOf("gh pr ready 1938 --undo -R JSdotNet/Backlog");
    assert.ok(draft > 0 && draft < brief.indexOf("Push the fix"), "a ready pull request merges on green, so it is a draft before the push");
    assert.equal(brief, fixBrief("JSdotNet/Backlog", 1938, "a68212e"));
});

test("red-bot-prs refuses a --sessions argument that names no JSON array file", () => {
    const run = spawnSync(process.execPath, [path.join(ASSETS, "red-bot-prs.mjs"), ".", "--sessions", path.join(os.tmpdir(), "no-such-sessions.json")], { encoding: "utf8" });
    assert.equal(run.status, 2);
    assert.match(run.stderr, /JSON array/);
});
