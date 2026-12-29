# Dev PC Management

```meta
index: root
type: context
c4: [backlog.devPcs.devPc]
related: [.devbook/architecture/05-building-block-view.md#desktop-app, .devbook/architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md]
code: [src/Modules/DevPc]
```

Dev PC Management sets up the PC it runs on and keeps it up to date. It is the context of
**Dev PCs**, one window in Backlog that a button in the header opens
([ADR 0103](../../architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md)).

> **Not built yet:** today Dev PCs is a second app beside Backlog and runs without it. Each opens
> the other through a link, and they share nothing else.

Inside it:

- the [tool catalog](features.md#copilot-tool-catalog): the plugins, marketplaces, MCP
  servers, applications and scripts a development PC should have, from one tool list with its
  scripts and setup guide under `.tools/` in this repository;
- the [setup run](features.md#setup-run), which installs them in order, with administrator
  steps and across a restart;
- checking, updating, enabling and disabling each tool on this PC;
- [disk space](features.md#disk-space) on this PC, and the worktrees that can go.

Dev PCs reads the list from the `main` branch on GitHub, keeps the last copy it read for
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
  own Settings (local ADR 0094 §10, amended).

It has no journey: the backlog works without it, and an end-to-end run cannot install on a real
machine, so its requirements are proved below the end-to-end level.

## Use cases

Each read and write of a tool or the catalog that the Tool list page, the Overview, the Settings page and the start screen send is a use case (local ADR 0085 §6): its request — `ListDevTools`, `ReadDevToolLastRun`, `UpdateDevTool`, `UpdateAllDevTools`, `UpdateDevToolPlugins`, `EnableDevTool`, `DisableDevTool`, `FollowDevToolList`, `AcknowledgeDevTool`, `AddDevTool`, `RemoveDevTool`, `ImportDevTools`, `CreateDevToolCatalog`, `CreateDevToolCatalogFromMachine`, `RemoveCachedDevToolVersion`, `RemoveStaleDevToolCache`, `SaveDevToolLastRun` — in `Backlog.Modules.DevPc.Contracts`, and its `<UseCase>Handler` at the module's root. A write changes this PC's CLIs and files, which no transaction holds, so it runs in no unit of work and answers what the tools port answered. No screen sends `RemoveCachedDevToolVersion`. The Tool list page and the Overview keep `IDevToolService` only to redraw on its `Changed` event. Where the list comes from is saved, and the list read again, through ports of their own.

## Over MCP

An AI session works with the tool list through six tools, a group on Backlog's [MCP channel](../../architecture/05-building-block-view.md#mcp-channel). Three read: the entries per kind and per host, this PC's status, and a step's output. Three add, change or remove an entry. [ADR 0103 §6](../../architecture/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md#6-its-tools-on-backlogs-mcp-server) names them with their scopes.

An edit follows the rules the screens follow. Starting an install, an update or a setup step stays a click in the window. [ADR 0093 §11](../../architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#11-scopes-decide-who-may-call-a-tool-that-is-switched-on) says which agents hold each scope.

> **Not built yet:** today this context has no group on Backlog's server. Dev PCs runs an MCP server of its own while it is open, on its own port, and registers it with Claude from its own settings.
