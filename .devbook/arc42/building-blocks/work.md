# Work

```meta
c4: [backlog.desktop.work]
code: [src/Modules/Work]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/domain/work/context.md"]
```

The Work component of the desktop app owns tasks and plans: entries, their sub-items
and text, the Tasks pane, and the Roadmap view over planned work. What a task means
and the rules it keeps are the [Work context](../../domain/work/context.md)'s. How a
task reaches another device is Sync's, and a linked pull request's state is read from
Repositories through a port.

## Interfaces

```meta
```

- **The Tasks pane and the Roadmap view:** the `Tasks` and `Roadmap` folders of
  `Backlog.Modules.Work.UI`, which the shell offers.
- **The ports:** `ITaskItems`, `ITaskLookup`, `ITaskFollowUps`, `IRoadmapPlanning` and
  the other interfaces in `Backlog.Modules.Work.Abstractions`. Other contexts and the
  MCP server reach Work through them.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Work.Abstractions` | The ports, which reference only the shared kernel |
| `Backlog.Modules.Work` | The task and plan models and their services |
| `Backlog.Modules.Work.UI` | The Tasks pane and the Roadmap view |

The module holds two aggregates, a task and a plan:

![Code — Work](c4:backlog-desktop-work-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |
| `Infrastructure.Copilot`, `Infrastructure.GitHub` | Project references from the module UI |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the pane and the view |
| `Backlog.Desktop.Composition` | Registers the module |
| `Infrastructure.Sqlite` | Stores tasks and plans |
| `Infrastructure.FileSystem`, `Infrastructure.Sync`, `Infrastructure.SpecManager` | Implement Work's ports over files, the replica and Spec Manager |
| Devbook, Sessions, Brain, Dev PC, GitHub and MCP adapters | Read through the Abstractions ports |
