# ADR 0072: The Tasks pane groups by plan, and a plan is queued only as a whole

```meta
date: 2026-12-03
related: [".devbook/domain/work/features.task.md#plans-view", ".devbook/domain/work/requirements.task.md#plans-view", ".devbook/domain/work/features.task.md#my-day", ".devbook/domain/work/requirements.task.md#my-day", ".devbook/domain/work/domain.plan.md#roadmap-item", ".devbook/domain/work/domain.plan.md#roadmap-tag", ".devbook/domain/sessions/features.md#start-a-session-from-an-entry", ".devbook/domain/sessions/requirements.md#start-a-session-from-an-entry", ".devbook/domain/sessions/domain.md#session-request-queue", ".devbook/design/color-scheme.md#badge-and-chip-tones", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md"]
c4: [backlog.desktop.work]
c4-touches: [backlog.desktop.sessions, backlog.mobile]
```

The Tasks pane's List layout always shows the plan rail, so no Plans / Flat choice is
stored. A plan entry's state is derived from the entry, its plan's session request and
run, and its pull request, and is never stored. A plan is put on My Day by a My Day date
on its Roadmap Item, a field of the roadmap plan document that already rides the task
feed. How the screen is laid out, and the rule that a plan is queued only as a whole,
are the Work and Sessions chapters'.

## Status

```meta
```

Accepted and built. The entries of the plan `+plan-first-tasks` built it on
`plan/plan-first-tasks`, which merged into main in PR #2018 on 2026-11-25. The fixes
the plan's final check found follow in PR #2089. The 2026-12-03 amendment of §1–§3,
the rail always shown and the switch gone, lands with its code.

A **local** decision, numbered in the local sequence. Every bare ADR number below means
the local one. On 2026-12-03 the screen layout and the queuing rule moved to the domain
chapters named in each section below; this record keeps the architecture only. The
section numbers stay, because code cites them.

## Context

```meta
```

**A plan runs unattended.** `execute-plan` runs a plan's prompt entries in nested
sessions that ask nothing and land on the plan branch (ADR 0038). An entry of the plan
queued on its own would start a second session on the same work, outside the plan's
order.

**My Day held tasks only.** Its date rides each task (ADR 0032); a plan had nowhere to
keep one.

## Decision

```meta
```

### 1. The List layout always shows the plan rail

```meta
```

