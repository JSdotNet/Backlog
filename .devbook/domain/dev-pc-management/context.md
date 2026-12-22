# Dev PC Management

```meta
index: root
type: context
c4: [backlog.desktop.devPc]
related: [.devbook/arc42/05-building-block-view.md#desktop-app]
code: [src/Modules/DevPc]
```

Dev PC Management supports multiple development PCs from a single interface:

- register machines;
- wake them remotely;
- start remote desktop sessions;
- monitor tool versions and compliance against the team tool baseline its
  [tool catalog](features.md#copilot-tool-catalog) declares;
- trigger remote updates.

It has no journey: the backlog works without it, an optional area, and an end-to-end run cannot wake or update a real machine, so its requirements are proved below the end-to-end level.

Outside it: which agent ran on a machine, where, and for how long. That is
[Sessions](../sessions/domain.session-log.md#session-log)' question. "Which agent worked
where" is a different question in a different language from "how is this PC
configured", so a Machine holds no session state. What stays here is the machine.

## Use cases

Each read and write the tools pane sends is a use case (local ADR 0085 §6): its request — `ListDevTools`, `ReadDevToolLastRun`, `UpdateDevTool`, `UpdateAllDevTools`, `EnableDevTool`, `DisableDevTool`, `AcknowledgeDevTool`, `AddDevTool`, `RemoveDevTool`, `ImportDevTools`, `CreateDevToolCatalog`, `CreateDevToolCatalogFromMachine`, `RemoveCachedDevToolVersion`, `RemoveStaleDevToolCache`, `SaveDevToolLastRun` — in `Backlog.Modules.DevPc.Contracts`, and its `<UseCase>Handler` at the module's root. A write changes this PC's CLIs and files, which no transaction holds, so it runs in no unit of work and answers what the tools port answered. The pane keeps `IDevToolService` only to redraw on its `Changed` event.

## System tools

```meta
type: feature-flag
key: system-tools
default: on
related: [".devbook/domain/dev-pc-management/features.md#catalog-authoring"]
```

Turning it on offers the tools pane from the app chrome. The pane checks,
updates, enables and disables what the [tool catalog](features.md#copilot-tool-catalog)
says this machine should have:

- Copilot and Claude plugins;
- Claude plugin marketplaces;
- MCP servers;
- the applications and checks the setup guide asks for.

A plugin is installed by its host CLI, Copilot's or Claude's, and a marketplace
before any Claude plugin from it. An MCP server is a .NET tool or a command plus
its registration. An application is a winget package, a VS Code extension, a
command or a manual check. A repository's own technologies and their ratings are
its devbook `tech/` folder, not the catalog.

Create from this machine reads the hosts' own manifests and switches each entry
on or off as its host has it. It takes every Copilot plugin with a source to
install it from, every Claude plugin installed for the user (one entry for a
plugin both hosts have), every Claude marketplace, and every MCP server
registered with Claude or Claude Desktop. It leaves out applications, plugins
installed for one project, and Copilot's own MCP servers. The web harness reads
no host's manifests, so there it writes the empty catalog and says so.

The flag is on by default and marked `DEV`. The settings screen lists it
from the feature catalog in `AppFeatures.cs`, and a person's choice is kept in
`features.json`. The flag is retired when the pane leaves `DEV`.

## Over MCP

This context has no tool group on the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0093 §1, 0085 §2). The tools pane checks the MCP servers the [tool catalog](features.md#copilot-tool-catalog) names for this machine; it publishes no tool of its own.
