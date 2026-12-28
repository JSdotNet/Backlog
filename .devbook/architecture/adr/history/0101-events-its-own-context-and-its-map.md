# ADR 0101: Events: its own context and its map History

```meta
related: [".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | §7 names the module's projects and folders as built: `.Contracts` and `.UI`, its adapters inside the module. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: the module's `.Abstractions` was renamed and its `.Adapters` folded in. |
| 2026-12-20 | One record for Events and its map, merging ADRs 0050 and 0061. The context is taken over as built; its code is the module shape of ADR 0085 with an `.Adapters` project, which now holds the Azure Maps adapter, once its own `Backlog.Infrastructure.AzureMaps`. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | The map no longer leans on the Foundry key and the records of the model calls (was ADR 0061). | Foundry was removed (ADR 0095 §1). |
| 2026-11-26 | A Talk note is linked from the Inbox only until the harvest, which files it into the Brain's inbox and archives the Inbox note (was ADR 0050). | ADR 0085 §3 gives a Talk note one home. |
| 2026-11-25 | The map built, and the record amended to it: the country as its alpha-2 code or not at all, one fixed attribution line, the key's save looks up waiting addresses; accepted (was ADR 0061). | The person amended the record to the built code at Spec Check. |
| 2026-11-24 | The Events map: Azure Maps tiles and a geocode on save (was ADR 0061). | The person chose a street map with online tiles over an offline outline. |
| 2026-11-18 | The MCP tool `add_knowledge_event` joins the gated surfaces; a removed event travels marked removed; the phone honours the latest `events-area` switch any desktop sent; the status lists what is built (was ADR 0050). | ADR 0093 §7; a removal had no way to reach other devices; the phone showed events a desktop had withdrawn. |
| 2026-11-17 | The events layer's port moves to the Calendar, `ICalendarEvents`, over the unchanged read contract (was ADR 0050). | The Calendar's Events layer was built (ADR 0099). |
| 2026-11-11 | The container `knowledgeEvents`, its route and kinds named, and the phone's attachment request on the task feed (was ADR 0050). | The record left the names to the code. |
| 2026-11-10 | Events, its own bounded context (was ADR 0050). | No context held an event's dates and decision together, and the phone needs it where the Brain is out of reach. |
