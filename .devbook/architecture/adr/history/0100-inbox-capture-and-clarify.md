# ADR 0100: Inbox capture and clarify History

```meta
related: [".devbook/architecture/adr/0100-inbox-capture-and-clarify.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for Inbox capture and clarify, merging ADRs 0017 and 0054. Left to the Capture chapters: import runs on demand with a file, never on a schedule, and `CaptureItem` carries `kind`, `tags`, `person` and `list` as additive facts. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | Create plan and Merge into a task leave the clarify tree. | The plan drafter was removed (ADR 0095), and Merge was reachable only from the AI duplicate card and the triage pass. |
| 2026-12-03 | The decisions and keys, the PARA set, contexts, what the weekly review walks, and import's filing and arrival rules move to the Inbox, Brain and Work chapters they name. | Local ADRs record architecture only. |
| 2026-12-01 | `someday` follows `resources`, and People and the journal leave the default set to become collections. | The design draws the tabs in that order; plan `brain-lens-journal-books` built it (PR #2138). |
| 2026-11-11 | §8 shown in the app: the Weekly review takeover walks get clear, get current and get creative, behind the `weekly-review` switch. | Plan entry gtd-para:21. |
| 2026-11-11 | §6 built: both database builders keep a Brain note's `review` date, and the weekly review reads the notes whose date has come. | Plan entry gtd-para:12. |
| 2026-11-11 | Waiting for (**w**) routes an item to a task carrying `waiting:` and `followup:`; Move to backlog offers a due date or My Day. | Plan entries gtd-para:7 and gtd-para:9. |
| 2026-11-11 | Someday (**s**), Done now (**n**) and To Brain's destination picker built, and `someday` joins the PARA set. | Plan entries gtd-para:5 and gtd-para:6. |
| 2026-11-11 | §7 built: `capture_to_inbox` makes an Inbox item from an assistant's capture. | Plan entry gtd-para:4. |
| 2026-11-11 | §8 read by the `weekly-review` skill over the `backlog` MCP server, changing nothing. | Plan item `weekly-review-skill` landed. |
| 2026-11-11 | §5 built: `#@pc` parses as the tag `@pc`, and the Next actions slice groups by context. | Plan item `next-actions` landed. |
| 2026-11-11 | §4 built: the waiting-for, its two tokens and the Waiting slice. | Plan item `waiting-for` landed. |
| 2026-11-11 | Clarify outcomes follow GTD, and each item has one home (was ADR 0054). | The owner settled the outcomes, keys and fields on 2026-11-09. |
| 2026-09-27 | An item without an `external_id` imports under the fallback id rather than being skipped. | Building the adapter (`import-adapter`). |
| 2026-09-26 | The `url` and `tags` keys and the fallback `external_id` join the manifest. | The generating skill was written (`import-skill`). |
| 2026-09-26 | Inbox import is a capture source with a Markdown manifest (was ADR 0017). | The owner chose Microsoft To Do, Markdown, dropped completed items and filing on 2026-09-25. |
