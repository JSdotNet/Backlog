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

## A press on a task draws its detail within one second with 2,300 rows in the list

```meta
tests: [count:dotnet:Backlog.UI.Components.UnitTests.TaskListTests.Drawing_a_list_never_asks_what_its_rows_copy, count:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPaneFocusRedrawTests.A_focus_move_that_keeps_the_entry_open_does_not_redraw_the_list]
related: [.devbook/domain/work/features.task.md#copy-as-a-runnable-paste, .devbook/design/interaction-guidelines.md#task-rows]
```

A person presses a task in the desktop app's Tasks view, with no other window open. Every press draws
the task's detail within 1,000 milliseconds with about 2,300 rows in the list, and within 200
milliseconds with the finished tasks folded.

**Met on 2026-12-28.** Each cell gives two runs, in milliseconds.

| List | Rows | Median before | Median | Slowest before | Slowest |
| --- | --- | --- | --- | --- | --- |
| Finished tasks folded | 141 | 124 / 113 | 87 / 71 | 184 / 192 | 183 / 122 |
| Finished tasks unfolded | 2,338 | 2,367 | 745 / 516 | 2,571 | 866 / 662 |
| 2,000 open tasks | 2,000 | 1,372 / 1,271 | 546 / 562 | 1,853 / 1,971 | 650 / 689 |

- **What keeps it fast:** a row off the screen is neither laid out nor painted. A row builds its copy
  text only when Copy is pressed, and a focus move draws the list again only when it closes the
  open task.
- **What still grows with the list:** each press draws every row again in .NET. All rows stay
  in the page, because find, dragging, and keyboard focus reach rows off the screen.
- **Measured on** an optimised build in the Debug configuration, with an AMD Ryzen 9 9950X3D, 64 GB of
  memory, and Windows 11 Pro. The first two lists have as many tasks as the workspace in daily use:
  103 open, 2,197 finished, and 38 archived. A run was 30 presses when folded, 12 when unfolded,
  and 15 with 2,000 open tasks. Before the change, the unfolded list had one run.

## Opening a Devbook page delays a press in Work by at most 200 milliseconds

```meta
related: [".devbook/architecture/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#7-each-window-keeps-its-own-view-state-and-a-window-reopens-only-when-remembered"]
```

A person presses a task in the Tasks view while a Devbook window opens a page. The task's detail is
drawn at most 200 milliseconds later than with no other window open, comparing the slowest press of
each.

**Not met on 2026-12-26.** The largest Domain page went over the limit; the largest architecture
page stayed within it. Each cell gives two runs of 30 presses, in milliseconds. Memory is the
private memory of the app and its WebView2 processes, after a fresh start.

| Other window | Median | Slowest | Slowest, above no window | Memory |
| --- | --- | --- | --- | --- |
| None | 1,205 / 1,192 | 1,381 / 1,306 | | 2,375 MB |
| Devbook, idle | 1,174 / 1,175 | 1,687 / 1,536 | 306 / 231 | 2,715 MB |
| Devbook, opening chapter 5 | 1,209 / 1,223 | 1,417 / 1,491 | 36 / 186 | 2,872 MB |
| Devbook, opening Work's Behaviour page | 1,205 / 1,206 | 1,789 / 1,958 | 408 / 653 | 2,764 MB |
| Brain, idle | 1,216 / 1,147 | 1,501 / 1,410 | 120 / 105 | 2,505 MB |

- **Checked again in random order,** 15 presses per case: the Domain page was 364 milliseconds over
  no window, and the idle Devbook window was not slower. Its slow presses above are
  probably noise.
- **Measured on** a Debug build of `85c862ef9` with 2,000 tasks, on an AMD Ryzen 9 9950X3D with
  64 GB of memory and Windows 11 Pro. The processor as a whole was 15 to 20% busy.
- **When a page opened,** the presses were spread over its first 1.5 seconds.

These scenarios should be reviewed once MVP scope per domain and per channel is
defined (see `.devbook/architecture/11-risks-and-technical-debt.md`).

