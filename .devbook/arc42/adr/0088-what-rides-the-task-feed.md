# ADR 0088: What rides the task feed

```meta
date: 2026-12-20
related: [".devbook/arc42/06-runtime-view.md#mobile-note-sync", ".devbook/arc42/06-runtime-view.md#mobile-my-day-and-task-push", ".devbook/arc42/08-crosscutting-concepts.md#storage-and-sync", ".devbook/arc42/adr/0013-imported-plan-is-a-roadmap-item-laid-out-by-import.md", ".devbook/arc42/adr/0019-roadmap-counts-the-working-week.md", ".devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/domain/sync/context.md", ".devbook/domain/capture/features.md#talk-note", ".devbook/domain/inbox/domain.md#note", ".devbook/domain/inbox/features.md#notes", ".devbook/domain/work/context.md", ".devbook/domain/work/context.md#story-points-a-week", ".devbook/domain/work/context.md#clear-my-day-overnight", ".devbook/domain/work/context.md#iteration-length", ".devbook/domain/work/context.md#two-week-start", ".devbook/domain/work/domain.md#iteration", ".devbook/domain/work/domain.md#my-day", ".devbook/domain/work/domain.plan.md#plan", ".devbook/domain/work/features.plan.md#syncing-the-plan-between-devices", ".devbook/domain/work/features.plan.md#carrying-the-pace-with-the-person", ".devbook/domain/work/features.task.md#multi-device-sync", ".devbook/domain/work/features.task.md#my-day", ".devbook/domain/work/requirements.task.md#my-day"]
c4: [backlog.desktop.sync, backlog.desktop.work, backlog.desktop.inbox, backlog.mobile, backlog.cloud]
c4-touches: [backlog.desktop.repositories, backlog.cloudDb, github]
```

A small thing that follows the person between devices travels as one whole document on the
`/tasks` feed, under a kind token of its own. The later stamp wins the document, and the service
never looks inside it. Each kind below says what its document holds and who writes it.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built. The notes (§8) were still
proposed in the record they come from, and this record takes them over as built. A **local**
decision; every bare ADR number below means the local one.

## Context

```meta
```

This record merges ADR 0018 (the roadmap plan and the pace), 0021 (the repository registry and
the GitHub accounts), 0025 (notes), 0032 (the My Day preferences) and 0036 (the iteration
settings). ADR 0087 holds the replica, its precedence rule and the first such kind, the capture.

**What a person set on one device was missing on the next.** The roadmap stayed on one PC. A
repository bound to the work account went out as the default account on another and came back a
404. Two-week iterations read as Week on the second desktop.

**The feed can carry such a document without a change to the service.** It needs an id, a stamp
and one string, and a task-shaped document has all three.

## Decision

```meta
```

### 1. One document per kind, task-shaped and opaque to the service

```meta
```

`WholeDocumentChange.Of` builds the document of a kind that has one document per person:

| Field | Value |
| --- | --- |
| `Id` | A constant, the same literal on every device. It never changes, because a changed id forks the document. The owner partition keeps two people apart. |
| `UpdatedAt` | The stamp of the stored copy |
| `DeletedAt` | Never set. A cleared plan is an empty plan, saved and sent like any other. |
| `Task.Type` | The kind token (`TaskFeedKinds`), which is not a task type |
| `Task.ContentMd` | The stored JSON, verbatim |
| `Task.Title` | A name for the activity log |
| `Task.Status`, `Task.Priority` | `draft` and `medium` |
| Everything else | Empty or null, so no list ever picks the document |

- **The service does not change for a new kind.** No route, container, index or Bicep changes,
  and the inbox listing still filters on `capture`. It knows one other token, `note`, to release
  a note's files (ADR 0087 §9).
- **A key a build does not know rides along.** A copy is stored verbatim and never serialised
  again on intake.
