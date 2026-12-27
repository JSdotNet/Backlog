# ADR 0099: The calendar reads layers on its own grid History

```meta
related: [".devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | §3 names the Calendar's projects as built: `.Contracts` and `.UI`, its adapters inside the module. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: the module's `.Abstractions` was renamed and its `.Adapters` folded in. |
| 2026-12-20 | One record for the Calendar, merging ADRs 0055 and 0056. The Calendar is a composition, not a Supporting context; its adapters sit in `Backlog.Modules.Calendar.Adapters`, not under `src/Infrastructure/`; its tab follows the Devbook toggle. | Plan `backlog-solution-refactor`. |
| 2026-11-19 | The grid, `ICalendarTasks`, `ICalendarWindowScope`, `ITaskItems.SetDueAsync`, Show tasks and the Calendar's own tab built; the Task calendar story retired (was ADR 0056). | The code landed. |
| 2026-11-18 | The Calendar owns its grid and Tasks answers a port like the other layers; the filter bar, open task, tray and My Day count leave it; `calendarTasksShown` added (was ADR 0056). | With no Tasks module the Calendar drew nothing, and the owner expected it to stand free of Tasks. |
| 2026-11-17 | The Events layer built: `ICalendarEvents` moved to the Calendar, with `NoCalendarEvents` and Show events (was ADR 0055). | The last layer left Tasks. |
| 2026-11-12 | The Calendar module and the Tasks and Plans layers built; the Tasks layer a part Tasks offered (was ADR 0055). | The filter bar and open task had to come with the Tasks layer. |
| 2026-11-11 | The Calendar is a surface of its own that reads layers (was ADR 0055). | Each new source was one more Tasks-owned port. |
