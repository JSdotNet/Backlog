# Work

```meta
c4: [backlog.desktop.work]
code: [src/Modules/Work]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/domain/work/context.md", ".devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md"]
```

The Work component of the desktop app owns tasks, plans, goals and impediments:
entries, their sub-items and text, the Tasks pane, the Roadmap view over planned work,
and the Goals view with its stand-up and weekly review (local ADR 0075). What a task or
a goal means and the rules it keeps are the [Work context](../../domain/work/context.md)'s.
How a task reaches another device is Sync's, and a pull request's state is read from
Repositories through a port.

## Interfaces

```meta
```

- **The Tasks pane, the Roadmap view and the Goals view:** the `Tasks`, `Roadmap` and
  `Goals` folders of `Backlog.Modules.Work.UI`, which the shell offers. The weekly review
  is the `Goals/WeeklyReview` folder.
- **The ports:** `ITaskItems`, `ITaskLookup`, `ITaskFollowUps`, `IRoadmapPlanning`,
  `IGoals`, `IImpediments`, `IStandUp` and the other interfaces in
  `Backlog.Modules.Work.Abstractions`. Other contexts and the MCP server reach Work
  through them. `IGoalPullRequestReader` is the goals port an adapter answers from
  Repositories' contract.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Work.Abstractions` | The ports, which reference only the shared kernel |
| `Backlog.Modules.Work` | The task, plan, goal and impediment models and their services |
| `Backlog.Modules.Work.UI` | The Tasks pane, the Roadmap view, the Goals view and the weekly review |
| `Backlog.Modules.Work.Adapters` | Under `Goals/`, the goals' SQLite store, MCP tools, iteration settings and pull request reader |

The module holds four aggregates, a task, a plan, a goal and an impediment:

![Code — Work](c4:backlog-desktop-work-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |
| `Infrastructure.Copilot`, `Infrastructure.GitHub` | Project references from the module UI |
| Repositories | `IGoalPullRequestReader`, answered by the adapter in `Backlog.Modules.Work.Adapters/Goals/` |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the panes and the views |
| `Backlog.Desktop.Composition` | Registers the module and its adapters |
| `Infrastructure.Sqlite` | Stores tasks and plans |
| `Infrastructure.FileSystem`, `Backlog.Modules.Sync.Adapters`, `Infrastructure.SpecManager` | Implement Work's ports over files, the replica and Spec Manager |
| Devbook, Sessions, Brain, Dev PC, GitHub and MCP adapters | Read through the Abstractions ports |