- **The phone makes no task of any of them.** `TaskFold.NotTasks` names every kind. The phone
  reads notes (§8), the My Day preferences (§9) and the plan, for the plans on My Day (ADR 0072
  §8). It also keeps the goals, the impediments and the stand-up context (ADR 0035 §8). It keeps
  nothing of the pace, the registry, the accounts or the iteration settings.
- **Two things a person changes apart are two documents.** Under last write wins, a pace changed
  on one PC and a plan edited on another would otherwise overwrite each other.

### 2. The stamp decides, through a port the owning module answers

```meta
```

**Every store stamps its own change**, past the stamp it replaces, so a stamp never goes back.

**Pull.** `TaskFeedMerge` routes each document by its kind to a port of the module that owns it
(ADR 0085 §11), before it looks at a local task. The port decides by stamp alone:

| Inbound copy | Outcome |
| --- | --- |
| A later stamp | **Taken** whole, stored at the inbound stamp. Not announced as a local change, so it is not pushed back. The screens that read it redraw. |
| An equal stamp | **Echo**: nothing is written |
| An older stamp | **Refused** |
| Content that does not parse | **Unreadable**: the local copy stays |

A head without the port counts the document Skipped, and its cursor moves on. A capture or a note
is held instead: it stays on the replica, uncounted.

**Push.** A document goes out when its stamp is later than the one this device last had accepted
for that kind (`TaskSyncState.DocumentWatermarks`). The replica refuses a stale copy (ADR 0087
§5).

**A device that never set it sends nothing.** No stored copy means no document. So a newly paired
device takes the person's value and never replaces it with a default.

**A file from before the stamps is stamped once**, from its last-write time, because that is when
the person last changed it. This holds for the pace, the registry and the accounts.

### 3. A head that learns a kind replays the feed once

```meta
```

A build that did not know a kind moved its cursor past the documents of it. The first build that
does know it forgets the pull cursor once. Rows already held fold to the same result.

- **A desktop** does this for the My Day preferences, the goals, the impediments and the iteration
  settings, where the head has the port. It records the kind in `TaskSyncState.FeedReplays` in the
  same save.
- **The phone** does it when its file has no table yet for the My Day preferences or the plan.

### 4. The roadmap plan

```meta
```

Kind `work-plan`. The content is the plan row of `backlog.db`: the items, the milestones and the
band colours in one JSON document. Documents written before 2026-12-02 carry `roadmap-plan`, and
that token is still read (ADR 0085 §4).

- **The plan travels whole**, so merging two plans can never create a dependency cycle.
- **The roadmap waits for a pull before its first read** when the device is online. A re-projected
  date is a save. Without the wait, a device that opens the roadmap in the morning could overwrite
  an edit the other PC made.
- **A save that moves nothing is not written**, so two devices with the same tasks and pace
  converge.

### 5. The planning pace

```meta
```

Kind `planning-pace`. The content is `planning-velocity.json`: the story points a week, the
chosen source, the pair per repository alias, and the working week (ADR 0019).

- **The pace travels because the plan does.** Every effort-placed item is projected again at the
  pace. Two devices with different paces would redraw the same items to different dates, and the
  plan would change hands on every load.
- **Measured paces do not travel.** Each device counts them from the finished work it holds.
- **A repository without a pair** reads the global pace.

### 6. The repository registry

```meta
```

Kind `repository-registry`. The content is `{root}/config/repos.json`: the repository rows with
their id, alias, hue, account binding and shared options, the rename record and the removal
record.

- **The machine's half stays.** The clone directory, the token and the devbook folder overrides
  live in the per-user `github.json`, keyed on the id that travels with the row.
- **Renames and removals travel inside the document.** A repository removed on one device stays
  removed on the others, and the start-up reconcile does not register it back.
- **A later option on a row rides the same document**, as the archived flag does (ADR 0029).

### 7. The GitHub accounts

```meta
```

