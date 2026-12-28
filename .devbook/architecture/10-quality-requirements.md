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

**Met on 2026-12-28,** also before the Devbook and Brain windows moved to the served page
([local ADR 0098 §10](adr/0098-the-desktop-shell-stack-view-switch-and-windows.md#10-the-surfaces-are-served-as-web-pages-opened-by-open_window-and-backlog)).
Each cell gives two runs of 30 presses, in milliseconds. The last two columns are the slowest press
above the slowest with no other window; a minus means it was faster.

| Other window | Median before | Median | Slowest before | Slowest | Above, before | Above |
| --- | --- | --- | --- | --- | --- | --- |
| None | 500 / 403 | 506 / 307 | 805 / 739 | 899 / 805 | | |
| Devbook, idle | 512 / 466 | 495 / 402 | 731 / 802 | 755 / 814 | -74 / 63 | -144 / 9 |
| Devbook, opening chapter 5 | 327 / 305 | 323 / 286 | 463 / 495 | 432 / 747 | -342 / -244 | -467 / -58 |
| Devbook, opening Work's Behaviour page | 325 / 312 | 312 / 302 | 819 / 739 | 611 / 712 | 14 / 0 | -288 / -93 |
| Brain, idle | 562 / 427 | 458 / 408 | 777 / 754 | 1,017 / 726 | -28 / 15 | 118 / -79 |
| Behaviour page, press while it is drawn | 609 / 516 | 471 / 415 | 932 / 1,137 | 994 / 902 | 127 / 398 | 95 / 97 |

- **What the served page changed:** only the press that lands while the page is drawn. One of its two
  runs was over the limit before, and neither is now.
- **When a page opened,** the presses were spread over its first 1.5 seconds. In the last row they
  were spread over the first 0.3 seconds, because the page is drawn in about that time.
- **Measured on** a Debug build with 2,000 tasks, on an AMD Ryzen 9 9950X3D with 64 GB of memory and
  Windows 11 Pro. The two builds took turns, in the order before, after, after, before.
- **The runs are noisy:** the slowest press with no other window differs by up to 160 milliseconds.
- **Memory:** the served page costs up to about 70 MB while a page is open, and nothing measurable while
  the window is idle. With the Behaviour page open, the app and its WebView2 processes held 1,162 MB
  against 1,094 MB before. These are medians of three starts with garbage collection set to run often.
  With normal settings, the same case differs by up to 1.4 GB between starts, in both builds.
- **Not met on 2026-12-26:** the Behaviour page was 408 and 653 milliseconds over. A press took about
  1,200 milliseconds then, before the list was made faster.

These scenarios should be reviewed once MVP scope per domain and per channel is
defined (see `.devbook/architecture/11-risks-and-technical-debt.md`).

