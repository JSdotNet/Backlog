# ADR 0101: Events: its own context and its map History

```meta
related: [".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | §1: the Events pane opens only in one window of its own, which shows the served page and falls back to drawing in process. | Saving an event needs the thread Windows blocks at a sign-out, shutdown or MSIX update. |
| 2026-12-23 | §7: the module's adapters, the Azure Maps one included, sit inside it, no longer in an `.Adapters` project. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: ADR 0085 §8 folds each module's `.Adapters` project in. |
| 2026-12-20 | The Azure Maps adapter sits in the Events module's `.Adapters` project, no longer in `Backlog.Infrastructure.AzureMaps`. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | The map no longer leans on the Foundry key and the records of the model calls (was ADR 0061). | Foundry was removed (ADR 0095 §1). |
| 2026-11-26 | A Talk note is linked from the Inbox only until the harvest, which files it into the Brain's inbox and archives the Inbox note (was ADR 0050). | ADR 0085 §3 gives a Talk note one home. |
| 2026-11-25 | The map accepted (was ADR 0061), with the country as its alpha-2 code or not at all, one fixed attribution line, and a lookup of waiting addresses when the key is saved. | The person amended the record to the built code at Spec Check. |
| 2026-11-24 | The Events map: Azure Maps tiles and a geocode on save (was ADR 0061). | The person chose a street map with online tiles over an offline outline. |
| 2026-11-18 | The MCP tool `add_knowledge_event` joins the gated surfaces; a removed event travels marked removed; the phone honours the latest `events-area` switch any desktop sent (was ADR 0050). | ADR 0093 §7; a removal had no way to reach other devices; the phone showed events a desktop had withdrawn. |
| 2026-11-17 | The events layer's port moves to the Calendar, `ICalendarEvents`, over the unchanged read contract (was ADR 0050). | The Calendar's Events layer was built (ADR 0099). |
| 2026-11-11 | The container `knowledgeEvents`, its route and kinds named, and the phone's attachment request on the task feed (was ADR 0050). | The record left the names to the code. |
| 2026-11-10 | Events, its own bounded context (was ADR 0050). | No context held an event's dates and decision together, and the phone needs it where the Brain is out of reach. |