Kind `github-accounts`. The content is one entry per account, with exactly four fields: `login`,
`displayName`, `host` and `apiEndpoint`. **No token and no credential kind ever enters the
document.** They are facts about one machine.

A taken copy sets the account list:

- A login this machine holds takes the inbound name, host and endpoint, and keeps its own
  credential.
- A login it does not hold is added with the GitHub CLI as its credential. It works at once where
  `gh` is signed in as that login. Elsewhere Settings shows that the credential is missing.
- A login the document no longer lists is removed, with its local credential. Bindings that name
  it stay, and show as unsatisfied.

**A binding this machine cannot satisfy fails and names the login.** It never falls back to the
default `gh` account. A registry can arrive before the accounts, so a pulled binding may name a
login that is still on its way. A person can bind only to an account they see.

### 8. Notes

```meta
```

Kind `note`, one document per note under the Inbox item's id. Meetings and journals are notes
with a kind of their own and travel the same way. A note is written by a desktop and by the
phone, and it has a tombstone.

- **The task feed, not the inbox route.** A capture is one-way: the desktop acknowledges it away
  and the phone forgets it. A person keeps writing a note, from either side.
- **The phone folds and pushes.** It folds notes into its own `note_view`, with its own cursor;
  the later stamp wins and a tombstone hides the row. An edit waits in the outbox under the kind
  `note`, which uploads the new files and then posts the whole document. The phone never archives
  a note, so it never pushes a tombstone.
- **The desktop pushes by a flag, not a watermark.** `InboxItem.NotePushPending` marks a note
  changed here and not yet sent. A watermark would skip or repeat notes, because a stamp may come
  from the phone's clock. A desktop edit is stamped past the copy it replaces, and a note that was
  only pulled is never sent back.
- **Archiving or deleting owes a tombstone** through the acknowledgement outbox. A phone edit that
  arrives later makes it owed again, under a later stamp. The id of a deleted note is kept, so no
  copy makes it again.
- **A capture never becomes a note.** `ReceiveCaptureCommand` ignores a capture's claim to be a
  note, a meeting or a journal, so the one-way and the two-way path never meet on one item.

### 9. The My Day preferences

```meta
```

Kind `my-day-preferences`. The content is `my-day-preferences.json`, which holds one switch today:

```json
{ "updatedAt": "2026-10-15T08:00:00Z", "clearsOvernight": false }
```

- **The default is to clear overnight**, on a device that holds no document.
- **Only a desktop writes it.** The phone keeps it and shows no switch.
- **The phone saves it with the page it came on**, in one row beside `task_view` and in the same
  write as the cursor, so a pull cut short cannot lose it.
