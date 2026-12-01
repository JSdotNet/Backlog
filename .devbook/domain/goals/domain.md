# Domain

```meta
type: domain
```

What Goals owns and what it leaves to Work is in [context.md](context.md). The model holds no copy of a task, plan, pull request or session. A goal names each by its identity and asks its owner for its state on every reading.

## Goal

```meta
type: aggregate
related: [.devbook/domain/goals/domain.invariants.md#goal, .devbook/domain/goals/features.md#setting-a-goal, .devbook/domain/goals/features.md#attaching-work-to-a-goal, .devbook/domain/goals/domain.md#iteration]
aliases: [goal, goals]
```

Something a person is working towards, and when it should be reached. A goal holds:

- its `title`, such as "Customers get paid faster";
- an optional `outcome`, one line saying what is true once it is reached;
- an optional `due date`;
- its [Goal Attachments](#goal-attachment): the plans, tasks, pull requests and sessions whose work reaches it;
- the moment it was last changed, which travels with it to every device.

How far it has come is its [Goal Progress](#goal-progress), and whether it lands in time is its [Goal Forecast](#goal-forecast). Both are read afresh from the attached work on every reading, so a task finished elsewhere moves the goal at once.

A goal without a due date is due on the last day of [next](#iteration), in the person's chosen iteration length. That day is worked out on every reading, so the goal moves with the iteration until the person gives it a date.

The goal is the consistency boundary for its own attachments: [an item is attached once](domain.invariants.md#invariant-an-item-is-attached-to-a-goal-once), and the counting rules see the whole set. That an item belongs to at most one goal is a rule across goals, held by [Goal Assignment](#goal-assignment). The goal's rules are in [its invariants](domain.invariants.md#goal).

[Deleting a goal](requirements.md#requirement-deleting-a-goal-leaves-its-work-unchanged) removes it and its attachments, and frees the work it held.

### Goal Attachment

```meta
type: value-object
aliases: [attached item, GoalAttachment]
related: [.devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/domain/work/domain.task.md#task, .devbook/domain/work/domain.task.md#projection-ref, .devbook/domain/sessions/domain.md#agent-session, .devbook/domain/sessions/domain.md#session-identity, .devbook/arc42/adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md]
```

One piece of work attached to a goal, of one of four kinds:

| Kind | Named by | Brings in |
|---|---|---|
| Plan | its [plan tag](../work/domain.plan.md#roadmap-tag), without the `+` sigil | every entry its roadmap item [gathers by tag](../work/domain.md#roadmap-item-gathering), in any repository, finished or not, including entries filed later |
| Task | its task id | the task, and the pull requests it links |
| Pull request | its repository and number | the pull request alone |
| Session | its agent and session id | the session, the tasks linked to it, and the pull request on its branch |

A plan counts exactly the entries its roadmap item's bar gathers by tag. These are the entries filed under `+tag` and those carrying the bare tag, as an entry filed before the sigil or tagged `#tag` is stored. A person tag spelled like the plan is not one of them. Tasks owns that rule, and whoever hands Goals its tasks names each task's slugs by it, so a goal and the roadmap never count a plan differently.

A session is named by its [Session Identity](../sessions/domain.md#session-identity): the agent and the full id the agent gave it, because a session id is unique only within its agent. The short id the screens show, "Session abcd1234", only finds a session and is never stored. Its **linked tasks** are the tasks whose `session` [Projection Ref](../work/domain.task.md#projection-ref) names its session id. Its **branch pull request** is the newest one whose head is the session's branch, in its resolved repository; a session with no branch or resolved repository has none. Sessions owns the session, Tasks the link and GitHub the pull request, and all three are read on every reading (local
[ADR 0037](../../arc42/adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md)).

Equality is by kind and identity. The attachment also stores the day it was made.

### Goal Progress

```meta
type: value-object
aliases: [progress, done/total, GoalProgress]
related: [.devbook/domain/goals/requirements.md#attaching-work-to-a-goal]
```

How much of a goal is [done](#done), as `done/total` over its items. Each item counts once:

- [an attached plan counts each of its entries](requirements.md#requirement-an-attached-plan-counts-each-of-its-entries);
- [an attached task counts once with its pull requests](requirements.md#requirement-an-attached-task-counts-once-with-its-pull-requests);
- [an attached pull request counts once](requirements.md#requirement-an-attached-pull-request-counts-once);
- [an attached session counts once with its tasks and pull request](requirements.md#requirement-an-attached-session-counts-once-with-its-tasks-and-pull-request);
- [a task in an attached plan counts once](requirements.md#requirement-a-task-in-an-attached-plan-counts-once).

Beside `done/total` it carries how the open items stand: doing, blocked and to do. An open session is blocked when one of its linked tasks is marked blocked. It is doing when it is running or stalled, its pull request is open or a draft, or a linked task is in progress. Otherwise it is to do. It also carries how many items were done in the last iteration, shown as `+3`. Equality is by value.

### Goal Forecast

```meta
type: value-object
aliases: [forecast, landing date, lands, At risk, On track, GoalForecast]
related: [.devbook/domain/goals/requirements.md#the-goals-view]
```

When a goal is expected to land, and whether that is in time. The **landing date** comes from [the goal's done rate over the last four iterations](requirements.md#requirement-a-goal-lands-from-the-done-rate-of-the-last-four-iterations) of the person's chosen [Iteration](#iteration) length. The open items at that rate give the iterations still needed, and the landing date is the last day of the last of them.

A goal is **At risk** when it [lands after its due date](requirements.md#requirement-a-goal-landing-after-its-due-date-is-at-risk) or, [without one](requirements.md#requirement-a-goal-without-a-due-date-is-at-risk-when-it-lands-after-the-current-iteration), after [next](#iteration); while [an open impediment holds it back](requirements.md#requirement-an-open-impediment-puts-its-goal-at-risk), even one that reads [Ready to resolve](#ready-to-resolve); and when it [did no item in the last four iterations](requirements.md#requirement-a-goal-with-no-recent-done-rate-and-open-items-is-at-risk) and still has open items. Otherwise it is **On track**. A goal with no open item is On track unless an open impediment holds it back.

## Goal Assignment

```meta
type: domain-service
related: [.devbook/domain/goals/domain.invariants.md#goal-assignment, .devbook/domain/goals/features.md#attaching-work-to-a-goal]
aliases: [GoalAssignment]
```

Attaches an item to a goal, and holds the one rule that spans goals: an item belongs to at most one goal. It is a service because no single goal can see the others. A plan's entry that another goal holds as an attached task counts in that goal, not in the goal that holds its plan.

An item another goal holds is refused or moved as [its invariant](domain.invariants.md#invariant-an-item-belongs-to-at-most-one-goal) says; the view asks the person first and moves it on yes. Both goals are saved in the same change.

Invocation semantics: command-invoked, on every attach. Its rules are in [its invariants](domain.invariants.md#goal-assignment).

## Impediment

```meta
type: aggregate
related: [.devbook/domain/goals/domain.invariants.md#impediment, .devbook/domain/goals/features.md#tracking-an-impediment]
aliases: [impediment, impediments, blocker]
```

Something outside the person's own work that holds it back, tracked until resolved. An impediment holds:

- its `title`, such as "Bank sample files missing";
- its [Impediment State](#impediment-state);
- who it was reported or escalated to, and who handles it, each a name in words such as "bank support";
- an optional `check again` date, the day the person means to look at it next;
- an optional `note`;
- its history of [State Changes](#state-change);
- the tasks, pull requests and plans it [Holds Back](#holds-back), and through them the goals it holds back.

A person raises an impediment and links the work it holds back. Nothing raises one for them: [a task's blocked mark changes no impediment](requirements.md#requirement-a-tasks-blocked-mark-changes-no-impediment) (local [ADR 0035](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md)).

An impediment is open until a person resolves it. Once every item it holds back is [settled](#settled), it reads [Ready to resolve](#ready-to-resolve). Its age is the working days since it was raised, counted in the person's [working week](../work/domain.md#working-week). Its rules are in [its invariants](domain.invariants.md#impediment).

### Impediment State

```meta
type: enum
aliases: [ImpedimentState, impediment state]
related: [.devbook/domain/goals/requirements.md#tracking-an-impediment]
```

```mermaid
stateDiagram-v2
    [*] --> New
    New --> Reported
    Reported --> Escalated
    Reported --> BeingHandled
    Escalated --> BeingHandled
    New --> Resolved
    Reported --> Resolved
    Escalated --> Resolved
    BeingHandled --> Resolved
    Resolved --> [*]
```

- `New`: raised, and not yet reported to anyone.
- `Reported`: told to whoever can remove it.
- `Escalated`: taken higher because the report was not enough. An impediment may skip it.
- `BeingHandled`: someone is working on removing it. Shown as "Being handled".
- `Resolved`: no longer in the way.

### State Change

```meta
type: entity
aliases: [history, StateChange]
```

One step in an impediment's history: the state it moved to, the day, and who it was with, such as "Reported · bank support". The history is in the order [every move](domain.invariants.md#invariant-every-move-is-recorded) happened, [starting at `New`](domain.invariants.md#invariant-an-impediment-starts-new).

### Holds Back

```meta
type: value-object
aliases: [holds back, held-back item, blocks, HoldsBack]
related: [.devbook/domain/work/domain.task.md#task, .devbook/domain/work/domain.task.md#projection-ref, .devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/domain/work/domain.md#roadmap-item-gathering, .devbook/domain/goals/domain.md#goal-attachment, .devbook/domain/goals/domain.invariants.md#impediment]
```

A link from an impediment to one piece of work it holds back, of three kinds, each named as a [Goal Attachment](#goal-attachment) names it:

| Kind | Named by | The goal it holds back |
|---|---|---|
| Task | its task id | the goal that counts the task |
| Pull request | its repository and number | the goal that counts the pull request |
| Plan | its [plan tag](../work/domain.plan.md#roadmap-tag), without the `+` sigil | every goal that counts an entry the plan's roadmap item [gathers by tag](../work/domain.md#roadmap-item-gathering), later entries included |

A goal counts a pull request attached directly, linked by a task the goal counts, or
on the branch of a session the goal counts.

A pull request is named by its own identity, so one that no task links can be held back too. A plan is named by its tag, so an entry filed later is held back as well. A session is not a kind an impediment holds back.

Equality is by kind and identity. The goals an impediment holds back are the goals of its items, read on every reading. An item stays held back once its work is [settled](#settled), until the person unlinks it or resolves the impediment.

## Blocked Task Policy

```meta
type: domain-service
related: [.devbook/domain/goals/features.md#raising-an-impediment-from-a-blocked-task, .devbook/domain/work/domain.task.md#task, .devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md]
aliases: [BlockedTaskPolicy]
```

Retired. The policy raised a `New` impediment, titled with the task's title, whenever a task gained the blocked mark and no impediment tracked that block. It never resolved one, so the stand-up filled with impediments whose tasks were long done. A person now [raises an impediment](features.md#raising-an-impediment) and links what it holds back (local [ADR 0035](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md)).

The impediments it raised are kept. Each holds back the one task it was raised for, so it reads [Ready to resolve](#ready-to-resolve) once that task is [settled](#settled), and the person resolves it.

Invocation semantics: it was event-triggered, run by an adapter that heard every task written on the device. Nothing runs it now.

## Stand-up Reading

```meta
type: domain-service
related: [.devbook/domain/goals/domain.invariants.md#stand-up-reading, .devbook/domain/goals/features.md#the-stand-up, .devbook/domain/goals/features.md#the-goals-view, .devbook/domain/work/domain.task.md#task-status, .devbook/domain/work/domain.task.md#readiness]
aliases: [StandUpReading]
```

Reads the goals and impediments against the current state of the work they name, over one [Iteration](#iteration). It resolves each goal's items, decides which are [done](#done), and gives each goal its [Goal Progress](#goal-progress) and [Goal Forecast](#goal-forecast). It gives the four blocks of the [stand-up](#stand-up): the goals, what was finished in the last window, what is [planned](#planned) for the next, and the open impediments.

For each open impediment it reads whether every held-back item is [settled](#settled), and so whether it is [Ready to resolve](#ready-to-resolve). A task's status comes from Tasks, a plan's entries from the tasks gathered by its tag, and a pull request's state from GitHub as a desktop last read it. The rules are in [its invariants](domain.invariants.md#stand-up-reading).

Invocation semantics: query/composition-oriented. It stores nothing and moves no impediment.

## Shared Value Objects

```meta
type: shared-value-objects
related: [.devbook/domain/goals/domain.invariants.md#iteration]
```

> Value Objects used by more than one aggregate or service in this bounded context.

### Iteration

```meta
type: value-object
aliases: [iteration, window, last, next, Iteration]
related: [.devbook/domain/goals/domain.invariants.md#iteration, .devbook/domain/goals/context.md#iteration-length, .devbook/domain/goals/context.md#two-week-start]
```

A viewing window over the calendar that nobody creates or closes, shared by the goals, impediments and stand-up. Its **length** is [one of four](domain.invariants.md#invariant-an-iteration-has-one-of-four-lengths):

| Length | One window |
|---|---|
| Day | one working day of the person's [working week](../work/domain.md#working-week) |
| Week | [Monday to Friday](domain.invariants.md#invariant-a-week-runs-monday-to-friday) |
| Two weeks | fourteen days from the [two-week start](context.md#two-week-start), or [a whole number of fourteen days](domain.invariants.md#invariant-two-week-windows-keep-to-their-start) before or after it |
| Month | [one calendar month](domain.invariants.md#invariant-a-month-is-a-calendar-month) |

Until a person chooses a two-week start, two-week windows count from the Monday of the current week.

**Next** is the window that holds today, or the first window after today when it falls in none, such as a Saturday in a Monday-to-Friday week. **Last** is [the window just before next](domain.invariants.md#invariant-last-comes-just-before-next). On Saturday 17 October 2026, with Week chosen, last is 12 to 16 October and next is 19 to 23 October.

Equality is by length and first day.

## Ubiquitous Language

```meta
type: ubiquitous-language
```

### Done

```meta
type: term
related: [.devbook/domain/work/domain.task.md#task-status, .devbook/domain/work/domain.md#completed, .devbook/domain/sessions/domain.md#session-state]
```

A task is done when its status is Done, or when every pull request it links is merged; either is enough. A task with no linked pull request is done only by its status. A pull request is done when merged. A plan's entry is a task, done the same way. An item was done on the day its task was [completed](../work/domain.md#completed), or its last pull request merged.

A session is [done by its work](requirements.md#requirement-an-attached-session-is-done-by-its-work), never by its [state](../sessions/domain.md#session-state): a finished session may have shipped nothing. It was done on the earlier of the day its branch pull request merged and the day its last linked task was done.

### Settled

```meta
type: term
aliases: [settled]
related: [.devbook/domain/goals/domain.md#holds-back, .devbook/domain/goals/domain.md#ready-to-resolve, .devbook/domain/work/domain.task.md#task-status, .devbook/domain/work/domain.md#roadmap-item-gathering]
```

A [held-back item](#holds-back) is settled when the work it names is over, one way or
the other:

| Kind | Settled when | Not settled while |
|---|---|---|
| Task | its status is `done` or `archived` | it is in any other status, or no task has its id any more |
| Pull request | it is merged or closed | it is open or a draft, or its state cannot be read |
| Plan | it gathers at least one entry, and every entry it gathers is `done` or `archived` | one entry is in any other status, or it gathers none |

Settled is not [done](#done). A closed pull request and an archived task are settled and not done, and a task whose pull requests all merged is done but settled only once its status says so. The stand-up's Finished block lists what is done, never what is settled.

What cannot be read is never settled: a deleted task, a pull request in an archived or unconfigured repository, and any pull request while no GitHub answers. They keep their impediment from reading [Ready to resolve](#ready-to-resolve), until the person unlinks the item or resolves the impediment.

### Ready to resolve

```meta
type: term
aliases: [Ready to resolve, ready to resolve, resolvable]
related: [.devbook/domain/goals/domain.md#impediment, .devbook/domain/goals/domain.md#stand-up-reading, .devbook/domain/goals/domain.invariants.md#stand-up-reading, .devbook/domain/goals/features.md#seeing-an-impediment-ready-to-resolve]
```

An open [Impediment](#impediment) is ready to resolve [when every item it holds back is settled](domain.invariants.md#invariant-ready-to-resolve-needs-every-held-back-item-settled), and [never while it holds back nothing](domain.invariants.md#invariant-an-impediment-that-holds-back-nothing-is-never-ready-to-resolve). It is a reading, not a state. [Stand-up Reading](#stand-up-reading) decides it on every reading and stores nothing, so it appears when the last item settles and goes when one comes back, such as a task reopened from `done`.

[It moves nothing](domain.invariants.md#invariant-reading-ready-to-resolve-moves-nothing): the impediment stays among the open impediments until the person resolves it.

### Stand-up

```meta
type: term
aliases: [standup, stand-up]
related: [.devbook/domain/goals/features.md#the-stand-up, .devbook/domain/goals/domain.md#stand-up-reading]
```

The short reading a person gives of their work, in four blocks: goal progress, what was finished in the last iteration, what is planned for the next, and the impediments.

### Planned

```meta
type: term
related: [.devbook/domain/goals/features.md#the-stand-up, .devbook/domain/work/domain.task.md#readiness]
```

The work a stand-up expects in the next iteration. Nobody picks it; it is [derived from three sources](requirements.md#requirement-planned-is-derived-from-three-sources), each item listed once:

- the items goals hold that are in progress and not blocked;
- the items due inside the next window, under No goal when no goal holds them;
- for each attached plan, its first [ready](../work/domain.task.md#readiness) entry in the
  plan's order that is not in progress, marked blocked or archived yet.

### Pace

```meta
type: term
related: [.devbook/domain/work/context.md#story-points-a-week]
```

The story points a person gets done in a working week, as the Roadmap measures it or the person typed it ([Story points a week](../work/context.md#story-points-a-week)). A stand-up scales it to the next window: pace times the window's working days, divided by a working week's, rounded to whole points.
