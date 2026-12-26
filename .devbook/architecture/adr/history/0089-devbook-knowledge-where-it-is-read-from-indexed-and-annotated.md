# ADR 0089: Devbook knowledge: where it is read from, indexed and annotated History

```meta
related: [".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-25 | §2 reads `.devbook/architecture` and `.devbook/arc42` as one area. | devbook renamed the folder, and each repository migrates in its own time. |
| 2026-12-25 | §5 names `adr/history/` among the files that are no record. | devbook moved the history table to a file of its own. |
| 2026-12-20 | §4 names the MCP tools by their new names, `devbook_read_chapter` and `devbook_list_contexts` (ADR 0085 §4). | The tools were renamed for the devbook. |
| 2026-12-20 | One record for devbook knowledge, merging ADRs 0004, 0008, 0015, 0016, 0044 and 0077. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | The semantic search tier is dropped. | Backlog calls no hosted model (ADR 0095 §1). |
| 2026-12-07 | Review folders (was ADR 0077). | A repository's published Markdown was reviewed by posing as its devbook. |
| 2026-11-11 | Only the person approves and accepts; MCP sets `draft` alone. | An agent could approve its own change under the person's name (ADR 0093 §18). |
| 2026-11-02 | The one-time import, the note tools and the sync direction map. | The Markdown's existing states and notes had to arrive in Backlog's stores. |
| 2026-10-30 | A subject's state leaves the chapter for Backlog's own store (was ADR 0044). | devbook's contract took workflow state out of the Markdown. |
| 2026-09-26 | The folders move under `.devbook/` and the reading order is derived (was ADR 0016). | The devbook checker supports only that layout. |
| 2026-09-25 | The database moves to the app's storage and the app builds it (was ADR 0015). | Nothing built it where the app needed it. |
| 2026-09-15 | The branch snapshot becomes lazy and refreshes itself. | The archive carried the whole repository, and a branch looked empty until somebody pressed a button. |
| 2026-09-15 | A devbook may be read from a branch snapshot (was ADR 0008). | Registering a repository bought nothing until it was cloned. |
| 2026-08-27 | One generated database holds the derived layer (was ADR 0004). | Committed indexes collided on every branch. |