There is no Plans / Flat switch, so the shell stores no grouping. The layout choice is
still stored per window, as the window's other view choices are (ADR 0043). A
`tasksGrouping` name an earlier build wrote to the shell navigation file is ignored on
read and dropped on the next write, so a stored `Flat` reads as the rail view. The rail
itself: [Plans view](../../domain/work/features.task.md#plans-view) and
[the rail opens on Now, across plans](../../domain/work/requirements.task.md#requirement-the-rail-opens-on-now-across-plans).

### 2. The plan rail

```meta
```

Moved to [Plans view](../../domain/work/features.task.md#plans-view) and its
[requirements](../../domain/work/requirements.task.md#plans-view).

### 3. Without plan lists unplanned work

```meta
```

Moved to [Plans view](../../domain/work/features.task.md#plans-view) and
[Without plan lists the unplanned work](../../domain/work/requirements.task.md#requirement-without-plan-lists-the-unplanned-work).

### 4. A plan is queued only as a whole

```meta
```

The **plan entry state** is derived on every reading from the entry, its plan's session
request and run, and its pull request; nothing new is stored on the entry. The states,
their order, and the rule that a plan entry is never queued on its own are the Sessions
chapters': [Start a session from an entry](../../domain/sessions/features.md#start-a-session-from-an-entry),
[a plan entry cannot be queued on its own](../../domain/sessions/requirements.md#requirement-a-plan-entry-cannot-be-queued-on-its-own)
and [the first plan entry state that holds wins](../../domain/sessions/requirements.md#requirement-the-first-plan-entry-state-that-holds-wins).

### 5. Rows

```meta
```

Moved to [Plans view](../../domain/work/features.task.md#plans-view) and its
[requirements](../../domain/work/requirements.task.md#plans-view).

### 6. The session queue is a docked column

```meta
```

Moved to [Start a session from an entry](../../domain/sessions/features.md#start-a-session-from-an-entry)
and [the queue docks beside a wide list](../../domain/sessions/requirements.md#requirement-the-queue-docks-beside-a-wide-list).

### 7. One plan's waves view

```meta
```

Moved to [Plans view](../../domain/work/features.task.md#plans-view) and
[a plan's waves follow its dependencies](../../domain/work/requirements.task.md#requirement-a-plans-waves-follow-its-dependencies).

### 8. A plan on My Day

```meta
```

A plan is put on My Day by a My Day date, `in_my_day_on`, on its
[Roadmap Item](../../domain/work/domain.plan.md#roadmap-item). The date rides the roadmap plan document
that already rides the task feed (ADR 0018), so no new document kind is needed, and it is
read by the task rule under the Clear My Day overnight setting (ADR 0032). The phone reads
the roadmap plan document for the plan's line on Today. What My Day shows of a plan:
[My Day](../../domain/work/features.task.md#my-day) and its [requirements](../../domain/work/requirements.task.md#my-day).

## Consequences

```meta
```

- **A plan's entries can no longer run out of order** from the Tasks pane: the only way
  to start one is the plan's run. An entry that must run alone has to leave its plan
  first.
- **The roadmap plan document grows one field per item,** the My Day date. A device on
  an older build keeps the field it does not read, since the document travels whole.
- **The phone reads the roadmap plan document** for the first time.
- **The plan entry state is derived,** from the plan's request, its run and each entry's
  pull request; nothing new is stored on the entry.

## Rejected

```meta
```

- **Queuing a plan entry on its own.** It starts a second session on the plan's work,
  outside its order and off its branch.
- The layout alternatives the design canvas "Plan-based task list" rejected (quiet
  groups, every plan in the main column, an attention feed, suggestions on My Day) are
  screen choices; their reasons are in this record's history.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-03 | §1–§3 amended: the List layout always shows the plan rail and the Plans / Flat switch is gone, so no grouping is stored; a stored `tasksGrouping` is ignored and dropped. The rail opens on Now across plans and gains Without plan, which replaces Flat; the list controls, New entry and Import stay in every rail view. The layout is in [Plans view](../../domain/work/features.task.md#plans-view). | The person wants the plans always in view and the unplanned work one rail item away, not behind a switch. |
| 2026-12-03 | Reduced to its architecture: the per-window storage of the Plans / Flat choice, the derived plan entry state, and the My Day date on the roadmap plan document. The layout of §2, §3, §5, §6 and §7, the plan entry states and the queue-a-plan-whole rule of §4, and what My Day shows of a plan moved to [Plans view](../../domain/work/features.task.md#plans-view), [requirements.md](../../domain/work/requirements.task.md#plans-view), [My Day](../../domain/work/features.task.md#my-day) and [Start a session from an entry](../../domain/sessions/features.md#start-a-session-from-an-entry), which already stated them. Section numbers kept. | A local record keeps the architecture only; screen layout lives in the owning context's features. |
| 2026-12-01 | §2: with a plan selected the main column shows only that plan; plans are listed only in the rail, which holds no Unplanned or My Day item: the unplanned entries live in Flat, which holds Select → new plan, and My Day is the header's My Day filter. This adopts the plans index that opens one plan at a time, which Rejected had listed; the folded-plans column moves there instead. §5: a plan's Done row shows a filled `settled` badge; a plan's task row shows its latest pull request with a `+n` overflow, which plan lines do not; and it carries the check-off checkbox an unplanned task has. | The owner's review of the desktop plan view: each plan listed once, finished work read at a glance, and a plan's tasks worked like any other. |
| 2026-12-01 | §5 amended: the quiet row keeps its status pill; the coloured-text status is withdrawn. | The person found the text status no improvement over the badge select. |
| 2026-11-26 | Accepted and built: the plan branch merged in PR #2018. The final check's gaps are fixed in PR #2089: Plans / Flat remembered per window, a popped-out window never writing it; Cancel on a Claimed request; the stage on a plan row outside Plans; Everything's count; waves titles without the plan's tag; the phone's ready rule matching the stand-up. The quiet row's ready ink is the secondary text colour, not teal. The other `color-band-2` uses stay open: the plan sections' Queued, and the waves view's Left for you and ready marks. §2, §3, §5 and §6 now say what was built. | The owner's decisions at the plan's final check. |
| 2026-11-25 | Renumbered from 0062 to 0072 when the plan branch took main in: main's repository automation decision is 0062. | Two decisions had taken the same number. |
| 2026-11-25 | The design system sanctions no teal or amber plan-state ink, so the rail's Queued keeps secondary text and the lit sun keeps `color-primary`. Teal `#7FD1C1` is the Brain's and a repository's band 2 ([the Brain's accent](../../design/color-scheme.md#the-brains-accent)), and a Tasks row already wears both, the **◆ n note** badge and a band-2 repository edge, beside its plan state; a teal state would read as either, and a near-teal of its own is the borrowing that rule forbids. The palette's only amber ink is `color-primary`, since `color-warning` is a dark fill; the one other amber, `color-domain-core-line`, is the Domain view's and may share its value only where the two never show at once, and the Devbook pane shows beside Tasks. A third gold would not be told apart from those two. The sun is a toggle, a control that acts, so `color-primary` is its ink, as it is for the queued queue button. Left for the person: the plan sections' Queued, the waves view's Left for you and ready marks, and the quiet row's ready ink already spend `color-band-2`, which the Brain rule forbids and the task-rows guideline's *ready teal* allows. | Closes the review's ink gap: the colour rules decide it, not the boards. |
| 2026-11-25 | §4 lists the eight plan entry states `PlanEntryState` derives, Waiting, Ready and Done added, in the order the first that holds wins, and says Held for you reads the entry's blocked status. Status says the record is built on the plan branch and moves on when it merges. The docked queue's selection and Show all chip are written into the sessions chapters, not here. | The plan's review found these code-ahead of the record. |
| 2026-11-25 | Reviewed against the five boards and §1–§8: every building entry of `+plan-first-tasks` landed on `plan/plan-first-tasks` (#1997, #1998, #2000, #2002, #2004, #2006, #2012–#2016), and the mobile head built in CI. Six gaps the entries deferred are filed under the plan: the quiet row of §5 is not in the design guideline's task rows; the plan entry states Waiting, Ready and Done and the docked queue's Show all chip are code-ahead of the chapters; Now shows no stage, since nothing yet reports one for a plan session; a blocked plan's folded line names no impediment; the teal and amber ink the boards use has no sanctioned token, so Queued reads secondary and the lit sun reads primary; the plan-run states need a live pass with a dispatcher. This record stays Proposed until the plan branch merges. | Closes the plan's review before its sign-off. |
| 2026-11-25 | Checked end to end in the desktop and mobile web harnesses against the five boards, on an imported fixture of a queued plan, an unqueued plan and unplanned entries. Plans is remembered across reloads; the rail reads `Queued 5th`, then `Queued 3rd` after a move, and `n ready` or Draft otherwise; queuing the plan turned its ready prompts to Queued with plan, and Later named `#4 when #2 and #3 land`; a plan entry's own queue button is disabled with the plan tooltip; the docked queue paused and resumed, reordered by button and Alt+↑, cancelled, filtered the list to the entry or plan selected, and folded into the popover between 860 and 720 pixels of list; the waves view and its List toggle matched *One plan — dependency waves*; two plans put on My Day showed in Plans today with only the entries left for you, and on the phone's Today as one line each. Six mismatches are filed under `+plan-first-tasks`: a Done-status entry with no completion date counts open on the rail and blocks its dependents; the rail and the phone count waiting entries as ready; a waiting `test` sits in Next; Flat keeps the rail's plan or Unplanned selection; the rail recounts done/total under My Day and Now across plans; a plan entry's row outside Plans shows its status, not its plan state. Running, Blocked, In plan session, Held for you, Landed, Needs you and Landed today were not reached: no dispatcher ran a plan session. | §1–§8 were each built on their own; this checks them together against the design. |
| 2026-11-25 | Proposed: Plans / Flat switch, plan rail with Now / Next / Later, plans queued whole with a state per entry, status as text on the rows, the queue docked, a plan's waves view, and a plan on My Day through its Roadmap Item. | The plan-first design the person settled for `+plan-first-tasks`. |
