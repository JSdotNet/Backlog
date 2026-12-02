# Devbook

```meta
c4: [backlog.desktop.devbook]
code: [src/Modules/Devbook/Backlog.Modules.Devbook.Adapters, src/Modules/Devbook/Backlog.Modules.Devbook.Abstractions]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/adr/0015-devbook-database-lives-in-app-storage-and-the-app-builds-it.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md", ".devbook/domain/devbook/features.md#c4-zoom-navigation"]
```

The Devbook component of the desktop app reads a repository's devbook folders,
from a clone or a branch snapshot, and draws their chapters in the Devbook pane. It
owns the devbook database the app builds in its own storage (local ADR 0015) and
the C4 zoom surface over `workspace.dsl` (local ADR 0046). Where the folders are on
disk is answered by its own `DevbookFolderSource`, over clones and branch
snapshots. A record's workflow state lives in Backlog's subject store (local ADR 0044). Chapter 05's
[Desktop App](../05-building-block-view.md#desktop-app) section describes the
database tables and the Brain's use of the same builder.

## Interfaces

```meta
```

- **The Devbook pane:** `DevbookPane`, which the shell offers. Its architecture
  section is always the C4 zoom surface.
- **The pane mode:** `IDevbookPaneMode` in `Backlog.Modules.Devbook.Contracts.UI`,
  the one extension point the Brain's screens conform to. The viewer they read a
  note with is the shared `DevbookMarkdownView` in `Backlog.UI.Components`.
- **The ports:** `IDevbookFolderSource`, `IDevbookSubjectStateStore` and the other
  interfaces in `Backlog.Modules.Devbook.Abstractions`, with the switch keys in
  `DevbookFeatures`.
- **The database:** `DevbookDatabaseBuilder` and `DevbookDatabaseRefresher` in
  `Backlog.Modules.Devbook.Adapters`, and the read-only `DevbookDatabase`, with
  `IDevbookDatabaseRefresher`, in `Backlog.Modules.Devbook.Contracts.Database`.
- **The Code level:** `CSharpCodeReader` in the adapters' `Roslyn/`, which reads the C#
  types under a building block's `code` folders.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Devbook.Abstractions` | The ports, and the reading rules the builder and the pane share |
| `Backlog.Modules.Devbook.UI` | The pane and its panels, the C4 surface among them |
| `Backlog.Modules.Devbook.Contracts.UI` | What the pane publishes to a mode from another context: `IDevbookPaneMode`, the atlas and Lobes, the scope, and the chapter content, editor and parser (local ADR 0073 §9) |
| `Backlog.Modules.Devbook` | The chapter format, its parser and the write guard, and the remark rules (local ADR 0074 §3) |
| `Backlog.Modules.Devbook.Adapters` | The database builder and refresher, search, the folder and scenario readers, the C# code reader, the remark store's notification decorator and the devbook MCP tool groups (local ADR 0074 §2) |
| `Backlog.Modules.Devbook.Contracts.Database` | The devbook database's reader published to other contexts: `DevbookDatabase`, `DevbookDatabaseLocation`, the row records and `IDevbookDatabaseRefresher` |

`code` names `Backlog.Modules.Devbook.Adapters` and `Backlog.Modules.Devbook.Abstractions`,
so the Code level of this component lists those two projects' types, and the generated
component reads its description from the first project's `<Description>`. The
Abstractions project holds the block's two aggregates, a reading note and a record's
workflow state:

![Code — Devbook](c4:backlog-desktop-devbook-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| UI Components | Project reference; the C4 diagrams, zoom explorer and Code view are drawn there |
| `Infrastructure.Copilot`, `Infrastructure.GitHub` | Project references from the module UI |
| Work and Notifications abstractions | Project references from `Backlog.Modules.Devbook.Adapters` |
| `Infrastructure.FileSystem`, `Infrastructure.Mcp` | Project references from `Backlog.Modules.Devbook.Adapters` |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the pane |
| `Backlog.Desktop.Composition` | Registers the adapters in `AddDevbookAdapters` |
| Brain, `Modules.Brain.Adapters` and `Modules.Brain.UI` | Read the Brain's database through `Devbook.Contracts.Database` and reuse the panels through `Devbook.Contracts.UI` |
| `Modules.Work.Adapters` | Reads the devbook database through `Devbook.Contracts.Database` |
