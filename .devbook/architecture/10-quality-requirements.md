# 10. Quality Requirements

```meta
related: [".devbook/architecture/01-introduction-and-goals.md#quality-goals"]
```

The target values are indicative and need validation against real usage.

## Quality Scenarios

```meta
```

| # | Quality attribute | Scenario | Target |
|---|---|---|---|
| Q1 | **Availability (offline)** | Network is unavailable; user captures, triages, edits backlog, browses knowledge, and views monitoring. | All core workflows succeed with no cloud calls. |
| Q2 | **Credential privacy** | Cloud service and its database are inspected. | No YouTube / email / website credentials are present anywhere in the cloud. |
| Q3 | **Capture friction** | User captures an item on the phone while offline. | Item is stored locally in ≤1 interaction and auto-flushed when online. |
| Q4 | **Sync latency** | Desktop pushes a state change; phone is online. | Phone reflects the change on next pull; GitHub webhook reaches desktop within ~5s. |
| Q5 | **Sync reliability** | A sync POST fails or times out. | Item enters `SyncFailed`, retries with exponential backoff (max 5), and self-heals without data loss. |
| Q6 | **Conflict handling** | Same item edited on two devices. | Edits resolve last-write-wins; new items never overwrite; conflicts are surfaced for manual review. |
| Q7 | **Operational cost** | Cloud service under normal personal load. | Runs on a single Container App instance; TTL cleanup keeps storage bounded. |
| Q8 | **Search performance** | Full-text search across all domains on the desktop. | Returns from the local devbook SQLite database with no cloud round-trip. |
| Q9 | **Portability** | Same domain data accessed at workspace, repo, and project scope. | The dot-folder contract (`.inbox/`) and each repository's `.devbook/` resolve consistently at every scope. |

- **Q9:** The Brain is one folder per user outside every repository (local ADR 0092 §1 and
  §9), so it has no per-scope copy.

## The Quality tab reopens without reading its claims

```meta
tests: [count:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityStoreTests.A_second_open_reads_no_claim_again, count:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityStoreTests.A_chapter_that_moved_is_read_again, count:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityStoreTests.A_trace_of_another_commit_is_read_again_and_the_same_trace_is_not, count:dotnet:Backlog.Desktop.UI.UnitTests.DevbookQualityStoreTests.The_folders_moving_forgets_every_reading]
related: [.devbook/domain/devbook/features.md#the-quality-tab]
```

A reader opens a repository's Quality tab a second time, with no chapter and no
trace changed since the first. The claims are read once per repository, trace and
set of files: the second open reads none, and a chapter or a trace that moved costs
one read.

These scenarios should be reviewed once MVP scope per domain and per channel is
defined (see `.devbook/architecture/11-risks-and-technical-debt.md`).

