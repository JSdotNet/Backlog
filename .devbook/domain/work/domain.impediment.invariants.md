# Invariants

```meta
type: invariants
```

What the Impediment and Stand-up Reading on [`domain.impediment.md`](domain.impediment.md) enforce, one chapter each. A chapter gives each rule, where it is enforced and, once the rule is built, the unit test that proves it.

## Impediment

```meta
type: invariants
related: [.devbook/domain/work/domain.impediment.md#impediment]
```

> The rules an impediment holds its state and history to, including those its [State Change](domain.impediment.md#state-change) enforces.

### Invariant: An impediment has a title

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.An_impediment_has_a_title
```

An impediment's title is not blank (`goals.impediment_without_title`).

Enforced at: constructor, `Rename()`

### Invariant: An impediment starts New

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.An_impediment_starts_New_and_its_history_opens_with_that_step
```

A new impediment is in state New, and its history opens with that step.

Enforced at: constructor

### Invariant: An impediment moves forward along its states

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.An_impediment_moves_forward_along_its_states, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Any_other_move_is_refused_and_changes_nothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Moving_an_escalated_impediment_back_to_Reported_is_refused]
```

An impediment moves only from New to Reported, from Reported to Escalated or Being handled, and from Escalated to Being handled; any other move is refused (`goals.impediment_move_not_allowed`).
Escalated is the one state a move may skip.

Enforced at: `MoveTo()`

### Invariant: Any open impediment may be resolved

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Any_open_impediment_may_be_resolved
```

An impediment in any state but Resolved may move to Resolved.

Enforced at: `MoveTo()`

### Invariant: A resolved impediment stays resolved

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.A_resolved_impediment_stays_resolved
```

A resolved impediment moves to no other state (`goals.impediment_resolved`).
A blocker that comes back is a new impediment with its own history.

Enforced at: `MoveTo()`

### Invariant: Every move is recorded

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Every_move_records_its_day_and_who_it_is_with, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.The_history_days_never_go_backwards]
```

Each change of state adds one state change with its state and day, and the history's days never go backwards: a move dated before the last step is refused (`goals.impediment_move_before_last_step`).

Enforced at: `MoveTo()`, `State Change`

### Invariant: An impediment holds back an item once

```meta
type: invariant
related: [.devbook/domain/work/domain.impediment.md#holds-back]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.An_item_is_held_back_once_by_kind_and_identity, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.A_task_a_pull_request_and_a_plan_never_equal_one_another]
```

An impediment holds back each item at most once by its kind and identity; linking the same task, the same pull request or the same plan again changes nothing.
A task id, a pull request and a plan tag never equal one another, whatever their values.

Enforced at: `HoldBack()`

### Invariant: A held-back item names its whole identity

```meta
type: invariant
related: [.devbook/domain/work/domain.impediment.md#holds-back, .devbook/domain/work/domain.goal.invariants.md#invariant-a-pull-request-attachment-names-its-repository]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.A_held_back_pull_request_names_its_repository_and_a_positive_number, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.A_held_back_plan_names_a_non_blank_tag, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.A_held_back_task_names_its_id_and_a_plan_is_kept_without_its_sigil]
```

A held-back task carries a task id, a held-back pull request a repository and a positive number, and a held-back plan a non-blank plan tag without its sigil (`goals.held_back_item_without_identity`).
A bare pull request number names a different pull request in every repository.

Enforced at: `Holds Back`

### Invariant: Unlinking an item it does not hold back changes nothing

```meta
type: invariant
related: [.devbook/domain/work/domain.impediment.md#holds-back]
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Releasing_an_item_it_does_not_hold_back_changes_nothing
```

Releasing an item the impediment does not hold back leaves its held-back items and its history unchanged.

Enforced at: `Release()`

### Invariant: Linking and unlinking leave the state and history alone

```meta
type: invariant
related: [.devbook/domain/work/domain.impediment.md#holds-back, .devbook/domain/work/domain.impediment.md#state-change]
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.ImpedimentInvariantTests.Linking_and_unlinking_leave_the_state_and_history_alone
```

Holding back or releasing an item adds no state change and leaves the impediment's state as it was.
What an impediment holds back is not a step in its history.

Enforced at: `HoldBack()`, `Release()`

## Stand-up Reading

```meta
type: invariants
related: [.devbook/domain/work/domain.impediment.md#stand-up-reading, .devbook/domain/work/domain.md#ready-to-resolve, .devbook/domain/work/domain.md#settled]
```

> The rules the reading keeps when it says whether an impediment is [Ready to resolve](domain.md#ready-to-resolve).

### Invariant: Ready to resolve needs every held-back item settled

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.HeldBackItemsTests.An_open_impediment_whose_every_item_is_settled_is_ready_to_resolve, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.HeldBackItemsTests.One_unsettled_item_keeps_it_from_being_ready]
```

An open impediment reads Ready to resolve only when every item it holds back is [settled](domain.md#settled).
One item that is not settled, or that cannot be read, keeps it from reading Ready to resolve.

Enforced at: `Stand-up Reading`

### Invariant: An impediment that holds back nothing is never ready to resolve

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.HeldBackItemsTests.An_impediment_that_holds_back_nothing_is_never_ready
```

An impediment that holds back no item never reads Ready to resolve.
With nothing linked, nothing can tell that it is out of the way.

Enforced at: `Stand-up Reading`

### Invariant: A resolved impediment is never ready to resolve

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.HeldBackItemsTests.A_resolved_impediment_is_never_ready
```

Only an impediment that is not Resolved reads Ready to resolve.

Enforced at: `Stand-up Reading`

### Invariant: Reading Ready to resolve moves nothing

```meta
type: invariant
related: [.devbook/domain/work/domain.impediment.md#impediment-state]
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.StandUpTests.Ready_to_resolve_follows_the_work_and_reading_it_stores_nothing
```

Reading an impediment as Ready to resolve leaves its state, its history and its held-back items as they were, and stores nothing.
Only a person resolves an impediment.

Enforced at: `Stand-up Reading`
