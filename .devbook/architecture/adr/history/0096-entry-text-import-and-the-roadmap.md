# ADR 0096: Entry text, import and the roadmap History

```meta
related: [".devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | An agent's `import_plan` updates unstarted entries in place, archives those a new version drops, and refuses an entry it could not match again, one held by a task filed outside an import or under another plan id, a step without exactly one `+` tag, or an unknown repository (§2). Its document changes the roadmap as the dialog's does (§5). | The person chose archiving over deleting for §2, so an agent's re-import keeps every entry and its id. §5 follows from a document that may hold both kinds. |
| 2026-12-26 | devbook owns the plan format; Backlog implements it and extends it with tokens of its own. | devbook 1.51.0 writes and checks plans, and one format needs one owner. |
| 2026-12-20 | One record for the entry text, import and the roadmap, merging ADRs 0002, 0007, 0013, 0019 and 0020. | Plan `backlog-solution-refactor`. |
| 2026-12-17 | The source also feeds the blocked mark, the dependencies and the devbook references (was ADR 0020). | The sync already did. |
| 2026-12-03 | The import, placement and axis rules a person meets moved to Work's and Insights' chapters. | A local record keeps the architecture only. |
| 2026-10-15 | Linked tasks accepted as built; reconnecting restores deleted tasks; "Assigned to me" and Promote to plan dropped (was ADR 0020). | A reconnected product came back with only its newest items. |
| 2026-10-13 | A repository and a status map per connected target (was ADR 0020). | A product with no flagged status put every task In progress. |
| 2026-10-07 | An item under several repositories is laid out one part per repository (was ADR 0013). | A plan drew its whole span in a band whose own part was two days. |
| 2026-10-05 | Linked tasks through `ITaskConnector` proposed (was ADR 0020); the 30-minute pause runs from the end of an answer, sessions join, a day ends at 04:00 (was ADR 0019). | The person's evenings did not show. |
| 2026-10-03 | Day overrides, actual hours from the person's turns, the Days off dialog and the Hours worked part (was ADR 0019). | The person wanted to block a day and see hours worked. |
| 2026-10-01 | Placement counts the working week in hours, and the week travels with the pace (was ADR 0019). | Bars counted weekends. |
| 2026-09-27 | An `effort`-placed item keeps up with its remaining work by itself (was ADR 0013). | A plan that finished nothing still drew as due on its old date. |
| 2026-09-25 | The pace is story points a week; on 2026-09-26, per repository (was ADR 0013). | Productivity differs per project. |
| 2026-09-23 | An imported plan is one Roadmap Item; a `plan` entry is the grammar; the importer places it (was ADR 0013). | Every later entry of the plan builds one decision. |
| 2026-09-08 | A re-import clears the plan's not-yet-started entries, then writes (was ADR 0007). | The plain upsert duplicated entries without `id:`. |
| 2026-08-31 | Import reuses the entry text grammar (was ADR 0007). | A second format would drift. |
| 2026-08 | The module owns the entry text language (was ADR 0002). | The rules lived in the desktop UI. |
