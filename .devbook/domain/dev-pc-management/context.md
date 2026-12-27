# Dev PC Management

```meta
index: root
type: context
c4: [backlog.desktop.devPc]
related: [.devbook/architecture/05-building-block-view.md#desktop-app, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
code: [src/Modules/DevPc]
```

Dev PC Management sets up the PC it runs on and keeps it up to date. It is the context of
**Dev PCs**, a second app in this repository beside Backlog
([ADR 0103](../../architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md)), and runs
without Backlog. Inside it:

- the [tool catalog](features.md#copilot-tool-catalog): the plugins, marketplaces, MCP
  servers, applications and scripts a development PC should have, from one tool list with its
  scripts and setup guide under `.tools/` in this repository;
- the [setup run](features.md#setup-run), which installs them in order, with administrator
  steps and across a restart;
- checking, updating, enabling and disabling each tool on this PC;
- [disk space](features.md#disk-space) on this PC, and the worktrees that can go.

The app reads the list from the `main` branch on GitHub, keeps the last copy it read for
offline use, and edits it only in a local checkout a setting names. Its settings live in
`%LOCALAPPDATA%\DevPCs\settings.json`, with the per-PC choices, the herdr account folders and
the last run beside it, so it needs no machine identity. Backlog's own tools
pane keeps its open tab and host filter in that settings file, and its per-PC choices and
last run still sit in the [PC folder](domain.md#pc-folder) beside the tool list. The pane is
[off by default](#system-tools), and leaves once Dev PCs has set up one PC and updated it once.

Outside it:

- Other PCs: wake, remote desktop and remote updates are left out (ADR 0103 §10).
- The Machine and the machine list: [Sessions](../sessions/domain.md#machine-registry)
  keeps them, since session records fill the list (local ADR 0085 §3, amended). "Which agent
  worked where" is a different question in a different language from "how is this PC
  configured", so nothing here holds session state.
- Backlog's own `backlog` MCP registration and its question hooks: Backlog writes them from its
  own Settings (local ADR 0094 §10, amended). Backlog opens Dev PCs through a `devpcs://` link
  and shares nothing else with it.

It has no journey: the backlog works without it, and an end-to-end run cannot install on a real
machine, so its requirements are proved below the end-to-end level.

## Use cases

Each read and write the tools pane sends is a use case (local ADR 0085 §6): its request — `ListDevTools`, `ReadDevToolLastRun`, `UpdateDevTool`, `UpdateAllDevTools`, `EnableDevTool`, `DisableDevTool`, `AcknowledgeDevTool`, `AddDevTool`, `RemoveDevTool`, `ImportDevTools`, `CreateDevToolCatalog`, `CreateDevToolCatalogFromMachine`, `RemoveCachedDevToolVersion`, `RemoveStaleDevToolCache`, `SaveDevToolLastRun` — in `Backlog.Modules.DevPc.Contracts`, and its `<UseCase>Handler` at the module's root. A write changes this PC's CLIs and files, which no transaction holds, so it runs in no unit of work and answers what the tools port answered. The pane keeps `IDevToolService` only to redraw on its `Changed` event.

## System tools

```meta
type: feature-flag
key: system-tools
default: off
related: [".devbook/domain/dev-pc-management/features.md#catalog-authoring", ".devbook/domain/dev-pc-management/requirements.md#requirement-backlog-offers-its-tools-pane-only-once-switched-on"]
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
installed for one project, Copilot's own MCP servers, and Backlog's `backlog`
server, which Backlog registers from its own Settings. The web harness reads
no host's manifests, so there it writes the empty catalog and says so.

The flag is off by default for one release and marked `DEV`. A person switches it
on in Settings › Features, which lists it from the feature catalog in
`AppFeatures.cs`, and the choice is kept in `features.json`. The header's link to
Dev PCs stays, [whatever the switch says](requirements.md#requirement-the-header-links-to-dev-pcs-whatever-the-panes-switch-says).
The pane and its flag leave together, once the condition in local ADR 0103 §9 is met.

## Over MCP

Today this context has no tool group on Backlog's [MCP channel](../../architecture/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0093 §1, 0085 §2). The tools pane checks the MCP servers the [tool catalog](features.md#copilot-tool-catalog) names for this machine.

Dev PCs runs an MCP server of its own while it is open, on its own port and without Backlog (ADR 0103 §6). An AI session can list the entries per kind and per host, read this PC's status and a step's output, and add, change or remove a list entry under the rules the screens follow. Starting an install, an update or a setup step stays a click in the app. Dev PCs registers this server with Claude from its own settings. Not built yet.
