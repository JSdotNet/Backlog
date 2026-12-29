# ADR 0099: The calendar reads layers on its own grid

```meta
date: 2026-12-28
related: [".devbook/architecture/09-architecture-decisions.md", ".devbook/architecture/05-building-block-view.md", ".devbook/architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/architecture/adr/guidelines/0004-solution-structure.md", ".devbook/domain/calendar/context.md", ".devbook/domain/calendar/features.md#calendar-view", ".devbook/domain/calendar/features.md#planned-hours", ".devbook/domain/work/features.task.md#tasks-on-the-calendar", ".devbook/domain/events/features.md#events-on-the-calendar", ".devbook/domain/work/features.plan.md#laying-out-a-plan-whose-tasks-arrived-first", ".devbook/design/interaction-guidelines.md#shell-header"]
c4: [backlog.desktop.calendar]
c4-touches: [backlog.desktop.shell, backlog.desktop.work, backlog.desktop.events]
```

The Calendar is a surface of its own that draws its own grid and owns no data. Tasks, Plans and Events
each reach it as a **layer**, through a port the Calendar owns and an adapter over the source's
published contract. It stores only its view choices, and it opens only in one window of its own.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built: all three layers, the grid
and Show tasks. Not yet built is the decision of 2026-12-28, one window of its own (§5, §6). Today the
Calendar is a view of the main window with a header tab of its own, and a pressed task replaces it with
Tasks. It also pops out into any number of windows. A **local** decision; every bare ADR number below
means the local one.

## Context

```meta
```

This record merges ADR 0055 (the Calendar is a surface of its own that reads layers) and 0056 (the
Calendar owns its grid, and Tasks is one layer).

**The Calendar reads more than tasks.** It began as the filtered tasks laid out by due date, then
drew the roadmap's plans and the decided knowledge events, each through one more Tasks-owned port.
Each port put another context's language in Tasks' published surface, which Tasks only passed
through to the screen. Goals and an external calendar feed are the likely next sources, and they
have nothing to do with tasks.

**A grid owned by Tasks tied the Calendar to Tasks.** While Tasks offered its layer as a part that
drew the grid, a host with no Tasks module had a Calendar surface and no calendar, and the Tasks
filter bar and open task made it read as a third layout of the Tasks pane. The owner expected the
Calendar to stand free of Tasks.

**A module can register a surface.** A `ShellSurface` registered from a module's `.UI` project appears
in the header and opens in a window, with no shell edit (ADR 0098).

## Decision

```meta
```

```mermaid
flowchart LR
    Work["Work: tasks, plans, working week"] -->|"Tasks and Plans layers, adapters"| Calendar["Calendar<br/>grid, layer ports, view choices"]
    Events["Events"] -->|"Events layer, adapter"| Calendar
    Window["Shell: window scope and colours"] -->|"ICalendarWindowScope"| Calendar
    Calendar -->|"surface, one window"| Shell["Desktop shell"]
```

Each arrow runs from the source to what depends on it, as on the
[context map](../05-building-block-view.md). The Calendar references no source module, and no
source references the Calendar.

### 1. The Calendar is a composition that owns no data

```meta
```

The Calendar is a composition, not a context (ADR 0085 §2). It owns its surface, its grid, its
layer ports and its view choices, and no task, plan or event, nor a copy of one: each layer is read
fresh from its source. It stores on this device only the range, **Month | Week**, and the **Show
tasks**, **Show plans** and **Show events** choices. The date shown is never stored.

### 2. Every layer is a port the Calendar owns

```meta
```

The read ports live at the root of `Backlog.Modules.Calendar`, with a change port beside the tasks
and plans ones, and the joins that answer them in the module's `FileSystem/`, over each source's
published contract (local ADR 0085 §8). A layer's write is a command the Calendar publishes, whose
handler sends the source's own published command:

| Layer | Port | With its source | Without it |
| --- | --- | --- | --- |
| Tasks | `ICalendarTaskReads`, `ICalendarTaskChanges`; writes `MoveTaskDue`, `SetDayHours` | `TasksCalendarTasks`, over Work's `ListTasks`, `ITaskStore` and `ITaskChangeNotice`; the writes send `SetTaskDue` and `SetPlannedHours` | `NoCalendarTasks` |
| The hours worked each day | `ICalendarCapacity` | `RoadmapCalendarCapacity`, over Work's working week and days off | — |
| Plans | `ICalendarPlanReads`, `ICalendarPlanChanges`; write `StartShelfPlan` | `RoadmapCalendarPlans`, over Work's roadmap ports; the write sends `ImportPlanItems` | — |
| Events | `ICalendarEventReads` | `EventsCalendarEvents`, over Events' `ListDecidedEvents` | `NoCalendarEvents` |

- **Each read carries `Available`.** A host composed without Tasks or Events answers Off and
  refuses every write. Capacity and Plans are Work's and always composed beside the Calendar.
- **No layer is a part.** No source registers anything for the Calendar; the shared part contract
  ADR 0055 built for the Tasks layer is retired.
