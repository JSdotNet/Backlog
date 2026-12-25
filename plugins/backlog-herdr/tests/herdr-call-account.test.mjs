// herdr-call.mjs' `account` command run as the orchestrator runs it — a process over a scratch app
// home — answering the Claude folder its check-in names (local ADR 0094 §13).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { test } from "node:test";
import { fileURLToPath } from "node:url";

const CALL = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "skills", "orchestrator", "assets", "herdr-call.mjs");
const WORK = { id: "work", name: "Work", configDir: "D:/claude/work" };

function accountFolder(settings) {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), "herdr-call-account-"));
    try {
        const appHome = path.join(root, "app");
        fs.mkdirSync(path.join(appHome, "backlog"), { recursive: true });
        if (settings) fs.writeFileSync(path.join(appHome, "backlog", "agent-settings.json"), JSON.stringify(settings));
        const result = spawnSync(process.execPath, [CALL, "account"], { encoding: "utf8", env: { ...process.env, HERDR_APP_HOME: appHome, HOME: root, USERPROFILE: root } });
        assert.equal(result.status, 0, result.stderr);
        return { folder: JSON.parse(result.stdout).accountFolder, home: path.join(root, ".claude") };
    } finally {
        fs.rmSync(root, { recursive: true, force: true });
    }
}

test("account answers the entry sessions' account folder", () => {
    assert.equal(accountFolder({ version: 1, accounts: [WORK], entries: { account: "work" } }).folder, WORK.configDir);
});

test("account answers ~/.claude when the entry sessions run on Default, chosen or not", () => {
    for (const settings of [{ entries: { account: "default" } }, {}, { agents: { account: "work" } }]) {
        const { folder, home } = accountFolder({ version: 1, accounts: [WORK], ...settings });
        assert.equal(folder, home);
    }
});

test("account answers null when no account is configured, so the session's own counts", () => {
    assert.equal(accountFolder(null).folder, null);
});
