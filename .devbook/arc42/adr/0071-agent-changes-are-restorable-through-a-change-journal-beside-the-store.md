# ADR 0071: Agent changes are restorable through a change journal beside the store

```meta
date: 2026-11-30
related: [".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0010-backup-is-the-database-committed-to-a-repository.md", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md", ".devbook/design/interaction-guidelines.md#undo-and-history", ".devbook/arc42/11-risks-and-technical-debt.md#architectural-risks"]
c4: [backlog.taskStore, backlog.desktop.persistence]
c4-touches: [backlog.desktop.mcp, backlog.desktop.work, backlog.cloud, github]
```

Backlog keeps its SQLite rows canonical and does not adopt event sourcing. Beside them,
an append-only **change journal** records, for every journalled document, the state
before each **change set** touched it. A person can restore a change set as a new,
later save; an agent can only propose one.

## Status

```meta
```

Proposed, 2026-11-24. Built in PR #2011 from the `plan/agent-change-journal` branch,
merged 2026-11-25, and validated end to end. PR #2115 closed the gaps its final check
found, merged 2026-11-30. History lists what each part built and what stays outside the
journal.

Keeping a deleted inbox item's attachment files until the journal prunes its revision (§6) is not
yet built: a delete removes the files today.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one.

It adds to ADR 0003 a second kind of table in `backlog.db`, and to ADR 0058 §4's scope
table two tools (§5).

## Context

```meta
```

**An agent's mistake cannot be taken back.** An agent writes through the MCP server
inside the desktop app (ADR 0012), and the write overwrites the row: a task save is
one upsert, and only a delete leaves anything behind, as a tombstone. Three things
follow.

- **The earlier version is gone.** Nothing keeps the document a write replaced.
- **Who called is logged, not what changed.** Since ADR 0058 every MCP call names its
  grant and leaves a row in `mcp-audit.db`: tool, target, outcome, for 30 days. It
  keeps no prior document, and a write by the person, by sync or by a direct database
  edit leaves nothing there.
- **Undo does not see agents.** `TaskUndoHistory` keeps 100 steps in memory for what
  the Tasks pane did. An MCP write never enters it.

