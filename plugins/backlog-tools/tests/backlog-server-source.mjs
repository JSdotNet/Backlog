// The C# source of the desktop app's `backlog` MCP server, for the tests that hold a skill to it:
// the host project, and every Mcp folder of each module's Adapters project or, where the adapters
// folded into the module (local ADR 0085 §8), of the module project itself — plus, in those
// projects, every use-case file that holds a tool beside its handler (local ADR 0085 §6). The sync
// service's remote MCP endpoint (Backlog.Modules.Sync.Api) is another server and stays out.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export const SRC = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "..", "..", "src");
const HOST = path.join(SRC, "Infrastructure", "Backlog.Infrastructure.Mcp");
const MODULES = path.join(SRC, "Modules");

/** Where a tool or payload was looked for, for a failure message. */
export const WHERE =
  "Backlog.Infrastructure.Mcp, any Mcp folder of a Backlog.Modules.* or Backlog.Modules.*.Adapters project, or a use-case file there that declares [McpServerToolType]";

const folders = (dir) =>
  fs
    .readdirSync(dir, { withFileTypes: true })
    .filter((entry) => entry.isDirectory() && entry.name !== "bin" && entry.name !== "obj")
    .map((entry) => path.join(dir, entry.name));

/** Every Mcp folder at or below `dir`, whichever feature folder holds it. */
const mcpFolders = (dir) => folders(dir).flatMap((folder) => (path.basename(folder) === "Mcp" ? [folder] : mcpFolders(folder)));

// A module's own project (Backlog.Modules.Work) holds its tools once its adapters folded in; an
// .Adapters project holds them until then.
const adapters = folders(MODULES)
  .flatMap(folders)
  .filter((project) => project.endsWith(".Adapters") || path.basename(project).split(".").length === 3);

/** Every C# file at or below `dir`, outside bin and obj. */
const csFiles = (dir) => [
  ...fs
    .readdirSync(dir, { withFileTypes: true })
    .filter((entry) => entry.isFile() && entry.name.endsWith(".cs"))
    .map((entry) => path.join(dir, entry.name)),
  ...folders(dir).flatMap(csFiles),
];

const inMcpFolder = (file) => path.basename(path.dirname(file)) === "Mcp";

/** The text of each C# file the server's tools and payloads are declared in. */
export const sources = [
  ...[HOST, ...adapters.flatMap(mcpFolders)].flatMap((folder) =>
    fs
      .readdirSync(folder)
      .filter((file) => file.endsWith(".cs"))
      .map((file) => fs.readFileSync(path.join(folder, file), "utf8")),
  ),
  // A use-case file holds its tool in its area, not in an Mcp folder.
  ...adapters
    .flatMap(csFiles)
    .filter((file) => !inMcpFolder(file))
    .map((file) => fs.readFileSync(file, "utf8"))
    .filter((source) => /^\s*\[McpServerToolType\]/m.test(source)),
];

/** Where the run surface's tools take their names from: SurfaceTools aliases its constants, name for name. */
const SURFACE = path.join(MODULES, "Sessions", "Backlog.Modules.Sessions.Abstractions", "DeliverySurface.cs");

const constantsIn = (source) => new Map([...source.matchAll(/const string (\w+) = "([a-z_]+)"/g)].map((match) => [match[1], match[2]]));

const surface = constantsIn(fs.readFileSync(SURFACE, "utf8"));

/** The tool names the server has: what each [McpServerTool(Name = …)] resolves to. */
export const tools = new Set(
  sources.flatMap((source) => {
    const own = constantsIn(source);
    return [...source.matchAll(/^\s*\[McpServerTool\(\s*Name = (\w+)/gm)].map(([, constant]) => {
      const name = own.get(constant) ?? surface.get(constant);
      if (!name) throw new Error(`[McpServerTool(Name = ${constant})]: no such constant in its file or in ${SURFACE}`);
      return name;
    });
  }),
);
