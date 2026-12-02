# Features

```meta
type: features
related: [.devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md, .devbook/arc42/adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md]
```

## Calendar view

```meta
type: feature
setting: [.devbook/domain/calendar/context.md#calendar-range, .devbook/domain/calendar/context.md#show-tasks, .devbook/domain/calendar/context.md#show-plans, .devbook/domain/calendar/context.md#show-events]
related: [.devbook/domain/calendar/requirements.md#calendar-view, .devbook/domain/work/features.md#tasks-on-the-calendar, .devbook/domain/work/domain.md#due-date, .devbook/domain/work/features.md#laying-out-a-plan-whose-tasks-arrived-first, .devbook/design/interaction-guidelines.md#group-shape-says-cardinality, .devbook/domain/events/features.md#events-on-the-calendar, .devbook/design/color-scheme.md#calendar-event-tones, .devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md, .devbook/arc42/adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md#7-the-calendar-gets-a-header-tab-of-its-own]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.The_calendar_range_is_remembered_and_a_fresh_shell_reopens_on_it, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridEventsTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.HomeWorkspaceSurfaceTests.A_shell_navigation_file_written_before_the_calendar_module_reopens_the_calendar_on_its_range_and_choices, unit:dotnet:Backlog.Desktop.UI.UnitTests.ShellCalendarViewPreferencesTests, unit:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarPlansLayerTests, unit:dotnet:Backlog.Modules.Calendar.UnitTests.CalendarEventsLayerTests]
```

