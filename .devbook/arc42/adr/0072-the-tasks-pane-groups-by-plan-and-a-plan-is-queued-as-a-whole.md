# ADR 0072: The Tasks pane groups by plan, and a plan is queued only as a whole

```meta
date: 2026-12-03
related: [".devbook/design/color-scheme.md#badge-and-chip-tones", ".devbook/domain/work/features.md#search-filter-and-organize", ".devbook/domain/work/features.md#plans-view", ".devbook/domain/work/features.md#my-day", ".devbook/domain/work/domain.md#my-day", ".devbook/domain/work/requirements.md#plans-view", ".devbook/domain/sessions/features.md#start-a-session-from-an-entry", ".devbook/domain/sessions/domain.md#session-request-queue", ".devbook/domain/work/domain.plan.md#roadmap-item", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md"]
c4: [backlog.desktop.work]
c4-touches: [backlog.desktop.sessions, backlog.mobile]
```

The Tasks pane's List layout always shows a rail of plans beside the list, with the
session queue docked on the other side. A selected plan shows by Now, Next and Later,
and the rail's **Without plan** item lists the unplanned entries. A plan is queued only
as a whole, and each of its entries shows
the state the plan's run gives it. A plan can be put on My Day by a My Day date on its
Roadmap Item.

## Status

```meta
```

Accepted and built. The entries of the plan `+plan-first-tasks` built it on
`plan/plan-first-tasks`, which merged into main in PR #2018 on 2026-11-25. The fixes
the plan's final check found follow in PR #2089. The 2026-12-03 amendment of §1–§3,
the rail always shown and the switch gone, is not built yet.

A **local** decision, numbered in the local sequence. The agent change journal is local
ADR 0071, and 0061 is the Events map. Every bare ADR number below means the local one.

The person settled the design on the boards of the design canvas "Plan-based task
list": *Tasks — by plan, with the queue docked*, *Row states — entry ↔ queue*, *Tasks —
flat list, queue docked*, *One plan — dependency waves* and *My Day — plans and tasks
for today*. Its three *Alt* boards are the rejected alternatives below. The My Day
board's *Suggested* group is not part of the decision: My Day shows no suggestions.

## Context

```meta
```

**The list is flat, and most of it is plans.** Of 258 open entries on the design's
sample, 86 belong to a plan. A plan shows only as a chip on the filter bar's tag strip,
so the person reads a plan's progress by pressing its chip and counting rows.

**A plan runs unattended, but its entries can each be queued.** `execute-plan` runs a
plan's prompt entries in nested sessions that ask nothing and land on the plan branch
(ADR 0038, `plugins/backlog-tools/skills/execute-plan/SKILL.md`). An entry of the plan
queued on its own starts a second session on the same work, outside the plan's order.

**The queue hides in a popover.** The session queue is a count on the filter bar that
opens a list (ADR 0038). What needs the person, a question or a validation, is one
click away and easy to miss.

