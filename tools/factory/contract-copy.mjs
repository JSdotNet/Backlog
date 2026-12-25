// Copies devbook's factory contract - the schema, the default lanes, the conformance and walk
// vectors - out of an installed delivery plugin, and pins the release and each file's SHA-256 in
// Contract/release.json. FactoryContractPinTests holds the copies to that file and its release to
// the delivery version .devbook/config.json stamps, so a delivery update fails there until this runs.
//
//   node tools/factory/contract-copy.mjs [--from <delivery plugin folder>]           copy and pin
//   node tools/factory/contract-copy.mjs [--from <delivery plugin folder>] --check   write nothing; exit 1 on a difference
//
// Without --from it reads the stamped version from Claude Code's plugin cache.

import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

const CONTRACT = "src/Modules/Factory/Backlog.Modules.Factory/Contract";
const PIN = `${CONTRACT}/release.json`;

/** Each folder under the plugin's `resources/` that is copied whole, and where it lands. */
const FOLDERS = {
    "factory/conformance": "tests/Fixtures/factory-conformance",
    "factory/walks": "tests/Fixtures/factory-walks",
};
const FILES = {
    "factory.schema.json": `${CONTRACT}/factory.schema.json`,
    "factory/lanes.json": `${CONTRACT}/lanes.json`,
};

const json = (file) => JSON.parse(readFileSync(file, "utf8"));
const vectors = (folder) => (existsSync(folder) ? readdirSync(folder).filter((name) => name.endsWith(".json")).sort() : []);

/** A file as git holds it: a plugin cache checked out on Windows can carry CRLF. */
const text = (file) => readFileSync(file, "utf8").replaceAll("\r\n", "\n");

/** The release at `plugin`: its version, and every copied file's text by its path in this repository. */
function readRelease(plugin) {
    const resources = path.join(plugin, "resources");
    const files = {};
    for (const [from, to] of Object.entries(FILES)) files[to] = text(path.join(resources, from));
    for (const [from, to] of Object.entries(FOLDERS)) {
        const names = vectors(path.join(resources, from));
        if (names.length === 0) throw new Error(`${path.join(resources, from)} holds no vectors`);
        for (const name of names) files[`${to}/${name}`] = text(path.join(resources, from, name));
    }
    return { version: json(path.join(plugin, ".claude-plugin", "plugin.json")).version, files };
}

/** The pin file's text for a release. */
function pinOf({ version, files }) {
    const hashes = Object.fromEntries(
        Object.keys(files).sort().map((file) => [file, createHash("sha256").update(files[file], "utf8").digest("hex")]),
    );
    return `${JSON.stringify({ source: "JSdotNet/devbook:plugins/delivery/resources", release: version, files: hashes }, null, 2)}\n`;
}

/** The paths where `root` differs from the release: `{ path, state }`, state `missing`, `differs` or `extra`. */
function compare(root, release) {
    const expected = { ...release.files, [PIN]: pinOf(release) };
    const found = [];
    for (const [file, content] of Object.entries(expected)) {
        const at = path.join(root, file);
        if (!existsSync(at)) found.push({ path: file, state: "missing" });
        else if (readFileSync(at, "utf8") !== content) found.push({ path: file, state: "differs" });
    }
    for (const folder of Object.values(FOLDERS)) {
        for (const name of vectors(path.join(root, folder))) {
            if (!(`${folder}/${name}` in expected)) found.push({ path: `${folder}/${name}`, state: "extra" });
        }
    }
    return found;
}

/** Bring `root` level with the release; a vector the release no longer has is removed. */
function copy(root, release) {
    const expected = { ...release.files, [PIN]: pinOf(release) };
    const changed = compare(root, release);
    for (const { path: file, state } of changed) {
        const at = path.join(root, file);
        if (state === "extra") {
            rmSync(at);
        } else {
            mkdirSync(path.dirname(at), { recursive: true });
            writeFileSync(at, expected[file]);
        }
    }
    return changed;
}

function main(args) {
    const from = args[0] === "--from" ? args.splice(0, 2)[1] : undefined;
    const check = args[0] === "--check" && args.shift() !== undefined;
    if (args.length > 0 || from?.startsWith("--") || (process.argv[2] === "--from" && !from)) {
        console.error("usage: node tools/factory/contract-copy.mjs [--from <delivery plugin folder>] [--check]");
        return 2;
    }

    const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "..");
    const stamped = json(path.join(root, ".devbook", "config.json")).components.delivery.pluginVersion;
    const plugin = from
        ? path.resolve(from)
        : path.join(homedir(), ".claude", "plugins", "cache", "jsdotnet-devbook", "delivery", stamped);

    if (!existsSync(path.join(plugin, ".claude-plugin", "plugin.json"))) {
        console.error(`no delivery plugin at ${plugin}: install delivery ${stamped}, or name its folder with --from`);
        return 1;
    }

    const release = readRelease(plugin);
    if (release.version !== stamped) {
        console.error(`${plugin} is delivery ${release.version}; .devbook/config.json stamps ${stamped}`);
        return 1;
    }

    const found = check ? compare(root, release) : copy(root, release);
    for (const { path: file, state } of found) console.log(`${state}: ${file}`);
    console.log(found.length === 0 ? `level with delivery ${release.version}` : `${found.length} ${check ? "differ from" : "brought level with"} delivery ${release.version}`);
    return check && found.length > 0 ? 1 : 0;
}

process.exitCode = main(process.argv.slice(2));
