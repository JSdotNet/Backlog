# ADR 0086: Local persistence: SQLite, units of work and the change journal History

```meta
related: [".devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-27 | §6: event handlers are resolved from a scope of the events step's own. | A save made as a window closed was rolled back, because the window's scope had already ended. Plan `devbook-brain-windows`, entry `save-on-disconnect`. |
| 2026-12-24 | §5: a Brain note is written before the database write that depends on it, not after the commit. | A person decided it: a note that fails after the commit leaves a record of a note that does not exist (ADR 0085 §12). |
| 2026-12-23 | §5 widened: `[OutsideUnitOfWork]` also covers a command whose store is not `backlog.db` and one that sends other commands. The pipeline keeps saving the unit of work, not the handler. | A person decided both on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806): the code already marks those commands, and a handler cannot forget a save it does not make. |
| 2026-12-23 | §6: the task raises `TaskChanged` and `TaskStatusChanged`, which replace `ITaskChangeSignal` and its `Suppress()`. Pushing a task stays without `[Durable]`: the push watermark already keeps what a lost wake misses. | Plan `backlog-solution-refactor`, entry `task-domain-events` (proposal R11). |
| 2026-12-21 | §6: the Inbox item raises `InboxItemChanged`, whose handler raises `IInboxChangeNotice` after the commit, in place of `IInboxChangeSignal`. | Plan `backlog-solution-refactor`, entry `wave3-inbox` (proposal R11). |
| 2026-12-21 | §6: the plan raises `PlanChanged`, which replaces its change signal, and its handlers announce and push it after the commit, as the goal's do. A command that begins its own unit of work under one marked `[OutsideUnitOfWork]` drains its own events. | Plan `backlog-solution-refactor`, entry `wave3-work-plans-goals` (proposal R11). |
| 2026-12-21 | §6: the goal is immutable, and `TrackedAggregates` hands each event on once however many tracked versions carry it. §12: a goal is saved over the version it was read at, kept in `work_goal.version`. | Plan `backlog-solution-refactor`, entry `r12-immutable-goal` (proposal R12). |
| 2026-12-21 | §6: a `[Durable]` handler's row goes into `outbox` in the command's transaction, and the `OutboxDispatcher` runs it after the commit. `GoalChanged` replaces the `GoalSaved` signal, and a pulled goal raises nothing. | Plan `backlog-solution-refactor`, entry `r11-domain-events` (proposal R11). |
| 2026-12-21 | §5: change signals run after the commit. A sync pull is no unit of work: each document it applies commits alone. | Plan `backlog-solution-refactor`, entry `r26-unit-of-work` (proposal R26). |
| 2026-12-20 | One unit of work per command, domain events handled inside it, an outbox only for `[Durable]` handlers, and the change set as the unit of work's transaction. The events and their outbox narrow 0064 §4. | Plan `backlog-solution-refactor`, after the inherited ADRs were imported again on 2026-12-20. |
| 2026-12-10 | Proposed: the backup copy also leaves out `claude_api_requests`. | The request log was about 80 of the copy's 83.1 MiB. |
| 2026-12-02 | Data access moved from the infrastructure projects to adapters per module. | Infrastructure is organised by technology. |
| 2026-11-30 | A hard-deleted inbox item keeps its attachment files until its revision is pruned. | A restored item without its attachments is half restored. |
| 2026-11-27 | Every gesture, worker and write tool names its change set. A restore counts a failed write apart from a kept one. Inbox hard deletes are journalled. | The end-to-end validation, kept under `.qa-workspace/evidence/qa-change-journal-13/`, found writes under an unknown writer. |
| 2026-11-25 | The backup leaves the journal out, reversing the first choice. Measured: a copy of 87,158,784 bytes (83.1 MiB) before the journal, of which `claude_api_requests` about 80 MiB at 1.93 MiB a day; with 90 days of journal at 215 revisions a day, 176.7 MiB. | GitHub blocks a file over 100 MiB. |
| 2026-11-25 | No EF Core, no migration runner and no outbox between modules (was ADR 0064). | The difference from inherited ADR 0005 had no local decision. |
| 2026-11-24 | The change journal, its restore and the stale-save refusal (was ADR 0071). | An agent's write could not be taken back. |
| 2026-10-13 | The setup runs once per definition, stamped by fingerprint. An added column may be `NOT NULL` with a constant default. | Running it on every open slowed each one, and five columns already had a default. |
| 2026-09-16 | A backup is the database committed to a repository (was ADR 0010). | The backlog had no copy anywhere but the machine. |
| 2026-08-20 | One SQLite database replaces one Markdown file per task (was ADR 0003), and additive setup is its migration mechanism (was ADR 0006). | Three files disagreed about the same task. |
| 2026-08-03 | Markdown with YAML frontmatter, one file per task, is the canonical format. | A task was a document a person might open in an editor. |
