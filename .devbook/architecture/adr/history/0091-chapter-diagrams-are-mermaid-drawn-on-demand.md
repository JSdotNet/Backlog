# ADR 0091: Chapter diagrams are Mermaid, drawn on demand History

```meta
related: [".devbook/architecture/adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for chapter diagrams, merging ADRs 0034 and 0057. | Plan `backlog-solution-refactor`. |
| 2026-11-19 | Archify is retired, and Mermaid is the only renderer (was ADR 0057). | Its flag was off by default, and every fence edit cost upkeep. |
| 2026-10-15 | Archify's pictures are drawn on demand and no longer committed (was ADR 0034). | The renders were more than half of the tracked tree. |
