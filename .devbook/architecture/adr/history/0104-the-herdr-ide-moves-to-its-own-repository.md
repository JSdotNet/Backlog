# ADR 0104: The herdr IDE moves to its own repository History

```meta
related: [".devbook/architecture/adr/0104-the-herdr-ide-moves-to-its-own-repository.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-28 | The weekly check also compares the Factory's built-in lanes, which both repositories copy from `delivery`. | JSdotNet/herdr-ide added the comparison, and nothing here said so. |
| 2026-12-25 | The weekly check also compares Backlog's copies of the launcher and `change-notes.js`. | The final check of plan `herdr-repo` found the two copies compared by nothing. |
| 2026-12-24 | The plugin `herdr-ide` moves to JSdotNet/herdr-ide; `backlog-herdr` stays. | A change to the IDE waited on Backlog's build, CI and QA (plan `herdr-repo`). |