The last breaks a written rule: an AI-applied change MUST be undoable like any other
edit ([Undo and History](../../design/interaction-guidelines.md#undo-and-history)).

Agents reach Backlog three ways: 45 write tools on the MCP server, each behind a scope;
skills that produce files the person imports, such as a plan (ADR 0013); and plain
file access as the signed-in user, which includes opening `backlog.db` with `sqlite3`.
A plan import, an inbox triage and a `close-merged` run each touch several bounded
contexts in one go.

## Decision

```meta
```

**The rows stay the truth; a journal beside them keeps what each change set replaced.**

```mermaid
flowchart LR
    W["Any writer<br/>app, sync, sqlite3"] -->|"one transaction"| R["journalled row"]
    C["journal_context<br/>names the change set"] -.-> T
    R -->|"trigger"| T["revisions<br/>document before"]
    T --> S["change_sets<br/>actor, session, label"]
```

### 1. No event sourcing

```meta
```

Event sourcing would keep the same information, but it fits this codebase poorly:

- **A task edit has no verbs.** Every write is one whole-text save through the entry
  grammar (ADR 0002); `transition` rewrites the `!status` token and saves the text. The
  events would be "text changed", a snapshot under another name. Real verbs need the
  second write path ADR 0012 §5 rejected.
- **Sync never moves a document backwards** (ADR 0005). The replica refuses an older
  `updated_at`, so rewinding a stream would never reach another device. A restore has
  to be a new, later write, which needs no event store.
- **Replay answers a different question.** It gives "the state at 10:00"; the need is
  "take back that run, keep what I did since". That needs a change-set boundary and a
  conflict check on either design.
- **The cost spans every document kind.** Each has its own repository and replica path,
  and the sync service holds whole documents. Merging event streams from several
  devices would replace last-write-wins throughout.

### 2. Two shared tables, filled by triggers

```meta
```

Two tables in `backlog.db`, shared across bounded contexts the way Sync is, because one
change set can span several:

- **`change_sets`:** id; actor kind `person`, `agent`, `sync`, `system` or unknown; the
  MCP caller; session id; the correlation id of its first MCP call; label; start time;
  the change set that undid it.
- **`revisions`:** sequence; change set; document kind; document id; the document before
  the change set touched it, or null when the change set created it; the `updated_at`
  the change set left; time.

**SQLite triggers on each journalled table write the revisions,** so a write from any
process is caught, including an agent running `sqlite3`. The app names the change set in
a single-row `journal_context` table inside the same write transaction. A write without
one is recorded under an unknown writer. Revisions share the file with the rows, so the
two cannot disagree and need no outbox.

A revision keeps the document before the change set first touched it, so repeated saves
in one change set leave one revision per document.

### 3. The actor and the change set of an MCP write

```meta
```

- **The actor is the principal ADR 0058 already names on every call:** the grant by
  name and id, or `unauthenticated` under ADR 0059.
- **An optional `sessionId` argument on every write tool names the session,** the way
  `notify` already takes one.
- **Writes join one change set per caller and session** within 30 minutes of the
  previous write. The same session id from another caller opens a set of its own. A
  write without a session id joins its caller's set.
- **`mark_session_request` and `start_run` keep their own `sessionId`:** the started
  session and the run's session. Their writes join the change set of the session they
  name.
- **Each change set keeps the correlation id of its first call,** so it can be read
  beside the MCP audit log. That log stays in its own file with its 30-day retention.
  The journal lives in `backlog.db` because it is backlog data.

### 4. A restore is a later save the person makes

```meta
```

Restoring a change set walks its revisions newest first:

- **A document whose `updated_at` still matches** what the change set left is saved
  again with its prior content, stamped now. One the change set created is tombstoned.
- **A document whose `updated_at` no longer matches is a conflict the person decides.**
- **The restore is a change set of its own,** and the undone one records it.

A restore is never a rewind, so it reaches other devices through ordinary sync, with no
replica change.

### 5. Agents list and propose; the person restores

```meta
```

Agents get two tools. A proposal only asks; restoring is the person's action in the app.

| Tool | Scope |
| --- | --- |
| `list_change_sets` | `work:read` |
| `propose_restore` | `work:write` |

Both join ADR 0058 §4's scope table.

### 6. Local, kept 90 days, left out of the backup

```meta
```

- **The journal is local to the device that took the write** and is not replicated. An
  agent writes through the desktop MCP server only, so that device holds its journal.
- **Revisions are kept 90 days by default,** with an action that clears the history.
- **A hard-deleted inbox item keeps its attachment files** until the journal prunes the
  revision that holds its before-image, by retention or by clearing the history.
  Restoring the delete brings the attachments back; pruning the revision removes them.
- **They stay out of the backup of ADR 0010.** The backup worker empties `revisions`
  and `change_sets` in its temporary copy and runs `VACUUM` on it before reading the
  bytes; the live database keeps its journal. The journal would take the file past
  GitHub's 100 MiB limit (History, 2026-11-25).
- **A restore from a backup puts back the rows without their history.** Every change
  set and revision is gone after it, those taken before the backup included, so no
  earlier change set can be restored or listed. The tables, their triggers and the
  journalled rows come back whole, and the journal starts again at the next write.

### 7. A checkpoint and a stale-save refusal

```meta
```

- **A checkpoint copy of the database is taken before an agent's first write,** for
  the files the journal does not cover.
- **A task save, delete or reorder refuses a write based on an older `updated_at`** as
  `tasks.stale_write`, so two sessions cannot silently overwrite each other (R11).
- **MCP write tools take an optional `expectedUpdatedAt`,** the `updatedAt` that
  `read_item` answered, so a write built on an older read is refused too.

### 8. Out of scope

```meta
```

- **GitHub pull requests.** Backlog records which change set acted; GitHub keeps the
  history, and the person reverts there.
- **The Brain folder,** including the links the app writes into Brain notes under
  ADR 0052. Its files sit outside every repository and fit git better than a table.
- **The settings that ride the task feed** (ADRs 0018, 0021, 0025, 0032, 0036), beyond
  the checkpoint.

## Consequences

```meta
```

- **An agent's run can be taken back without losing later edits,** and the conflict check
  names every document edited since.
- **Ctrl+Z still covers the pane only.** The journal is longer-term version history,
  which the design guidelines left open.
- **Deleted text is retained** until the 90 days pass or the person clears the history.
- **A deleted inbox item's attachment files take disk space** until its revision is
  pruned.
- **Backups do not grow with the journal.** Measured on a real database, 90 days of
  revisions take the file past GitHub's 100 MiB limit (History, 2026-11-25), so the
  backup leaves them out (§6) and a restored backup has no change history.
- **A schema change leaves old revisions in old payloads** (ADR 0006), so a restore reads
  past formats. Retention bounds how far back.
- **Every journalled table gains triggers,** and every app write a `journal_context` row
  in its transaction.
- **A restore can still overwrite an unsynced edit on another device** (R5). Accepted, as
  for any edit today.
- **A restore works only on the device that took the write.** Restoring from another
  device would need the journal replicated, a Cosmos container of its own.
- **Nothing new goes on the wire,** so a lagging sync service drops nothing.

## Rejected

```meta
```

- **Full event sourcing.** §1.
- **A domain-event log beside the tables.** It serves audit as well as the journal, but
  restoring needs inverse logic per event type; whole-document revisions need none.
- **A checkpoint alone.** It restores the whole file or nothing, so it cannot keep the
  edits made since the run. It stays for the files of §7.
- **Recording revisions in the repositories rather than in triggers.** It would miss a
  write from any other process.
- **Keeping the journal in the MCP audit file.** The journal is backlog data beside the
  rows it records; the audit log is operational and kept 30 days.
- **A shorter retention to fit the journal in the backup.** 30 days at the typical rate
  is about 116 MiB, still past GitHub's limit (History, 2026-11-25).
- **Letting an agent restore its own run.** An agent proposes; the person confirms.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-11-30 | §6 decides the pending question of 2026-11-27: a hard-deleted inbox item keeps its attachment files until the journal prunes the revision holding its before-image, by the 90-day retention or "Clear change history". Restoring the delete brings them back, and pruning removes them. Not yet built. | A restored item without its attachments is only half restored. |
| 2026-11-30 | The record brought level with the build: Status names PRs #2011 and #2115; §3 states the grouping per caller and session and the two tools whose `sessionId` names another session; §7 names deletes, reorders and `expectedUpdatedAt`, and its checkpoint is no longer a stopgap. | The rows of 2026-11-24 to 2026-11-27 built these, and the standing text still read as before them. |
| 2026-11-27 | The end-to-end validation of 2026-11-25 is committed as evidence under `.qa-workspace/evidence/qa-change-journal-13/`. Its journal, audit, raw-write and stale-write logs sit in `logs/` and its screenshots in `screenshots/`, keyed `s1-` to `s7-` by step. | The validation row cited evidence that only an ignored worktree held. |
| 2026-11-27 | The address look-up an Events save queues saves under the change set that queued it, captured when it is queued. A later place change on the same event moves a waiting look-up to its own set. With none captured, the look-up opens a `system` set, "looking up an address". | An agent's `add_knowledge_event` with an address restored with a conflict, because its look-up saved after it under a fresh person set. |
| 2026-11-27 | An expected MCP refusal, `tasks.stale_write` among them, is answered as an error result with the same text, audited `Refused` and logged at Information. The SDK no longer logs it as an unhandled exception. `propose_restore` names its origin by the calling grant, else the client's name, else "MCP client". A `create_item` change set is labelled `create_item on <title>` from its entry text. | A refusal is the tool working, a proposal must name who asked, and a label must say what was made. |
| 2026-11-27 | §3's optional `sessionId` added to the 13 write tools that lacked it: `request_access`, `grant_agent`, `edit_agent_scopes`, `revoke_agent`, `claim_session_request`, `claim_delivery`, `mark_delivery`, `open_dashboard`, `record_prompt`, `set_run_context`, `update_stage`, `finish_run` and `open_window`. A schema test holds every write tool to it. `mark_session_request` and `start_run` keep their own `sessionId`, the started session and the run's session. The change-set filter reads that argument, so their writes join that session's change set, not the caller's. | §3 promises it on every write tool. Renaming the two domain arguments would break the delivery-surface contract, so the person accepted the double meaning. |
| 2026-11-27 | The Backup card's size warning moved from the change-history retention into the backup code. It compares the last copy's base64-encoded upload, 4·⌈n/3⌉ bytes, with GitHub's 100 MiB file limit, and warns above 80 MiB encoded, a copy above 60 MiB. It reads in MiB and names no history remedy; the Storage page's sizes read KiB and MiB. | The 50 MB warning measured the copy, not the upload, in decimal units against a binary limit. |
| 2026-11-27 | Deleting and reordering tasks answer `tasks.stale_write` instead of letting `StaleTaskWriteException` escape. The Tasks pane keeps a refused row, reloads it and says it changed elsewhere. A refused reorder puts the stored order back, records no undo step and says so. Neither reads Saved. An Inbox undo whose task delete is refused reports the refusal. | §7's refusal reached every task save but these two, which threw into the pane. |
| 2026-11-27 | A restore's outcome counts a write that threw as **failed**, apart from the restored and the kept. A write that lands no row, a write-back's false and a task saved between the check and the write stay kept, as conflicts. The Changes view says "n restored, k kept as they are, f could not be written", as an alert when any failed. A restore opened for a change set the list does not hold reads it from the journal directly and keeps it listed. Each session row in the Sessions pane offers **Changes**. Tests prove that restoring a roadmap plan writes the prior plan back. | A failed write read as "kept as it is", hiding that nothing was taken back. |
| 2026-11-27 | Every sync worker starts a requested cycle and its timers detached from the caller's change set: tasks, annotations, devbook subjects, notifications, sessions and knowledge events. The roadmap's keep-up is always its own `system` change set, "keeping the roadmap up with the work". | A cycle requested inside a gesture filed what it pulled under that gesture, and a person's task edit took the keep-up into its set. |
| 2026-11-27 | Defer, delete and return to inbox open a `person` change set "Triage of <title>"; editing a note and setting tags open "Editing <title>". Each joins a current set. §2's triggers gain an after-delete pair, opted in for `inbox_items` only, so a hard delete leaves the item's before-image. A restore inserts the item back, forgets its deletion record and pushes a restored note to the phone again. The restored item has no attachments, because the delete removed their files. Keeping those files until the journal prunes the revision is a pending decision. | Those five saves landed under Unknown, and a deleted item could not be restored. |
| 2026-11-27 | A repository rename in Settings is one `person` change set, "renaming <old> to <new>", opened before the rename. The alias follower's re-key of replicated documents joins it. The follower opens its own person set only for a move raised outside any, and its catch-up stays `system`. | A rename split into the page's person set and the follower's separate one. |
| 2026-11-25 | Renumbered from 0070 to 0071, with every citation in the chapters and the code. | `main` took 0070 for the decision that model calls stay on the Foundry adapter first. |
| 2026-11-25 | §7's checkpoint extended to the settings files of §8 and to `mcp-grants.json`. It copies `config/repos.json` at its path under the root, and copies `github.json`, `planning-velocity.json`, `my-day-preferences.json`, `iteration-settings.json` and `mcp-grants.json` from the app-data folders into its `app-data` folder, each asked of the store that keeps it and the grants of the desktop head, which alone composes them (ADR 0058 §9). A file not there yet is skipped, and one that cannot be read is logged and left out. Notes and the roadmap plan are rows in `backlog.db`, which the checkpoint already holds. Every secret in these files is a DPAPI envelope under the Windows user (ADRs 0030 and 0058 §3), so a copy beside `backlog.db` opens to no one the live file does not. The Storage page's Checkpoints card names the settings and where each goes back. | An agent's change to a setting or a grant can now be put back by hand, as §7 and §8 promise. |
| 2026-11-25 | §6's third bullet reversed: the journal no longer travels inside the backup. The backup worker empties `revisions` and `change_sets` in its temporary copy and vacuums it before reading the bytes; the live database keeps its journal. A restore from a backup brings back no change history. The Backup card's size warning reads the size of the last backup copy, not `backlog.db`, which still holds the journal. | The measured journal takes the backup past GitHub's 100 MiB file limit, and a shorter retention does not bring it under. |
| 2026-11-25 | Renumbered from 0061 to 0070, with every citation in the chapters and the code. | `main` took 0061 for the Events map decision first, and open plan branches claim 0062 to 0069. |
| 2026-11-25 | The backup's size measured on a backup-API copy of the desktop `backlog.db`, never the live file, page size 4096. Before the journal it is 87,158,784 bytes (83.1 MiB); with the journal tables set up and empty, 83.2 MiB. Its largest table is `claude_api_requests`, the telemetry of ADR 0024: 176,260 rows in 41 days, about 4,260 a day, never pruned, roughly 80 of the 83 MiB; `tasks` holds 1,975 rows. The MCP audit log's 1.8 days, 666 task write calls on two plan-heavy days grouped per caller and document within 30 minutes as §3 groups them, give about 142 agent task revisions a day; with 40 by the person, 21 inbox items, 5 goals, 2 impediments and 5 roadmap-plan revisions, 215 a day. An upper case, one revision per write call and a roadmap keep-up every hour, gives 494 a day. The copy's own rows give the average before-image: task 3.3 KB, roadmap plan 43.5 KB, goal 2.0 KB, inbox item 0.9 KB, impediment 0.6 KB. After 90 days at 215 a day (19,350 revisions, 8,051 change sets) the file is 176.7 MiB; at 494 a day, 345.4 MiB. A plan import of 30 entries, 30 created tasks with null before-images and one roadmap-plan before-image, adds 0.2 MiB: 176.9 MiB after the 90 typical days. The journal adds about 1.0 MiB a day at the typical rate. GitHub blocks a file larger than 100 MiB ("About large files on GitHub"; Git warns above 50 MiB). The docs of "Create or update file contents" state no size, and "Get repository content" serves 1 to 100 MB only through the raw or object media types, and nothing above. The backup worker (ADR 0010) sends the whole consistent copy base64-encoded in one JSON PUT, 4/3 of the file: 110.8 MiB for today's file, 235.6 MiB after the typical 90 days; its sha lookup is a GET with the default media type. The 90-day backup is 1.8 times the limit, and 30 days at the typical rate, about 116 MiB, is past it too, so a shorter retention does not bring it under. The backup copy has to leave `revisions` and `change_sets` out, which reverses §6's third bullet and is its own entry. Today's file without any journal is at 83 % of the limit and grows about 1.9 MB a day by `claude_api_requests`, so it passes 100 MiB within about nine days regardless; that is its own entry too. The 50 MB warning on the Backup card already shows on this database. | Consequences required the backup's size against the Contents API's file limit before this ships. |
| 2026-11-25 | Every MCP write tool on an existing entry (`transition`, `set_blocked`, `comment`, `link_change`, `link_session`, `set_devbook_references`) takes an optional `expectedUpdatedAt`, the `updatedAt` that `read_item` now answers; a write whose value no longer matches the stored stamp is refused as `tasks.stale_write` and writes nothing, so two calls made one after the other on the same read no longer both land (#2023). A write without it is unpinned as before. | It closes the gap the end-to-end validation row of 2026-11-25 left open: the refusal now guards the read a caller built its text on. |
| 2026-11-25 | §3 extended to the Goals, Impediments and Roadmap panes: each gesture opens one `person` change set, labelled by what it does ("editing a goal", "moving an impediment", "moving a roadmap item"), unless one is current; a goal's "New task" and its attach are one. The keep-up projection the roadmap runs when it opens or a task changes is a `system` change set, outside any gesture. An import routed from the Inbox joins the triage's change set, so "Create plan" is one change set holding the item and the plan it became; any other import still opens its own "Import of +tag". | The triggers filed every save in those panes under Unknown, and "Create plan" made two change sets a restore had to take back one at a time. |
| 2026-11-25 | Reviewed against what the plan built. Three writers stay outside the journal. Saves in the Goals, Impediments and Roadmap panes open no person change set, so the triggers record them under Unknown. The checkpoint of §7 copies `backlog.db` and the devbook subject-state and remark folders, but no settings file of §8 and not `mcp-grants.json`, which `grant_agent`, `edit_agent_scopes` and `revoke_agent` write. The backup's size against the GitHub Contents API's file limit, which Consequences requires before this ships, is not measured yet; the 50 MB warning of §6 stands in until it is. Each is its own entry. | §7 and §8 promise the checkpoint covers what the journal does not, and §3 that every app write names its actor. |
| 2026-11-25 | §5 built: `list_change_sets` lists change sets by session, caller or time window, and `propose_restore` raises an `ask` to the person, whose "Restore" opens the Changes view on that change set's confirmation panel and whose "Keep" changes nothing. `propose_restore` refuses a change set already restored or one that changed nothing. No tool restores. | An agent can point at its own mistake, and only the person takes it back. |
| 2026-11-25 | Validated end to end in the desktop web harness over its `/mcp` endpoint and its screens. An agent's first write took a checkpoint; three `transition` calls under one `sessionId` made one change set of three documents, carrying the harness caller and the correlation id of the first call the MCP audit log records; restoring it after a person's edit reported that entry as the one conflict, kept it, and returned the other two; `propose_restore` on the restore, answered "Keep", changed nothing; a raw `sqlite3` write showed under Unknown; concurrent `comment` calls on one entry wrote one and refused the rest with `tasks.stale_write`. Two calls made one after the other on the same read are both written, because no write tool carries the read it was built on; that gap is its own entry. | Each part was proved on its own; this proves them together. |
| 2026-11-25 | §2's triggers extended to `inbox_items` and `events_knowledge_events`, as kinds `inbox-item` and `knowledge-event`. The devbook subject states and the remarks, JSON files no trigger reaches, record the prior document as `devbook-subject` and `remark` revisions through a journal port in `backlog.db` before they write the file, and withdraw it when the write fails. A triage decision opens one change set, `Triage of <title>`, over the item and the task, plan or knowledge event it makes; one inside an agent's call joins that call's. Restore covers the four kinds through each store's own write path: a routed or archived item reopens through the item's own way back, an added knowledge event is removed, a remark is deleted to a tombstone, and a subject's first state is dropped on this device only, since the subject wire has no tombstone. An item the change set captured stays. | A triage, an `add_knowledge_event` call or a posted note is taken back like any other change set. |
| 2026-11-25 | §4 built: an opened change set in the **Changes** view offers **Restore**, confirmed in an in-page panel that names how many documents it restores and how many conflict, each conflict "Keep current" by default or "Restore anyway". The revisions are walked newest first: a stamp that no longer matches `after_updated_at` is a conflict; a task or goal the change set created is tombstoned; any other document is saved again with its prior content, stamped now, a tombstoned task coming back through `TaskItem.Restore()`. The restore is a person's change set labelled "Restore of <label>", and the restored change set's `undone_by` points at it once it wrote anything. An impediment or the roadmap plan the change set created has no tombstone and stays. | A person takes an agent's run back without losing the edits made since. |
| 2026-11-25 | The journal read back: a read-only **Changes** main view lists the change sets newest first — actor, an agent's caller and session, label, time, document count — filtered by All, Agents, Me, Sync and Unknown; an opened row shows each document's text before the change set beside its text now, a task as its entry text. A session's **Changes** action opens it narrowed to that session. No restore yet. | The first half of §4 and §5's reading: a person sees what a run changed before anything can take it back. |
| 2026-11-25 | §6 built: a daily prune deletes revisions and change sets older than the period the Storage page sets (30, 90 by default, or 365 days), a change set going whole once its newest revision ages out; "Clear change history" deletes both after an in-page confirmation; the Backup card warns once `backlog.db` passes 50 MB. | The journal must stay bounded, and a backup commits the whole file. |
| 2026-11-25 | §2's triggers extended to `roadmap_plan`, `progress_goals` and `progress_impediments`, as document kinds `roadmap-plan`, `goal` and `impediment`; a plan import runs as one change set labelled "Import of +tag", holding the tasks it writes and the roadmap plan it lays out. | One import, one goal deletion, taken back as a whole. |
| 2026-11-24 | §3 built: a call filter inside the audit filter opens an agent change set for every MCP write tool, naming the caller (a grant by name and id, `unauthenticated`, or the harness caller), the optional `sessionId` each write tool now takes, and the audit record's correlation id. Writes join one change set when they share caller and session, or caller alone without a session id, within 30 minutes; it is labelled by the first tool and its target. The other entry points open their own: a Tasks pane gesture, grouped as Ctrl+Z groups it, and a repository rename are `person`; each applied sync page is `sync`; capture and the occurrence spawner are `system`. | Keying on the session alone would let another grant passing the same id join a run that is not its own. |
| 2026-11-24 | §7 built: before an MCP write tool runs, a checkpoint folder beside `backlog.db` gets a consistent copy of the database and of the devbook subject-state and remark stores, at most once every 30 minutes, the newest 10 kept; a failed one is logged, removed and never blocks the write. A task save whose stored `updated_at` no longer matches the one it was loaded with is refused as `tasks.stale_write`; the Tasks pane reloads the entry and keeps the unsaved edit on it, and sync's merge keeps its own precedence. The refusal guards each save's own read and write, not an older read a caller built its text on. | A safety net while the journal was built, and two sessions can no longer overwrite each other on one save. |
| 2026-11-24 | §2's `revisions` and `journal_context` built for `tasks`: insert and update triggers; a write that finds `journal_context` empty gets an unknown-writer change set per document it touches; noting a use is kept out. | The journal's first journalled table. |
| 2026-11-24 | Proposed: a change journal of shared change sets and trigger-written revisions in `backlog.db`; restore as a later save by the person; `list_change_sets` and `propose_restore` for agents; 90-day local retention inside the backup; a checkpoint and a stale-save refusal. | An agent's write could not be taken back, and the design guidelines require that it can. |
