# ADR 0010: A backup is the database committed to a GitHub repository, one way, on a schedule

```meta
date: 2026-12-10
related: [".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync", ".devbook/architecture/11-risks-and-technical-debt.md", ".devbook/architecture/tdr/0027-the-backups-sha-lookup-sends-the-default-media-type.md", ".devbook/arc42/adr/0024-claude-code-telemetry-arrives-on-the-mcp-listener.md", ".devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md", ".devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md", ".devbook/arc42/adr/0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md", ".devbook/domain/work/features.task.md#backup-to-a-repository"]
c4: [backlog.taskStore, github]
```

## Status

Accepted, and built: `BackupWorker` in `Backlog.Infrastructure.FileSystem`, the
`CommitFileAsync` operation on the GitHub client, and the Backup block of the
Storage settings tab landed together on 2026-09-16.

A **local** decision, numbered in the local sequence — not to be confused with
inherited ADR 0010 under `.devbook/arc42/adr/guidelines/`, which is about observability.
Every reference below to a local ADR by bare number means the local one.

## Proposed

```meta
```

**The candidate choice: the copy also leaves out `claude_api_requests`.** This is the request
log of local ADR 0024 §4. The backup worker empties that table in its temporary copy beside
the journal's tables, then runs `VACUUM`, before it reads the bytes. The live database keeps
every row. The standing choice, "The copy leaves the change journal out", names the journal
alone.

