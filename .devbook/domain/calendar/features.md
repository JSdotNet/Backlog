# Features

```meta
type: features
related: [.devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md]
```

## Calendar view

```meta
type: feature
setting: [.devbook/domain/calendar/context.md#calendar-range, .devbook/domain/calendar/context.md#show-tasks, .devbook/domain/calendar/context.md#show-plans, .devbook/domain/calendar/context.md#show-events]
related: [.devbook/domain/calendar/requirements.md#calendar-view, .devbook/domain/work/features.task.md#tasks-on-the-calendar, .devbook/domain/work/domain.md#due-date, .devbook/domain/work/features.plan.md#laying-out-a-plan-whose-tasks-arrived-first, .devbook/design/interaction-guidelines.md#group-shape-says-cardinality, .devbook/domain/events/features.md#events-on-the-calendar, .devbook/design/color-scheme.md#calendar-event-tones, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md, .devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md#6-the-calendar-has-its-own-tab-and-its-stored-names-stay]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_calendar_range_is_remembered_and_a_fresh_shell_reopens_on_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_shell_navigation_file_written_before_the_calendar_module_reopens_the_calendar_on_its_range_and_choices, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests, unit:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarPlansLayerTests, unit:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarEventsLayerTests]
```

The Calendar lays a person's dated work out on a [month or a week](domain.md#range), to
plan around what falls when. It opens in
[one window of its own](requirements.md#requirement-the-calendar-is-a-header-tab-of-its-own)
and draws three [layers](domain.md#calendar-layer), each under its own
[layer choice](domain.md#layer-choice):

- **Tasks**: each task on its due date,
  [whatever the Tasks filter holds](requirements.md#requirement-no-tasks-filter-narrows-the-calendar);
  [pressing one opens it in Tasks](requirements.md#requirement-pressing-a-task-opens-it-in-tasks),
  in the main window.
- **Plans**: each plan's window as
  [a bar across its days](requirements.md#requirement-a-plans-window-is-a-bar-across-its-days).
- **Events**: the decided
  [knowledge events](../events/features.md#events-on-the-calendar) and their key dates.

The week [folds nothing](requirements.md#requirement-a-week-folds-nothing).
Dropping a plan from **Plans without a window** on a day
[starts it there](requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped).
The Calendar [keeps only its range and choices](requirements.md#requirement-the-calendar-keeps-only-its-range-and-choices).

> **Not built yet:** today it is a header tab of the main window.

### Planned hours

```meta
type: sub-feature
related: [.devbook/domain/calendar/requirements.md#planned-hours, .devbook/domain/work/domain.md#planned-hours, .devbook/domain/calendar/features.md#calendar-view, .devbook/domain/work/features.task.md#tasks-on-the-calendar, .devbook/design/interaction-guidelines.md#combobox]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests, unit:dotnet:Backlog.UI.Components.UnitTests.PlannedHoursEditorTests, unit:dotnet:Backlog.UI.Components.UnitTests.CalendarHoursTests, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPanePlannedHoursTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Hours_added_changed_and_removed_on_a_day_go_through_the_port, unit:dotnet:Backlog.Modules.Calendar.UnitTests.FileSystem.TasksCalendarTasksTests]
```

The person sets [Planned Hours](../work/domain.md#planned-hours) aside for a task on a
day, from [the day's **Add hours…**](requirements.md#requirement-hours-are-set-from-a-days-add-hours)
or [a Shift drag](requirements.md#requirement-a-shift-drag-sets-hours-and-leaves-the-due-date),
to see whether the week's work fits:
[each day adds its hours up](requirements.md#requirement-a-day-adds-its-hours-up-against-the-working-day)
against the working day. [The hours move no plan](requirements.md#requirement-planned-hours-move-no-plan).