**My Day holds tasks only.** A person who wants to work a plan today picks its entries
one by one (ADR 0032's rule is per task).

## Decision

```meta
```

### 1. The List layout always shows the plan rail

```meta
```

The Tasks pane's List layout always shows the plan rail. There is no Plans / Flat
switch. On opening, Now across plans is selected. The layout choice is remembered per
window, as the window's other view choices are (ADR 0043), and no longer carries Plans
or Flat: a stored `tasksGrouping=Flat` reads as the rail view. The Board and the
Calendar are unchanged.

### 2. The plan rail

```meta
```

- **The plan rail** lists, top to bottom: Now across plans, the entries in a session in
  any plan; then each plan with a thin progress line, `done/total` and its run state as
  text; then Without plan, with its count (§3). My Day is the header's My Day filter,
  which shows today's plans and tasks (§8).
- **One rail item is selected at a time.** Pressing the selected item again clears it,
  and the list shows every entry.
- **The list's controls stay above it** whatever is selected: the status tabs All,
  Draft, Ready, In progress and Done; the quick views Everything, My Day, In the queue and
  Waiting; the Type, Source and #tag filters; the sort; and
  Select → new plan. Select turns selection on. It does not start promote-to-plan, which
  [ADR 0020 §7](0020-external-items-arrive-as-linked-tasks.md#7-promote-to-plan-was-dropped)
  dropped.
- **New entry and Import** are offered whatever is selected. With a plan selected, New
  entry carries that plan's +tag.
- **With a plan selected** the main column shows only that plan, in three groups:
  - **Now**: its entries in a session, each with the session and its stage.
  - **Next**: its ready entries, queued with the plan when the plan is queued.
  - **Later**: one line for the waiting entries, naming what unlocks next, and one line
    for the done ones.
- No other plan and no unplanned entry follows it. A plan is listed once, in the rail.
- A plan here is a [Roadmap Tag](../../domain/work/domain.plan.md#roadmap-tag) the
  entries in view carry. Its run state comes from its session request and its plan
  session: Running, Queued with its place, Blocked, Draft, or how many entries are
  ready.

### 3. Without plan lists unplanned work

```meta
```

Without plan is the rail's last item, after the plans. It lists the open entries that
carry no `+plan` tag, and its count is how many there are. A plan entry is listed under
its plan, under Now across plans while it is in a session, or with no item selected.

### 4. A plan is queued only as a whole

```meta
```

Each entry of a plan shows a **plan entry state**, derived from the entry, its plan's
request and run, and its pull request; the first that holds wins, top to bottom:

| State | When |
| --- | --- |
| Done | The entry is Done or Archived. |
| Landed | Its pull request merged into the plan branch. |
| Left for you | A `test` or `task` entry: the run never does it. |
| Held for you | The entry is blocked. `execute-plan` blocks an entry whose Read-first source it cannot read, so the run holds it. |
| In plan session | A plan session runs the entry. |
| Waiting | The entry is not ready, or waits on another open entry. |
| Queued with plan | The plan is queued and the entry is ready. |
| Ready | The plan is not queued and the entry is ready. |

An entry's own queue button is disabled on a plan entry, with a tooltip saying to queue
the plan. An unplanned prompt entry keeps its own queue button. Plan sessions run
unattended and ask nothing (ADR 0038).

### 5. Rows

```meta
```

In the Tasks pane only, a row ends in two small icon buttons: copy, shown on hover, and
queue. Its status keeps the pill every other row shows, and every other badge stays as
it is. Status as coloured text was built and then dropped on the person's review: the
pill read better.

A plan's task row differs in three ways:

- **Done is a badge.** An entry that is Done shows a filled badge in the
  [`settled` tone](../../design/color-scheme.md#badge-and-chip-tones), so finished work
  reads at a glance. Every other plan entry state stays text.
- **Its pull request shows beside it.** The row shows its latest pull request, merged or
  open, with a `+n` overflow for the rest: the same pull request link list rows use.
  A plan line, in the rail or a plan header, shows none.
- **It can be checked off.** It carries the check-off checkbox a task without a plan
  has: ticking finishes the entry, unticking a Done entry reopens it, and pressing it
  does not open the entry. A reopened prompt entry whose pull request merged may be
  moved back to Done by the merge rule.

### 6. The session queue is a docked column

```meta
```

The session queue becomes a column docked beside the list, in this order:

- **Needs you**: a session's question, with Answer; a draft awaiting validation, with
  Dismiss and Validate.
- **Running**, with Cancel on hover on a Claimed or Started request (ADR 0038 §3).
- **Up next**, reordered with Move up, Move down and Move to top, and with Alt+ArrowUp,
  Alt+ArrowDown and Alt+Shift+ArrowUp, as today.
- **Landed today**.
- **Pause**, and **Long-running agents**, as today.

At 48rem wide or narrower the column folds back into today's popover on the filter bar.
Selecting a queue item filters the list to it: an entry request to that entry, a plan
request to that plan.

### 7. One plan's waves view

```meta
```

Opening one plan shows its entries in columns by dependency depth, the first wave the
entries that wait on nothing in the plan. A **Waves / List** toggle switches to its rows.
A run line names the plan branch the run lands on.

### 8. A plan on My Day

```meta
```

A plan is put on My Day by a My Day date on its
[Roadmap Item](../../domain/work/domain.plan.md#roadmap-item). The date rides the roadmap
plan document that already rides the task feed (ADR 0018), so no new document kind is
needed. Whether the plan is in today's My Day follows exactly the task rule and the
existing Clear My Day overnight setting (ADR 0032). Putting a plan tag with no Roadmap
Item on My Day creates its item.

On the desktop, a plan in My Day shows its progress, its run state, and only the entries
left for you, held, or awaiting validation. The phone's Today tab shows the plan as one
line, without its entries. My Day shows no suggestions.

## Consequences

```meta
```

- **A plan's entries can no longer run out of order** from the Tasks pane: the only way
  to start one is the plan's run.
- **An entry that must run alone has to leave its plan** first.
- **The roadmap plan document grows one field per item,** the My Day date. A device on
  an older build keeps the field it does not read, since the document travels whole.
- **The phone reads the roadmap plan document** for the first time, for the plan's one
  line on Today.
- **The queue takes width from the list** above 48rem, which the open entry also needs.
  The rail, now always shown in the List layout, takes width from it too.
- **The plan entry state is derived,** from the plan's request, its run and each entry's
  pull request; nothing new is stored on the entry.

## Rejected

```meta
```

- **Quiet groups, with the queue in the status bar.** The plans read as groups of the
  flat list, and the queue shrinks to a count again: what needs the person stays hidden.
- **Every plan in the main column, the others folded below the open one.** Rejected on
  2026-12-01: it lists each plan twice. The rail already shows every plan's progress and
  run state, and keeps each one click away, so showing one plan at a time costs nothing.
- **A Plans / Flat switch, the unplanned entries in Flat.** Built, then dropped on
  2026-12-03: it put the plans or the unplanned work behind a switch. The rail keeps
  both in view, the unplanned work as its Without plan item.
- **An attention feed whose order is the queue.** It mixes plans and entries into one
  stream, and loses the plan's own progress.
- **Queuing a plan entry on its own.** It starts a second session on the plan's work,
  outside its order and off its branch.
- **Suggestions on My Day.** My Day is the person's choice for today.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-03 | §1–§3 amended: the List layout always shows the plan rail and the Plans / Flat switch is gone; the pane opens on Now across plans; a stored `tasksGrouping=Flat` reads as the rail view. The rail gains Without plan after the plans, with its count, which lists the open entries with no `+plan` tag and replaces Flat. One rail item is selected at a time, and pressing it again shows every entry. Flat's status tabs, Type, Source and #tag filters, sort and Select → new plan stay above the list, and New entry and Import are offered whatever is selected; with a plan selected, New entry carries its +tag. Rejected gains the switch. | The person wants the plans always in view and the unplanned work one rail item away, not behind a switch. |
| 2026-12-01 | §2: with a plan selected the main column shows only that plan; plans are listed only in the rail, which holds no Unplanned or My Day item: the unplanned entries live in Flat, which holds Select → new plan, and My Day is the header's My Day filter. This adopts the plans index that opens one plan at a time, which Rejected had listed; the folded-plans column moves there instead. §5: a plan's Done row shows a filled `settled` badge; a plan's task row shows its latest pull request with a `+n` overflow, which plan lines do not; and it carries the check-off checkbox an unplanned task has. | The owner's review of the desktop plan view: each plan listed once, finished work read at a glance, and a plan's tasks worked like any other. |
| 2026-12-01 | §5 amended: the quiet row keeps its status pill; the coloured-text status is withdrawn. | The person found the text status no improvement over the badge select. |
| 2026-11-26 | Accepted and built: the plan branch merged in PR #2018. The final check's gaps are fixed in PR #2089: Plans / Flat remembered per window, a popped-out window never writing it; Cancel on a Claimed request; the stage on a plan row outside Plans; Everything's count; waves titles without the plan's tag; the phone's ready rule matching the stand-up. The quiet row's ready ink is the secondary text colour, not teal. The other `color-band-2` uses stay open: the plan sections' Queued, and the waves view's Left for you and ready marks. §2, §3, §5 and §6 now say what was built. | The owner's decisions at the plan's final check. |
| 2026-11-25 | Renumbered from 0062 to 0072 when the plan branch took main in: main's repository automation decision is 0062. | Two decisions had taken the same number. |
| 2026-11-25 | The design system sanctions no teal or amber plan-state ink, so the rail's Queued keeps secondary text and the lit sun keeps `color-primary`. Teal `#7FD1C1` is the Brain's and a repository's band 2 ([the Brain's accent](../../design/color-scheme.md#the-brains-accent)), and a Tasks row already wears both, the **◆ n note** badge and a band-2 repository edge, beside its plan state; a teal state would read as either, and a near-teal of its own is the borrowing that rule forbids. The palette's only amber ink is `color-primary`, since `color-warning` is a dark fill; the one other amber, `color-domain-core-line`, is the Domain view's and may share its value only where the two never show at once, and the Devbook pane shows beside Tasks. A third gold would not be told apart from those two. The sun is a toggle, a control that acts, so `color-primary` is its ink, as it is for the queued queue button. Left for the person: the plan sections' Queued, the waves view's Left for you and ready marks, and the quiet row's ready ink already spend `color-band-2`, which the Brain rule forbids and the task-rows guideline's *ready teal* allows. | Closes the review's ink gap: the colour rules decide it, not the boards. |
| 2026-11-25 | §4 lists the eight plan entry states `PlanEntryState` derives, Waiting, Ready and Done added, in the order the first that holds wins, and says Held for you reads the entry's blocked status. Status says the record is built on the plan branch and moves on when it merges. The docked queue's selection and Show all chip are written into the sessions chapters, not here. | The plan's review found these code-ahead of the record. |
| 2026-11-25 | Reviewed against the five boards and §1–§8: every building entry of `+plan-first-tasks` landed on `plan/plan-first-tasks` (#1997, #1998, #2000, #2002, #2004, #2006, #2012–#2016), and the mobile head built in CI. Six gaps the entries deferred are filed under the plan: the quiet row of §5 is not in the design guideline's task rows; the plan entry states Waiting, Ready and Done and the docked queue's Show all chip are code-ahead of the chapters; Now shows no stage, since nothing yet reports one for a plan session; a blocked plan's folded line names no impediment; the teal and amber ink the boards use has no sanctioned token, so Queued reads secondary and the lit sun reads primary; the plan-run states need a live pass with a dispatcher. This record stays Proposed until the plan branch merges. | Closes the plan's review before its sign-off. |
| 2026-11-25 | Checked end to end in the desktop and mobile web harnesses against the five boards, on an imported fixture of a queued plan, an unqueued plan and unplanned entries. Plans is remembered across reloads; the rail reads `Queued 5th`, then `Queued 3rd` after a move, and `n ready` or Draft otherwise; queuing the plan turned its ready prompts to Queued with plan, and Later named `#4 when #2 and #3 land`; a plan entry's own queue button is disabled with the plan tooltip; the docked queue paused and resumed, reordered by button and Alt+↑, cancelled, filtered the list to the entry or plan selected, and folded into the popover between 860 and 720 pixels of list; the waves view and its List toggle matched *One plan — dependency waves*; two plans put on My Day showed in Plans today with only the entries left for you, and on the phone's Today as one line each. Six mismatches are filed under `+plan-first-tasks`: a Done-status entry with no completion date counts open on the rail and blocks its dependents; the rail and the phone count waiting entries as ready; a waiting `test` sits in Next; Flat keeps the rail's plan or Unplanned selection; the rail recounts done/total under My Day and Now across plans; a plan entry's row outside Plans shows its status, not its plan state. Running, Blocked, In plan session, Held for you, Landed, Needs you and Landed today were not reached: no dispatcher ran a plan session. | §1–§8 were each built on their own; this checks them together against the design. |
| 2026-11-25 | Proposed: Plans / Flat switch, plan rail with Now / Next / Later, plans queued whole with a state per entry, status as text on the rows, the queue docked, a plan's waves view, and a plan on My Day through its Roadmap Item. | The plan-first design the person settled for `+plan-first-tasks`. |
