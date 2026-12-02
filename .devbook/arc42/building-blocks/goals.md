# Goals

```meta
c4: [backlog.desktop.goals]
code: [src/Modules/Goals]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/domain/goals/context.md"]
```

The Goals component of the desktop app owns goals and impediments, the stand-up, and
the weekly review. What a goal means is the
[Goals context](../../domain/goals/context.md)'s. A goal's tasks are read from Work,
and its pull requests from Repositories, each through a port.

## Interfaces

```meta
```

- **The Goals view and the weekly review:** the `Goals` and `WeeklyReview` folders of
  `Backlog.Modules.Goals.UI`.
- **The ports:** `IGoals`, `IImpediments`, `IStandUp` and the other interfaces in
  `Backlog.Modules.Goals.Abstractions`. `IGoalsTaskSource` and `IGoalPullRequestReader`
  are the two an adapter outside the module answers.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Goals.Abstractions` | The ports, which reference only the shared kernel |
| `Backlog.Modules.Goals` | The goal and impediment models and their services |
| `Backlog.Modules.Goals.UI` | The Goals view and the weekly review |

The module holds two aggregates, a goal and an impediment:

![Code — Goals](c4:backlog-desktop-goals-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the view |
| `Backlog.Desktop.Composition` | Registers the module |
| `Infrastructure.Sqlite` | Stores goals and impediments |
| `Infrastructure.FileSystem` | Implements `IGoalsTaskSource` and `IGoalPullRequestReader` |
| `Infrastructure.Sync`, `Infrastructure.Mcp` | Replicate and read through the Abstractions ports |
