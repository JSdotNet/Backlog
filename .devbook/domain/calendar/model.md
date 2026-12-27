# Model

```meta
type: model
related: [.devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md, .devbook/domain/calendar/domain.md#calendar-layer, .devbook/domain/calendar/domain.md#layer-choice, .devbook/domain/calendar/domain.md#range]
```

> Structural view of what the Calendar holds and reads. It owns no aggregate, so the
> diagram draws its [layers](domain.md#calendar-layer), its [range](domain.md#range) and
> [layer choices](domain.md#layer-choice), and the ports each source answers.
> [`domain.md`](domain.md) says what each word means.

## Model diagram

```mermaid
classDiagram
    class Calendar {
        <<surface>>
        Range range
        LayerChoice choices
    }
    class Range {
        <<enumeration>>
        Month
        Week
    }
    class LayerChoice {
        <<value object>>
        bool ShowTasks
        bool ShowPlans
        bool ShowEvents
    }
    class CalendarLayer {
        <<abstract>>
    }
    class TasksLayer {
        <<ICalendarTasksLayer>>
        bool Offered
        bool Available
        CalendarTasksDto Tasks
        SetDueDateAsync(task, day)
        SetPlannedHoursAsync(task, day, hours)
    }
    class PlansLayer {
        <<ICalendarPlansLayer>>
        bool Offered
        bool Available
        CalendarPlansDto Plans
        StartAsync(tag, start)
    }
    class EventsLayer {
        <<ICalendarEventsLayer>>
        bool Offered
        bool Available
        CalendarEventsDto Events
    }
    class ICalendarTaskReads {
        <<read port>>
        ReadAsync(window) CalendarTasksDto
    }
    class TaskWrites {
        <<commands>>
        MoveTaskDue(task, day) refusal
        SetDayHours(task, day, hours) refusal
    }
    class ICalendarPlanReads {
        <<read port>>
        ReadAsync(today) CalendarPlansDto
    }
    class StartShelfPlan {
        <<command>>
        StartShelfPlan(tag, start) refusal
    }
    class ICalendarCapacity {
        <<port>>
        HoursOn(day) decimal
    }
    class ICalendarEventReads {
        <<read port>>
        ReadAsync() CalendarEventsDto
    }
    class CalendarTasksDto {
        <<DTO>>
        CalendarTaskDto[] Tasks
        CalendarHoursBlockDto[] Hours
        bool Available
    }
    class CalendarPlansDto {
        <<DTO>>
        CalendarPlanWindowDto[] Windows
        CalendarMilestoneDto[] Milestones
        CalendarShelfPlanDto[] Shelf
        bool Available
    }
    class CalendarEventsDto {
        <<DTO>>
        CalendarEventDto[] Events
        CalendarKeyDateDto[] KeyDates
        bool Available
    }
    class Tasks {
        <<context>>
    }
    class Plans {
        <<context>>
    }
    class Events {
        <<context>>
    }

    Calendar --> Range : shows
    Calendar --> LayerChoice : remembers
    Calendar "1" --> "3" CalendarLayer : lays out
    CalendarLayer <|-- TasksLayer
    CalendarLayer <|-- PlansLayer
    CalendarLayer <|-- EventsLayer
    LayerChoice ..> TasksLayer : Show tasks
    LayerChoice ..> PlansLayer : Show plans
    LayerChoice ..> EventsLayer : Show events
    TasksLayer --> ICalendarTaskReads : reads
    TasksLayer --> TaskWrites : sets a due date and hours
    TasksLayer --> CalendarTasksDto : holds
    PlansLayer --> ICalendarPlanReads : reads
    PlansLayer --> StartShelfPlan : starts a shelf plan
    PlansLayer --> CalendarPlansDto : holds
    EventsLayer --> ICalendarEventReads : reads
    EventsLayer --> CalendarEventsDto : holds
    Calendar --> ICalendarCapacity : reads a day's working hours
    ICalendarTaskReads ..> Tasks : answered over
    TaskWrites ..> Tasks : sends its commands
    ICalendarPlanReads ..> Plans : answered over
    StartShelfPlan ..> Plans : sends ImportPlanItems
    ICalendarCapacity ..> Plans : answered over
    ICalendarEventReads ..> Events : answered over
```

## Relationship notes

- The Calendar stores only its range and its layer choices, on this device
  (`ICalendarViewPreferences`, kept in `shell-navigation.json`). Every other box is
  read fresh from its source; a layer's DTO is a copy, never kept.
- A due date and planned
  hours go through the Calendar's `MoveTaskDue` and `SetDayHours` ([ADR 0099 §2](../../architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md#2-every-layer-is-a-port-the-calendar-owns)) to Tasks' `SetTaskDue` and `SetPlannedHours`, and a shelf plan's start goes through `StartShelfPlan` to
  Work's `ImportPlanItems`, which decides whether to take it and where the window ends. The
  Events layer writes nothing.
- The read and change ports live at the root of `Backlog.Modules.Calendar` and belong to the
  Calendar; its three writes are published in `Backlog.Modules.Calendar.Contracts`. Joins under
  the module's `FileSystem/` answer the ports: `TasksCalendarTasks`
  over Work's published task contract, or `NoCalendarTasks` in a host without Work;
  `RoadmapCalendarPlans` and `RoadmapCalendarCapacity` over Work; and
  `EventsCalendarEvents` over Events' published `ListDecidedEvents`, or `NoCalendarEvents` in a host
  without Events. The source contexts' own types appear here by reference only.
- `RoadmapCalendarCapacity` answers a day's capacity in hours, rounded half away from
  zero to the hundredth from the day's duration: a day of seven hours and eighteen
  seconds is 7.005 hours and holds 7.01.
- The Tasks layer is built like the other two (local ADR 0099 §2). It reads the tasks
  with a due date in the window, narrowed by the window's repository scope, which the
  Calendar reads from the window and not from Tasks. No Tasks filter, open task or
  selection reaches it. Built as the tasks port ([ADR 0099 §2](../../architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md#2-every-layer-is-a-port-the-calendar-owns)) and `CalendarTasksDto` in the Calendar's
  contracts, with the layer behind `ICalendarTasksLayer` and the window's scope behind
  `ICalendarWindowScope`.
- A layer with no port behind it, or whose area is off, answers Off (`Available` false)
  and its choice is not offered. A read that fails leaves the layer empty but available,
  and the other layers stay drawn.