**A standing ceiling: the copy stays under GitHub's 100 MiB file limit.** GitHub blocks a file
over 100 MiB, and the Contents API serves no file above 100 MB
([Get repository content](https://docs.github.com/en/rest/repos/contents?apiVersion=2022-11-28#get-repository-content)).
What keeps the copy under it is the rule this choice applies a second time. A table that
grows with use and holds only this machine's records stays out of the copy, unless a
decision record keeps it in and shows its size against the limit. Today those tables are the
journal (local ADR 0071 §6) and the request log. What stays in is the backlog itself.

**Why.** The 2026-11-25 measurement (local ADR 0071, History, 2026-11-25) found a copy of
87,158,784 bytes (83.1 MiB), with the journal already out. About 80 MiB of it was the request
log: 176,260 rows in 41 days, about 4,260 a day, roughly 1.93 MiB a day, and nothing deletes
from it. At that rate the copy passes 100 MiB within about nine days of the measurement.
From then on GitHub refuses every backup.

**Size budget at today's rate.** The figures take 1.93 MiB a day of request log and about
3.1 MiB for the rest of the copy, which grows only with the backlog.

| Choice | Copy after 90 more days | Copy after 365 more days |
| --- | --- | --- |
| Standing: the request log travels | about 257 MiB | about 788 MiB |
| A. Keep 90 days of rows | about 177 MiB | about 177 MiB |
| A. Keep 50 days of rows | about 100 MiB, at the limit | about 100 MiB, at the limit |
| **C. Leave the table out (proposed)** | **about 3.1 MiB** | **about 3.1 MiB** |

Under C the upload is about 4.1 MiB, because base64 carries 4/3 of the file. The Backup
card warns at 80 MiB encoded, about a 60 MiB copy, so C leaves room for the backlog to grow
nearly twentyfold. The figure does not move with how much Claude Code a person runs.

**What each consumer still answers.** Every reader that prices a run takes its sessions'
stored requests where they answer, and otherwise the run's tokens at the person's prices
(`DeliveryRunPricing`). A missing row turns a cost into that estimate; it does not remove it.
The live table keeps every row, so no window applies on the machine (local ADR 0024).

| Consumer | Window it reads | On this machine | After a restore from a backup |
| --- | --- | --- | --- |
| Session page costs | Any session, any age | Unchanged | Estimate for sessions before the restore |
| Run and stage costs, Delivery economics | 30 or 90 days, and earlier runs for baselines | Unchanged | Estimate for runs before the restore |
| Share of the week, weekly limit | 35 days | Unchanged | Counts only requests since the restore, until 35 days pass |
| `list_run_usage`, `weekly-cost-analysis` | 7 days by default, up to 366 | Unchanged | Estimate for runs before the restore |

The share of the week prices no run, so it has no estimate to fall back on. A restore onto
another machine loses less than the table suggests. Delivery runs and session records are
files outside `backlog.db`, which this record does not back up, so no restored row would
have a run or session to join.

**Considered and lost.**

- **A. Retention: delete rows older than N days, in the live table and so in the copy.** The
  copy stays under the limit only while N is at most about 50 days, and under the card's
  warning only up to about 29. The consumers read up to 30, 35, 90 and 366 days, so the
  economics page at 90 days and `list_run_usage` beyond N fall back to estimates on the
  machine itself. GitHub's limit would set the window, not what the reports need, and heavier
  use shortens it. Local ADR 0071 rejected the same trade for the journal.
- **B. Roll-up: raw rows for W days, then totals.** The raw rows face the same arithmetic as
  A, so W is still at most about 50 days. The stage split and run spans need per-request
  timestamps, which daily totals lose, and every consumer would read two shapes. It is the
  largest build for a bound no better than A's.

**What C gives up.** The request log is lost with the machine. It is cost history, not
backlog data, and no other device holds it, since it does not replicate either.

**Built later, by a flow-code run.** A step the Sessions context owns empties the table in
the copy, so the table stays Sessions' own (inherited ADR 0014 under
`.devbook/arc42/adr/guidelines/`).

## Context

**The Storage tab has carried a "backup repository" field that backed nothing
up.** `WorkspaceSettingsStore.RootRepository` was "optional GitHub
repository metadata for future backup", and the screen said so. Nothing read it.

**The backlog has no copy anywhere but the machine.** Local ADR 0003 made it one
SQLite file, and the multi-device replica local ADR 0005 designed is built but
not in service — nothing is provisioned in Azure, and the feature flag is off by
default. R9 in `11-risks-and-technical-debt.md` records what happened to the one
person who tried to get a copy through a file-sync folder: eleven conflicted
databases and silently reverted edits. So the honest state was: a single file,
on a single disk, with a settings field that promised a backup and delivered a
warning not to make one the only way anybody could.

**Local ADR 0006 already asks for one.** Its migration mechanism names "a backup
taken before the first destructive statement" as a requirement of any versioned
migration, and records that no backup is taken today.

**The pieces were all there.** The app already commits files to GitHub through
the Contents API (`GitHubClient.UploadFileAsync`, for feedback screenshots), it
already resolves a credential for a repository — the signed-in `gh` account, or
a token the person bound — and it already copies the database consistently
through SQLite's backup API when it moves the root. What was missing was a
decision about what a backup *is*.

## Decision

**A backup is one consistent copy of `backlog.db`, committed to a GitHub
repository the person names, at the fixed path `backlog/backlog.db` on that
repository's default branch.** Every backup replaces the file at that path; the
repository's history holds every earlier one, which is what a repository is for.

**The database and only the database.** Not the inbox folder, not the repository
registry beside it, not any cache. Local ADR 0003 makes the database the whole of
the backlog — "backing up or moving a backlog is one file to copy" — and a
restore is therefore one file put back where `WorkspaceSettingsStore.DatabasePath`
says it belongs. Anything beside it is either the app's own bookkeeping, which is
worthless on another machine and says so in its own doc comments, or content a
person keeps there for their own reasons, which is theirs to back up.

**Taken through the backup API, never by reading the file.** In WAL mode the
file on disk is behind whatever the write-ahead log still holds; a raw read is a
database missing its newest writes. The worker copies into a temporary file
through `SqliteDatabaseFile.CopyTo` — the same call `TryMoveRoot` makes for the
same reason — reads that, and deletes it.

**The copy leaves the change journal out.** Before reading the copy, the worker empties
its `revisions` and `change_sets` tables and runs `VACUUM` on it (local ADR 0071 §6). The
live database keeps its journal, and a restored backup has no change history.

**An unchanged database makes no commit.** The Contents API reports the blob id
of what it holds, and that id is git's own SHA-1 over the bytes, so the worker
computes it locally and asks GitHub once: equal means nothing is uploaded and
nothing is committed. A daily schedule over a backlog nobody touched at the
weekend produces no weekend commits.

**One way, by construction.** Nothing in the app reads the repository back into
the folder. A backup that came home on its own would be file sync under another
name, and R9 is what that did. Restoring is a person's decision, made by hand,
and the settings copy says so.

**Scheduled in local time, with a catch-up.** The schedule is off, daily at a
time, or weekly on a day at a time, and lives beside the repository in
`settings.json` because they are one decision. The worker arms a one-shot timer
for the next slot and re-arms after every run; a slot that went by while the app
was closed is taken shortly after the next start. A schedule that has never run
owes nothing until its first slot — the button is what asks for a backup now.

**A worker, not a hosted service, and not a settings-screen timer.** Shaped on
`TaskSyncWorker` for the reasons that record gives: MAUI has no generic host, and
a loop that only existed while the Storage tab was open would miss every slot it
was set for. Both desktop heads resolve it once after `Build()`.

## Consequences

- The Storage tab's "Backup repository" block becomes a Backup block: the
  repository, the schedule, a "Back up now" button, and one status line that
  answers "is my backlog safe?" — the last backup and its outcome first, the next
  slot second.
- What the last backup did is kept in `backup-state.json` beside the per-user
  settings, never under the root — the same placement `FileTaskSyncStateStore`
  argues for — so the line under the button survives a restart.
- The GitHub client gains `CommitFileAsync`, an upsert that names the blob it
  replaces, and `GitHubException` gains the HTTP status GitHub answered with, so
  "not committed yet" can be told from "no such repository" without parsing a
  sentence meant for a person. Both transports set it.
- The Contents API caps a file at 100 MB and carries it base64-encoded in one
  request. A backlog that outgrows that will be refused with GitHub's words on
  the status line; it is not a case this record designs for.
- `CommitFileAsync` reads the existing blob's `sha` with a GET that sends the default media
  type. GitHub supports that media type only for a file of 1 MB or less, and between 1 and
  100 MB only the raw or object media types
  ([Get repository content](https://docs.github.com/en/rest/repos/contents?apiVersion=2022-11-28#get-repository-content)).
  Every realistic copy is in that range, so the lookup rests on undocumented behaviour.
  [TDR 0027](../tdr/0027-the-backups-sha-lookup-sends-the-default-media-type.md) records the
  debt and its remedy.
- The credential is whatever the app already resolves for that repository —
  the `gh` login, or a bound account's token. A private backup repository the
  signed-in account cannot write to fails the same way any other write does,
  with GitHub's reason on the line. Nothing about credentials changes.
- Local ADR 0006's "a backup before the first destructive statement" is now
  something a person can have taken; it is still not something the migration
  mechanism takes for them.

## Alternatives considered

- **An export in the entry-text grammar (local ADR 0007) instead of the binary
  database.** Diffable and mergeable in git, and readable without the app. Rejected
  for a *backup*: the grammar is the content, not the store — it does not carry
  the Inbox tables, the roadmap plan, `updated_at`/`deleted_at`, or anything the
  replica needs — so a restore would be an import that loses exactly what a
  backup exists to keep. It stays the right shape for an export, which is a
  different feature.
- **Date-stamped file names.** The `FeedbackReporter` precedent, and it would
  have avoided the sha lookup. Rejected because the repository would grow one
  full database per slot forever with nothing to prune it, and "which one is
  current?" would be a question the file listing had to answer. A fixed path with
  history is the same set of copies, named by git.
- **A dedicated branch.** Rejected: a person who points this at their notes
  repository wants the backup where they can see it, and a folder of its own is
  enough to keep it from landing beside their README.
- **The sync replica as the backup.** It is the right long-term answer for the
  reconciliation problem, and it is unprovisioned. This record does not wait for
  it and does not compete with it: a replica is a live copy that comes back; a
  backup is a dead copy that does not.

## Open questions

- **Everything beside the database.** The inbox folder's captured files and the
  registry are outside this record. If they ever join, they join as a second
  decision, not as an expansion of "one file".
- **Restore from the app.** Deliberately absent. If it is ever offered it needs
  its own record, because it is the one-way property above being given up on
  purpose.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-10 | Proposed: the copy also leaves out `claude_api_requests`, the request log of local ADR 0024, and stays under GitHub's 100 MiB limit as a standing ceiling. Retention (A) and a roll-up (B) were considered and lost. The `sha` lookup's media type is recorded as TDR 0027. | The request log was about 80 of the copy's 83.1 MiB and grows 1.93 MiB a day (local ADR 0071, History, 2026-11-25). |
| 2026-11-30 | The backup copy leaves the change journal of local ADR 0071 out: `revisions` and `change_sets` are emptied and the copy vacuumed before it is read. A restored backup has no change history. | 90 days of journal take the file past GitHub's 100 MiB limit (local ADR 0071, History, 2026-11-25). |
| 2026-09-16 | A backup is one consistent copy of `backlog.db`, committed one way, on a schedule, to `backlog/backlog.db` in a repository the person names. | The backlog had no copy anywhere but the machine. |