- **One rule serves both heads.** `Includes(stamp, completedOn, today, clearsOvernight)` sits in
  Work's published assembly. What it decides is Work's
  ([My Day](../../domain/work/requirements.task.md#my-day)). A carried task has no agenda slot
  today, because its slot belongs to the day it was picked for.
- **The switch changes how a stamp is read, never the stamp.** Turning it back on restores
  today's list at once, and no task churns the feed.

### 10. The iteration settings

```meta
```

Kind `iteration-settings`. The content is `iteration-settings.json`:

```json
{ "updatedAt": "2026-10-20T08:00:00Z", "length": "two-weeks", "twoWeekStart": "2026-10-19" }
```

- **The length and the start travel together.** Two devices with one length and two starts would
  show different windows.
- **Only a desktop writes it.** The phone reads the iteration from the `stand-up-context` document
  a desktop writes (ADR 0035 §8).
- **A length this build does not know** is kept and reads as Week.
- **Two copies at the Unix epoch converge.** Earlier builds seeded the file from a per-device
  value at that stamp, and the feed still holds such copies. At that stamp alone, an equal stamp
  with other content is taken, so both desktops end on the copy the feed holds.

### 11. The kinds other records decide

```meta
```

| Kind | Decided in |
| --- | --- |
| `capture` | ADR 0087 §7 |
| `goal`, `impediment`, `impediment-edit`, `stand-up-context` | ADR 0035 §8 and §9 |
| `event-attachment-request` | The Events module. A command, retired once a desktop applied it. |
| `sprint-series` | Retired with the sprints (ADR 0035). It is read and dropped. |

A new kind takes §1 to §3 as they stand and gets a section here, or a row when another record
decides it.

## Why

```meta
```

- **A setting is made once.** A binding, an account, a pace or an iteration length set on one PC
  holds on every paired device.
- **A new kind costs no deploy.** It works against the service that is running.
- **One path, one rule.** Every kind with one document per person has the same four outcomes and
  the same push.

## Rejected

```meta
```

| Option | Why not |
| --- | --- |
| A container and route per kind | A cleaner shape, for a schema, a route and a deploy per kind. Remarks took it because their fields do not fit a task (ADR 0087 §8). |
| Merging per item, per repository or per account | Stamps and tombstones per row, and a cycle check over a merged plan, for documents that rarely change on two devices at once. |
| One document for several kinds | Two unrelated changes would overwrite each other, and the kinds have different owners. |
| A setting kept per device | What the owner reported as wrong, for the accounts and for the iteration. |
| The registry in a file-synced folder | ADR 0087 tells the person to keep the root on a local disk. |
| Exporting and importing the accounts | The person has to remember it on every change. |
| Syncing a token, even encrypted | The replica would hold a credential to GitHub. |
| Falling back to the default account | That is how a call left as the wrong identity. |
| Notes through the inbox route | That route is one-way. |
| Stamping a carried task to today | Every device would write every unfinished task each morning, and the day it was picked would be lost. |
| A second phone pull for one small document | It pages the whole feed twice. |
| The iteration as a field of `stand-up-context` | Every desktop writes that document as a reading for the phone, so it cannot carry a choice. |

## Consequences

```meta
```

- **Concurrent changes keep the later one.** The window is the seconds between a save and its
  push, plus the time a device is offline. The first sync of a PC with a plan of its own takes the
  newer plan whole, with no warning.
- **Removing an account removes it everywhere**, with any token pasted for it on another PC.
- **An older build can narrow a document.** It stores a newer copy verbatim, but drops the keys it
  does not know when the person edits there.
- **An older desktop that does not know a kind skips it.** An older phone can show an unknown
  document as a task row until it is upgraded.
- **The documents are task-shaped without being tasks.** Their size and shape are opaque to the
  service, and a Cosmos item is capped at 2 MB.
- **A root in a file-synced folder delivers the registry twice.** The stamp makes the two agree,
  and the hazard of ADR 0087 §15 stands.

## Open question

```meta
```

**How a note's files reach the phone.** The phone uploads a note's files and the desktop fetches
them. Nothing brings the files of a note made or edited elsewhere down to the phone.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for what rides the task feed, merging ADRs 0018, 0021, 0025, 0032 and 0036. | Plan `backlog-solution-refactor`. |
| 2026-12-02 | The plan is written as `work-plan`; `roadmap-plan` is still read. | The Roadmap context merged into Work (ADR 0085 §4). |
| 2026-11-19 | A per-device iteration length no longer seeds the file. | Every install had already seeded it. |
| 2026-10-20 | The iteration settings (was ADR 0036). | A two-week iteration set on one PC read as Week on the other. |
| 2026-10-15 | The My Day preferences, and the phone keeps them (was ADR 0032). | A switch on one machine would split My Day. |
| 2026-10-12 | Notes sync both ways (was ADR 0025). | A talk note was a capture the phone could not show again. |
| 2026-10-05 | The repository registry and the GitHub accounts (was ADR 0021). | Calls for a bound repository went out as the default account. |
| 2026-10-01 | The working week joins the pace. | Placement reads it (ADR 0019). |
| 2026-09-29 | The roadmap plan and the planning pace (was ADR 0018). | The roadmap did not follow the person between PCs. |
