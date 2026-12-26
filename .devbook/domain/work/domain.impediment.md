# Impediment

```meta
type: domain
```

## Impediment

```meta
type: aggregate
related: [.devbook/domain/work/domain.impediment.invariants.md#impediment, .devbook/domain/work/features.goals.md#tracking-an-impediment]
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

A person raises an impediment and links the work it holds back. Nothing raises one for them: [a task's blocked mark changes no impediment](requirements.goals.md#requirement-a-tasks-blocked-mark-changes-no-impediment) (local [ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md)).

An impediment is open until a person resolves it. Once every item it holds back is [settled](domain.md#settled), it reads [Ready to resolve](domain.md#ready-to-resolve). Its age is the working days since it was raised, counted in the person's [working week](domain.md#working-week). Its rules are in [its invariants](domain.impediment.invariants.md#impediment).

### Impediment State

```meta
type: enum
aliases: [ImpedimentState, impediment state]
related: [.devbook/domain/work/requirements.goals.md#tracking-an-impediment]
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

One step in an impediment's history: the state it moved to, the day, and who it was with, such as "Reported · bank support". The history is in the order [every move](domain.impediment.invariants.md#invariant-every-move-is-recorded) happened, [starting at `New`](domain.impediment.invariants.md#invariant-an-impediment-starts-new).

### Holds Back

```meta
type: value-object
aliases: [holds back, held-back item, blocks, HoldsBack]
related: [.devbook/domain/work/domain.task.md#task, .devbook/domain/work/domain.task.md#projection-ref, .devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/domain/work/domain.md#roadmap-item-gathering, .devbook/domain/work/domain.goal.md#goal-attachment, .devbook/domain/work/domain.impediment.invariants.md#impediment]
```

A link from an impediment to one piece of work it holds back, of three kinds, each named as a [Goal Attachment](domain.goal.md#goal-attachment) names it:

| Kind | Named by | The goal it holds back |
|---|---|---|
| Task | its task id | the goal that counts the task |
| Pull request | its repository and number | the goal that counts the pull request |
| Plan | its [plan tag](domain.plan.md#roadmap-tag), without the `+` sigil | every goal that counts an entry the plan's roadmap item [gathers by tag](domain.md#roadmap-item-gathering), later entries included |

A goal counts a pull request attached directly, linked by a task the goal counts, or
on the branch of a session the goal counts.

A pull request is named by its own identity, so one that no task links can be held back too. A plan is named by its tag, so an entry filed later is held back as well. A session is not a kind an impediment holds back.

Equality is by kind and identity. The goals an impediment holds back are the goals of its items, read on every reading. An item stays held back once its work is [settled](domain.md#settled), until the person unlinks it or resolves the impediment.

## Blocked Task Policy

```meta
type: domain-service
related: [.devbook/domain/work/features.goals.md#raising-an-impediment-from-a-blocked-task, .devbook/domain/work/domain.task.md#task, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
aliases: [BlockedTaskPolicy]
```

Retired. The policy raised a `New` impediment, titled with the task's title, whenever a task gained the blocked mark and no impediment tracked that block. It never resolved one, so the stand-up filled with impediments whose tasks were long done. A person now [raises an impediment](features.goals.md#raising-an-impediment) and links what it holds back (local [ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md)).

The impediments it raised are kept. Each holds back the one task it was raised for, so it reads [Ready to resolve](domain.md#ready-to-resolve) once that task is [settled](domain.md#settled), and the person resolves it.

Invocation semantics: it was event-triggered, run by an adapter that heard every task written on the device. Nothing runs it now.

## Stand-up Reading

```meta
type: domain-service
related: [.devbook/domain/work/domain.impediment.invariants.md#stand-up-reading, .devbook/domain/work/features.goals.md#the-stand-up, .devbook/domain/work/features.goals.md#the-goals-view, .devbook/domain/work/domain.task.md#task-status, .devbook/domain/work/domain.task.md#readiness]
aliases: [StandUpReading]
```

Reads the goals and impediments against the current state of the work they name, over one [Iteration](domain.md#iteration). It resolves each goal's items, decides which are [delivered](domain.md#delivered), and gives each goal its [Goal Progress](domain.goal.md#goal-progress) and [Goal Forecast](domain.goal.md#goal-forecast). It gives the four blocks of the [stand-up](domain.md#stand-up): the goals, what was finished in the last window, what is [planned](domain.md#planned) for the next, and the open impediments.

For each open impediment it reads whether every held-back item is [settled](domain.md#settled), and so whether it is [Ready to resolve](domain.md#ready-to-resolve). A task's status comes from the task, a plan's entries from the tasks gathered by its tag, and a pull request's state from GitHub as a desktop last read it. The rules are in [its invariants](domain.impediment.invariants.md#stand-up-reading).

Invocation semantics: query/composition-oriented. It stores nothing and moves no impediment.
