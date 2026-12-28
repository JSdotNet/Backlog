# Dev PC Management

```meta
index: root
type: context
c4: [backlog.devPcs.devPc]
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
the last run beside it, so it needs no machine identity.

Outside it:

- Other PCs: wake, remote desktop and remote updates are left out (ADR 0103 §10).
- The Machine and the machine list: [Sessions](../sessions/domain.md#machine-registry)
  keeps them, since session records fill the list (local ADR 0085 §3, amended). "Which agent
  worked where" is a different question in a different language from "how is this PC
  configured", so nothing here holds session state.
- Backlog's own `backlog` MCP registration and its question hooks: Backlog writes them from its
  own Settings (local ADR 0094 §10, amended). Backlog opens Dev PCs through a `devpcs://` link,
  and Dev PCs opens Backlog through `backlog://open`; the two share nothing else.

It has no journey: the backlog works without it, and an end-to-end run cannot install on a real
machine, so its requirements are proved below the end-to-end level.

## Use cases

Each read and write of a tool or the catalog that the Tool list page, the Overview, the Settings page and the start screen send is a use case (local ADR 0085 §6): its request — `ListDevTools`, `ReadDevToolLastRun`, `UpdateDevTool`, `UpdateAllDevTools`, `UpdateDevToolPlugins`, `EnableDevTool`, `DisableDevTool`, `FollowDevToolList`, `AcknowledgeDevTool`, `AddDevTool`, `RemoveDevTool`, `ImportDevTools`, `CreateDevToolCatalog`, `CreateDevToolCatalogFromMachine`, `RemoveCachedDevToolVersion`, `RemoveStaleDevToolCache`, `SaveDevToolLastRun` — in `Backlog.Modules.DevPc.Contracts`, and its `<UseCase>Handler` at the module's root. A write changes this PC's CLIs and files, which no transaction holds, so it runs in no unit of work and answers what the tools port answered. No screen sends `RemoveCachedDevToolVersion`. The Tool list page and the Overview keep `IDevToolService` only to redraw on its `Changed` event. Where the list comes from is saved, and the list read again, through ports of their own.

## Over MCP

Today this context has no tool group on Backlog's [MCP channel](../../architecture/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0093 §1, 0085 §2). Dev PCs checks the MCP servers the [tool catalog](features.md#copilot-tool-catalog) names for this machine.

Dev PCs runs an MCP server of its own while it is open, on its own port and without Backlog (ADR 0103 §6). An AI session can list the entries per kind and per host, read this PC's status and a step's output, and add, change or remove a list entry under the rules the screens follow. Starting an install, an update or a setup step stays a click in the app. Dev PCs registers this server with Claude from its own settings.
