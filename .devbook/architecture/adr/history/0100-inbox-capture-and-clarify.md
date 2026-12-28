# ADR 0100: Inbox capture and clarify History

```meta
related: [".devbook/architecture/adr/0100-inbox-capture-and-clarify.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-15 | Create plan and Merge into a task leave the clarify tree. | The plan drafter was removed (ADR 0095), and Merge was reachable only from the AI duplicate card and the triage pass. |
| 2026-12-01 | `someday` follows `resources`, and People and the journal leave the default set to become collections. | The design draws the tabs in that order; plan `brain-lens-journal-books` built it (PR #2138). |
| 2026-11-11 | Clarify outcomes follow GTD, and each item has one home (was ADR 0054). | The owner settled the outcomes, keys and fields on 2026-11-09. |
| 2026-09-27 | An item without an `external_id` imports under the fallback id rather than being skipped. | Building the adapter (`import-adapter`). |
| 2026-09-26 | The `url` and `tags` keys and the fallback `external_id` join the manifest. | The generating skill was written (`import-skill`). |
| 2026-09-26 | Inbox import is a capture source with a Markdown manifest (was ADR 0017). | The owner chose Microsoft To Do, Markdown, dropped completed items and filing on 2026-09-25. |