- **A write goes back through the source,** which decides whether it is taken: a due date set by a
  drag (Work's `SetTaskDue` command), planned hours set, changed or removed on a day, and a shelf
  plan's window started on a day. An event takes no write.
- **The repository scope and colours are the window's.** The Calendar reads them through
  `ICalendarWindowScope`, which the shell answers per window. The scope is the Calendar window's own
  chips and narrows the Tasks layer, Brain included; the colours mark task chips, hours blocks and plan bars.
- **No cycle.** The Calendar references only contracts, and nothing outside its folder references
  it (ADR 0085 §5).

### 3. The Calendar owns the grid

```meta
```

`CalendarGrid` and the records it draws — tasks, plans, events, lanes, hours and `CalendarRange` —
live in `Backlog.Modules.Calendar.UI`, and `CalendarSurface` renders it from the three layers.
`Backlog.UI.Components` holds no calendar. `PlannedHoursEditor` and its `CalendarHours` helpers stay
shared in `Backlog.UI.Components/Tasks/`, because the task detail panel uses them.

The module is `Backlog.Modules.Calendar` with its `.Contracts` and `.UI` projects
(ADR 0085 §5). The module holds the layer readers and no aggregate.

### 4. The layers and what each draws

```meta
```

The **Tasks layer** draws each task due in the window within the repository scope, a finished task
struck through and never overdue, no archived task, the drag that sets a due date, and the
[planned hours](../../domain/calendar/features.md#planned-hours) against the hours worked that day.
It carries none of the Tasks pane's own state:

| Not on the Calendar | Why |
| --- | --- |
| The Tasks filter bar | It is the Tasks pane's. The scope chips and Show tasks narrow the layer |
| The open task and the shared selection | Pressing a task opens it in Tasks (§5) |
| The tray of undated tasks | It reads the backlog, not the calendar |
| The My Day count | It is Tasks' measure of the day |

**Show tasks** switches tasks and hours together, is on by default, and is offered only while
`ICalendarTaskReads` answers `Available`. With no Tasks module the grid still draws plans and events.
**Show plans** and **Show events** switch their layers and are off by default; Show events is
offered only while the [Events area](../../domain/events/context.md#events-area) is on.

A new source joins as one more layer: a port, an adapter, an Off answer and a choice, with no edit
in another module or the shell.

### 5. Opening a task goes to Tasks

```meta
```

Pressing a task asks the window's `ISurfaceNavigator` (ADR 0098) to show the `tasks` surface with
the `entry` query key set to the task. The task opens in the main window
([ADR 0098 §5](0098-the-desktop-shell-stack-view-switch-and-windows.md#5-a-jump-goes-through-the-navigator-of-its-window)),
and the Calendar stays open beside it.
The Calendar names the surface by its published id and key, and references no Work project.

### 6. The Calendar has its own tab, and its stored names stay

```meta
```

The Calendar is a takeover-group `ShellSurface`, id `calendar`, registered from `Calendar.UI` with one
window and never shown in the main window.
[ADR 0098 §6](0098-the-desktop-shell-stack-view-switch-and-windows.md#6-any-surface-pops-out-as-often-as-asked)
says how that window opens, and the
[shell header](../../design/interaction-guidelines.md#shell-header) where its option stands. The GitHub
check and Ask AI belong to the task list, so the Calendar's window offers neither.

Every stored name in `shell-navigation.json` stays, so nothing migrates:

| Key | Holds |
| --- | --- |
| `lastView: calendar` | An older file's last view; it reads as Tasks (ADR 0098 §4) |
| `calendarRange` | The range, `Month` or `Week` |
| `calendarTasksShown` | Show tasks; an absent key reads as on |
| `calendarPlansShown` | Show plans |
| `calendarEventsShown` | Show events |

### 7. The Calendar's chapters live in `domain/calendar/`

```meta
```

The [Calendar view](../../domain/calendar/features.md#calendar-view) and
[Planned hours](../../domain/calendar/features.md#planned-hours) chapters are the Calendar's. Work
keeps [Tasks on the Calendar](../../domain/work/features.task.md#tasks-on-the-calendar), which
describes the Tasks layer, and a task's Planned Hours stay Work's value object.

## Why

```meta
```

- **A source's language stays with its owner.** Work's published surface names no event, and a
  source needs no change to be drawn.
- **Every layer is built one way.** Port, adapter, Off answer and choice, so a host with any subset
  of modules still draws a calendar.
- **A layer read fresh is never stale.** There is no second truth for a due date or a window to keep
  in sync.
- **The Calendar stays in view while a task is open,** because the two are in different windows.
- **The Tasks pane's state stays in the Tasks pane.** The Calendar reads as its own place, as the
  owner expected.

## Rejected

```meta
```

| Option | Why not |
| --- | --- |
| A Tasks-owned port per source | Every further source puts another context's language in Tasks, for a screen Tasks need not own. |
| A Calendar that keeps copies of what it shows | A second truth for every due date and window, with its own sync. |
| The Tasks layer as a part Tasks offers | Tasks draws the grid, so a host without Tasks has no calendar and the filter bar sits inside it. |
| An empty grid without the part | Tasks still draws the grid whenever it is present, with its filter bar. |
| One filter bar over every layer, or a small Calendar filter by task type | Plans and events carry no task type or status; Show tasks and the scope chips are enough. |
| Keeping the tray through the port | Undated tasks are the backlog's question, not a calendar's. |
| Opening a task in a peek or a pop-out | A peek is a second task panel to keep in step; a pop-out opens a window per press. |
| Keeping the Calendar in the view switch | The switch's options are readings of the same tasks, and the Calendar is not one. |
| A header tab that shows the Calendar in the main window | It replaces the view the person was working in, and a pressed task then replaces the Calendar. |
| Renaming or migrating the keys of the stored choices | A migration that risks resetting a person's choices, for no change they see. |
| The Calendar inside Events, Work or Insights | Each would own a screen that reads the others, the same problem moved. |

## Consequences

```meta
```

- **A filter set on Tasks no longer narrows the Calendar.** The scope chips and Show tasks are what
  is left.
- **An undated task cannot be dragged onto a day.** A due date is set in Tasks.
- **Opening a task changes the main window.** It shows Tasks with that task open, whatever view was
  there.
- **Each layer needs a write path** through its source's contract, such as Work's `SetTaskDue` command.
- **The phone has no Calendar,** and the Board stays a layout of the Tasks pane.
