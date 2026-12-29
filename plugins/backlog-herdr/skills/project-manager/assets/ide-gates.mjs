// herdr-ide's side of a tick: its gates.mjs, the only way a project manager decides a gate herdr-ide
// holds and where it reads what the person set on herdr's Factory tab (herdr-ide's ADR 0008), and the
// files under herdr's app home beside it. This reads them and never writes one: gates.mjs does.
//
// The script is the installed herdr-ide's, named by installed_plugins.json in the session's Claude
// folder.

import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import { appHomeFrom } from "../../execute-plan/assets/agent-settings.mjs";

const SCRIPT = "skills/project-manager/assets/gates.mjs";
// It reads GitHub and git several times over; under the ten minutes a session's shell call may take.
const CALL_TIMEOUT_MS = 300_000;

const json = (file) => {
    try {
        return JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, ""));
    } catch {
        return null;
    }
};
const backlogFolder = (env) => path.join(appHomeFrom(env, os.homedir()), "backlog");

// The installed herdr-ide's gates.mjs, or null: none installed, or one from before the script.
export function gatesScript(env = process.env) {
    const folder = env.CLAUDE_CONFIG_DIR || path.join(os.homedir(), ".claude");
    const plugins = json(path.join(folder, "plugins", "installed_plugins.json"))?.plugins ?? {};
    return Object.entries(plugins)
        .filter(([id, installs]) => id.startsWith("herdr-ide@") && Array.isArray(installs))
        .flatMap(([, installs]) => installs)
        .filter((install) => install?.installPath)
        .map((install) => path.join(install.installPath, SCRIPT))
        .find((script) => fs.existsSync(script)) ?? null;
}

// One command of the script through `run`: its JSON, or a thrown reason, its own refusal included.
export function askGates(run, script, args) {
    const answer = run(process.execPath, [script, ...args], CALL_TIMEOUT_MS);
    if (answer.status !== 0) throw new Error(answer.stderr.trim() || `herdr-ide's gates.mjs ${args[0]} failed (${answer.status}).`);
    return JSON.parse(answer.stdout);
}

// Who the person chose for Personal Validation, `person` or `manager`, or null while they chose
// nothing: gates.mjs answers the default as `person` too, and only the file tells the two apart.
export function chosenValidation(repository, env = process.env) {
    const repositories = json(path.join(backlogFolder(env), "project-managers.json"))?.repositories ?? {};
    const key = Object.keys(repositories).find((name) => name.trim().toLowerCase() === repository.toLowerCase());
    return repositories[key]?.validation ?? null;
}

// The run herdr-ide's sequencer keeps, standing at a gate of `repository`. gates.mjs takes any run, so
// another repository's is refused here.
export function heldRun(repository, runId, env = process.env) {
    if (!/^[A-Za-z0-9][\w-]{0,99}$/.test(String(runId ?? ""))) throw new Error(`${runId} is no run id.`);
    const held = json(path.join(backlogFolder(env), "project-manager", "runs", `${runId}.json`));
    if (!held?.gate) throw new Error(`herdr-ide holds no gate of a run ${runId}.`);
    if (String(held.repository ?? "").toLowerCase() !== repository.toLowerCase()) throw new Error(`Run ${runId} is not ${repository}'s.`);
    return held;
}