The Calendar lays its [layers](domain.md#calendar-layer) out on a month or a week, on a
grid of its own. It has [a header tab of its own](requirements.md#requirement-the-calendar-is-a-header-tab-of-its-own)
(local ADR 0056 §7), without the GitHub check or the Tasks area of Ask AI, because no
task list is on screen. Each layer is drawn while its
[layer choice](domain.md#layer-choice) is on.

The [Tasks layer](../work/features.md#tasks-on-the-calendar) lays each task with a due
date out on that date, and [no Tasks filter narrows it](requirements.md#requirement-no-tasks-filter-narrows-the-calendar).
A **Show tasks** choice beside the month's name
[turns the tasks and their hours off](requirements.md#requirement-tasks-are-drawn-while-show-tasks-is-ticked), and
[pressing a task opens it in Tasks](requirements.md#requirement-pressing-a-task-opens-it-in-tasks).
[A host with no Tasks still draws plans and events](requirements.md#requirement-plans-and-events-are-drawn-without-tasks).

A **Month | Week** choice beside the month's name picks the
[range](domain.md#range), [one of the two always, remembered on this device](requirements.md#requirement-the-range-is-a-month-or-a-week-and-is-remembered).
The month runs Monday to Sunday in whole weeks, so its first
and last rows reach into the neighbouring months. Those days are dimmed, and weekends
are shaded. Today is marked.

The week shows its seven days as tall columns and [folds nothing](requirements.md#requirement-a-week-folds-nothing);
no day is dimmed. The reader picked the week, so a day of
the neighbouring month is part of it. The layers, the [planned hours](#planned-hours)
and the drags work as on the month. Previous and next step a week at a time. The
heading names the week's days, such as "5 – 11 October 2026".

- Switching to the week [opens where the month is](requirements.md#requirement-the-week-opens-where-the-month-is).
- Switching back [shows the month holding the week's Thursday](requirements.md#requirement-back-to-the-month-holding-the-weeks-thursday),
  so a week across two months lands in the month that holds most of its days.

The roadmap's plans are the Plans layer. A **Show plans** choice beside the month's
name [turns them on](requirements.md#requirement-plans-are-drawn-only-while-show-plans-is-ticked).

- Each planned item's window is [a bar across the days it spans](requirements.md#requirement-a-plans-window-is-a-bar-across-its-days),
  under the day numbers and above the tasks.
- Plans that overlap in a week each take a row of their own. A bar carried on
  from the week before opens with "…".
- A bar wears its repository's colour while repository colours are showing, as on
  the roadmap. It wears a neutral grey while they are not.
- A milestone is a filled diamond on its date.

The decided [knowledge events](../events/domain.md#knowledge-event) are the Events
layer ([Events on the Calendar](../events/features.md#events-on-the-calendar)). A
**Show events** choice after Show plans turns them on. It is offered only while the
[Events area](../events/context.md#events-area) is on, is off by default, and is
remembered on this device apart from Show plans.

- A Considering, Going, Attended or Harvested event is a bar across its days, cut at every
  week as a plan's is. Events take rows of their own above the plans.
- A bar says the event's title, state and place. It is filled while Going, Attended or
  Harvested, and has a dashed outline while Considering.
- An event with a start and no end takes its start day. An event with no start has no bar.
- Each [key date](../events/domain.md#key-date) of a decided event is a hollow diamond on its
  date, named by its label, whether or not the event has a bar.
- A bar takes no drag.

Beside the calendar, **Plans without a window** lists the plans
waiting on the roadmap's
[shelf](../work/features.md#laying-out-a-plan-whose-tasks-arrived-first).
Dropping one on a day [starts its window there](requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped). The roadmap, never the Calendar,
works out where it ends from its points and the pace, as it places any plan.

The drop is a pointer gesture. The keyboard ways are on the
roadmap: its shelf's **Plan it** places the plan from today, and its item editor
moves the window to any day.

The Calendar reads its layers and
[keeps only its range and layer choices](requirements.md#requirement-the-calendar-keeps-only-its-range-and-choices):
it starts a shelf plan through the roadmap, and sets due dates and hours through Tasks.

### Planned hours

```meta
type: sub-feature
related: [.devbook/domain/calendar/requirements.md#planned-hours, .devbook/domain/work/domain.md#planned-hours, .devbook/domain/calendar/features.md#calendar-view, .devbook/domain/work/features.md#tasks-on-the-calendar, .devbook/domain/work/features.md, .devbook/design/interaction-guidelines.md#combobox]
tests: [unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarGridHoursTests, unit:dotnet:Backlog.UI.Components.UnitTests.PlannedHoursEditorTests, unit:dotnet:Backlog.UI.Components.UnitTests.CalendarHoursTests, unit:dotnet:Backlog.Modules.Work.UI.UnitTests.TasksPanePlannedHoursTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.CalendarSurfaceTests.Hours_added_changed_and_removed_on_a_day_go_through_the_port, unit:dotnet:Backlog.Modules.Calendar.Adapters.UnitTests.FileSystem.TasksCalendarTasksTests]
```

The person can set [Planned Hours](../work/domain.md#planned-hours) aside for a task
on a day of the [Calendar](#calendar-view). They are part of the Tasks layer, and every
change goes through Tasks. A day shows each such task as a chip of its own with the
figure, such as "Refactor sync · 3h", apart from the due-date chips. The day
[adds its hours up against the working day](requirements.md#requirement-a-day-adds-its-hours-up-against-the-working-day).

Hours are set from [a day's **Add hours…**](requirements.md#requirement-hours-are-set-from-a-days-add-hours),
or by [dragging a task onto another day with Shift held](requirements.md#requirement-a-shift-drag-sets-hours-and-leaves-the-due-date).

Pressing a task's hours on a day changes or removes them. In Tasks, the open task's
**Planned hours** lists every day it has hours on, to change, remove or add one.
The hours follow the repository scope and colours like the task chips, and Show tasks
turns them off with the tasks.

The figure is typed, or taken from suggestions: half an hour, and
1, 2, 3, 4, 6 and 8 hours. A typed figure is rounded to the quarter hour, and
[a figure that cannot be planned is refused with why](requirements.md#requirement-a-figure-that-cannot-be-planned-is-refused-with-why).

In Tasks, in the open task's **Planned hours**, a refused figure goes back to the
figure that stood. Taking a suggestion for a day there changes that day at once.
A typed figure is kept on Enter or when the field is left. On the line that adds
a day, a suggestion only fills in the figure, and **Add hours** adds the day and
the figure together.

When the day's hours editor closes, the keyboard focus goes back to what opened
it: the task's hours on the day, or the day's **Add hours…**. After the hours are removed, the
focus goes to **Add hours…**.

The roadmap never reads planned hours. A plan's window and pace come from points and finished work, so setting hours aside moves no bar on
the roadmap or the Calendar.
