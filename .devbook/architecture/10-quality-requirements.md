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
each. The same limit holds while the Calendar or the Insights window is idle, opens or draws its page.

### Devbook and Brain windows

```meta
```

**Met on 2026-12-28.** Before the Devbook and Brain windows moved to the served page, one of ten
comparisons was over the limit: a press while the Behaviour page was drawn, by 398 milliseconds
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

- **When a page opened,** the presses were spread over its first 1.5 seconds. In the last row they
  were spread over the first 0.3 seconds, because the page is drawn in about that time.
- **Measured on** Debug builds of `f29d58b90` and `b2cbe3dda` with 2,000 tasks, on an AMD Ryzen 9 9950X3D with 64 GB of memory and
  Windows 11 Pro. The two builds took turns, in the order before, after, after, before.
- **The runs are noisy:** the slowest press with no other window differs by up to 160 milliseconds.
- **Memory:** the served page costs up to about 70 MB while a page is open, and nothing measurable while
  the window is idle. With the Behaviour page open, the app and its WebView2 processes held 1,162 MB
  against 1,094 MB before. These are medians of three starts with garbage collection set to run often.
  With normal settings, the same case differs by up to 1.4 GB between starts, in both builds.
- **Not met on 2026-12-26:** the Behaviour page was 408 and 653 milliseconds over. A press took about
  1,200 milliseconds then, before the list was made faster.

### Calendar and Insights windows

```meta
```

**Met on 2026-12-29 while either window is idle or draws its page, and not met while one opens.**
Drawn in process, each window was over the limit in at least one case, so both now show the served page.
"Before" is in process. Each cell gives two runs of 30 presses, in milliseconds, as above.

| Other window | Median before | Median | Slowest before | Slowest | Above, before | Above |
| --- | --- | --- | --- | --- | --- | --- |
| None | 346 / 311 | 362 / 347 | 400 / 1,396 | 596 / 624 | | |
| Calendar, idle | 348 / 315 | 337 / 363 | 1,033 / 496 | 553 / 574 | 633 / -900 | -43 / -50 |
| Calendar, opening | 388 / 335 | 431 / 392 | 809 / 916 | 1,046 / 939 | 409 / -480 | 450 / 315 |
| Calendar, its first draw | 391 / 305 | 362 / 353 | 590 / 709 | 567 / 708 | 190 / -687 | -29 / 84 |
| Calendar, another month drawn | 273 / 256 | 263 / 270 | 1,415 / 467 | 509 / 432 | 1,015 / -929 | -87 / -192 |
| Insights, idle | 345 / 306 | 324 / 340 | 826 / 416 | 593 / 572 | 426 / -980 | -3 / -52 |
| Insights, opening | 900 / 669 | 373 / 406 | 2,384 / 1,981 | 981 / 721 | 1,984 / 585 | 385 / 97 |
| Insights, its first draw | 1,862 / 1,765 | 390 / 420 | 2,394 / 2,781 | 572 / 628 | 1,994 / 1,385 | -24 / 4 |
| Insights, every tab drawn again | 1,826 / 1,423 | 325 / 334 | 3,164 / 2,232 | 438 / 462 | 2,764 / 836 | -158 / -162 |

- **Serving fixed Insights' drawing.** In process, Insights held up nearly every press for as long as it
  drew, by more than a second at the median.
- **Serving did not measurably help the Calendar.** Its one repeated delay was its opening, and that
  stayed. Its medians did not improve.
- **Opening is still over:** by 450 and 315 milliseconds for the Calendar, and by 385 in one of two runs
  for Insights. Every press over the limit came within 0.15 seconds of the window's button. The app
  then creates the window and its WebView2 on the UI thread, which serving the page does not change.
  That step was not timed on its own.
- **One slow press decides a run.** In the second run before, one press with no other window took 1,396
  milliseconds and the next slowest 384, so that run's differences read far too low. The single slow
  presses beside an idle window and another month look like the same pause: the next slowest there was
  419 or less.
- **How each case was timed:** the presses were spread over the first 1.5 seconds after the Calendar's
  button and the first 2.5 seconds after Insights'. For the first draw they were spread over 0.4 seconds
  from when the window's page existed, and for drawing again over 0.3 seconds. The first opening of each
  window after a start is left out: a press then took 812 to 1,064 milliseconds in both builds.
- **Measured on** Debug builds of `97f169517` and `8ff5c1750` with 2,000 open tasks, on the machine named
  above. Both runs of the first build came before both of the second, and the slowest press with no other
  window was about 200 milliseconds slower in the second build's runs. Against the first build's 400, the
  served first draws would be over, by 308 milliseconds for the Calendar and 228 for Insights. The
  sessions were made up and GitHub was not signed in, so Insights drew no GitHub or cost figures.

These scenarios should be reviewed once MVP scope per domain and per channel is
defined (see `.devbook/architecture/11-risks-and-technical-debt.md`).

