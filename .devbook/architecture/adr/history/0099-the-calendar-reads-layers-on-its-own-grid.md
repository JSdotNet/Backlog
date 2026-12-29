# ADR 0099: The calendar reads layers on its own grid History

```meta
related: [".devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | §5, §6: the Calendar opens only in one window of its own and is no view. A pressed task opens in the main window, and `lastView: calendar` reads as Tasks. | The view a person works in stays in place, as for the Devbook and the Brain (ADR 0098). |
| 2026-12-23 | §3: the Calendar's adapters sit inside its module, no longer in an `.Adapters` project. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: ADR 0085 §8 folds each module's `.Adapters` project in. |
| 2026-12-20 | The Calendar is a composition, not a Supporting context; its adapters sit in `Backlog.Modules.Calendar.Adapters`, not under `src/Infrastructure/`; its tab follows the Devbook toggle. | Plan `backlog-solution-refactor`. |
| 2026-11-19 | Accepted: the Calendar owns its grid. The Task calendar story retires with its page (was ADR 0056). | The code landed. |
| 2026-11-18 | The Calendar owns its grid and Tasks answers a port like the other layers; the filter bar, open task, tray and My Day count leave it; `calendarTasksShown` added (was ADR 0056). | With no Tasks module the Calendar drew nothing, and the owner expected it to stand free of Tasks. |
| 2026-11-17 | `ICalendarEvents` moves to the Calendar, with `NoCalendarEvents` and Show events (was ADR 0055). | The last layer left Tasks. |
| 2026-11-12 | The Tasks layer is a part Tasks offers (was ADR 0055). | The filter bar and open task had to come with the Tasks layer. |
| 2026-11-11 | The Calendar is a surface of its own that reads layers (was ADR 0055). | Each new source was one more Tasks-owned port. |
