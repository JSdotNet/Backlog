# ADR 0090: Devbook views: C4 zoom and the domain view History

```meta
related: [".devbook/architecture/adr/0090-devbook-views-c4-zoom-and-the-domain-view.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-25 | §4: the Domain view no longer lists the tasks naming a feature or requirement, nor the Brain notes linking to a chapter. Built. | The Devbook opens in its own window and links to nothing outside it (plan `devbook-brain-windows`). |
| 2026-12-25 | §2 reads supersession from `adr/history/` before the record's own `## History`. | devbook moved the history table to a file of its own. |
| 2026-12-20 | One record for the devbook views, merging ADRs 0046 and 0047. | Plan `backlog-solution-refactor`. |
| 2026-11-18 | The surface replaces the C4 tab, always on. | The owner compared the two and chose the surface. |
| 2026-11-12 | `_c4/references.json` leaves this repository. | The chapters' embeds carry every entry it held. |
| 2026-11-06 | Lifecycles are drawn on the page of their unit, and the Flow page goes. | devbook contract 37 folds `flow.md` into the chapters. |
| 2026-11-02 | A record's state is read from the subject store. | It left the chapter (ADR 0089 §9). |
| 2026-10-21 | The C4 zoom navigation (was ADR 0046). | The C4 tab listed views and did not navigate them. |
| 2026-10-20 | The Domain view by unit (was ADR 0047). | The Domain area read like a file browser. |
