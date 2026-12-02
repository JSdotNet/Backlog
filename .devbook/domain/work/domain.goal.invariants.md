# Invariants

```meta
type: invariants
```

What the Goal and Goal Assignment on [`domain.goal.md`](domain.goal.md) enforce, one chapter each. A chapter gives each rule, where it is enforced and, once the rule is built, the unit test that proves it.

## Goal

```meta
type: invariants
related: [.devbook/domain/work/domain.goal.md#goal]
```

> The rules a goal holds itself and its attachments to, including those its [Goal Attachment](domain.goal.md#goal-attachment) enforces.

### Invariant: A goal has a title

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_goal_without_a_title_is_refused
```

A goal's title is not blank (`goals.goal_without_title`).

Enforced at: constructor, `Rename()`

### Invariant: An outcome is one line

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.An_outcome_of_more_than_one_line_is_refused
```

A goal's outcome holds no line break (`goals.outcome_not_one_line`).

Enforced at: constructor, `ChangeOutcome()`

### Invariant: An item is attached to a goal once

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_an_item_again_changes_nothing_and_keeps_its_first_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.An_attachment_is_equal_by_kind_and_identity_alone]
```

A goal holds at most one attachment of the same kind and identity; attaching it again changes nothing.

Enforced at: `Attach()`

### Invariant: A pull request attachment names its repository

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_pull_request_without_a_repository_or_a_number_is_refused
```

A pull request attachment carries a repository and a positive number (`goals.pull_request_without_repository`).
A bare number names a different pull request in every repository.

Enforced at: `Goal Attachment`

### Invariant: A session attachment names its agent and session id

```meta
type: invariant
related: [.devbook/domain/sessions/domain.md#session-identity, .devbook/arc42/adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md]
```

A session attachment carries an agent and a non-blank session id (`goals.session_without_identity`).
A session id is unique only within the agent that issued it.

Enforced at: `Goal Attachment`

## Goal Assignment

```meta
type: invariants
related: [.devbook/domain/work/domain.goal.md#goal-assignment]
```

> The rule that spans every goal.

### Invariant: An item belongs to at most one goal

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_an_item_another_goal_holds_is_refused_naming_that_goal, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_plan_or_a_pull_request_belongs_to_one_goal_too, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Moving_an_item_takes_it_out_of_the_other_goal, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_to_the_goal_that_holds_it_already_is_no_conflict, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_task_another_goal_holds_through_its_plan_may_be_attached_directly]
```

Attaching an item another goal already holds is refused (`goals.item_in_other_goal`), naming that goal, unless the attach asks to move it (`moveFromOtherGoal`): then the item leaves the other goal in the same change.
An item counted in two goals would move both when it is done.

Enforced at: `Assign()`
