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

Session attachments are not built ([local ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md) is proposed), so their rule is no invariant yet. A session attachment is to carry an agent and a non-blank [session id](../sessions/domain.session-log.md#session-identity) (`work.session_without_identity`), because a session id is unique only within the agent that issued it.

### Invariant: A goal has a title

```meta
type: invariant
rule: work.goal.has-a-title
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.A_blank_title_is_refused_and_the_goal_keeps_its_own, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_goal_without_a_title_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalCommandRuleProofs.A_goal_is_not_created_without_a_title, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalCommandRuleProofs.A_goal_is_not_edited_to_no_title]
```

A goal's title is not blank (`work.goal.has-a-title`).

Enforced at: `GoalFieldRules.HasATitle` (`work.goal.has-a-title`), in the constructor (`Create()`), `Rename()` and `Edit()`; the validation step of the handler pipeline asks it before the handler of `CreateGoal` and `EditGoal` runs

### Invariant: An outcome is one line

```meta
type: invariant
rule: work.goal.outcome-is-one-line
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.An_outcome_of_two_lines_is_refused_and_the_outcome_stays, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.An_outcome_of_more_than_one_line_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalCommandRuleProofs.A_goal_is_not_created_with_an_outcome_of_two_lines, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalCommandRuleProofs.A_goal_is_not_edited_to_an_outcome_of_two_lines]
```

A goal's outcome holds no line break (`work.goal.outcome-is-one-line`).

Enforced at: `GoalFieldRules.OutcomeIsOneLine` (`work.goal.outcome-is-one-line`), in the constructor (`Create()`), `ChangeOutcome()` and `Edit()`; the validation step of the handler pipeline asks it before the handler of `CreateGoal` and `EditGoal` runs

### Invariant: An item is attached to a goal once

```meta
type: invariant
rule: work.goal.item-attached-once
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.Attaching_an_item_again_keeps_one_attachment_and_its_first_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_an_item_again_changes_nothing_and_keeps_its_first_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.An_attachment_is_equal_by_kind_and_identity_alone]
```

A goal holds at most one attachment of the same kind and identity; attaching it again changes nothing.

Enforced at: `GoalRules.ItemAttachedOnce` (`work.goal.item-attached-once`), in `Attach()`

### Invariant: Detaching an item the goal does not hold changes nothing

```meta
type: invariant
rule: work.goal.detach-of-nothing-changes-nothing
related: [.devbook/domain/work/domain.goal.md#goal-attachment]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.Detaching_an_item_the_goal_does_not_hold_answers_that_nothing_changed, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Detaching_an_item_the_goal_does_not_hold_changes_nothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalsTests.Detaching_an_item_the_goal_does_not_hold_answers_that_nothing_changed_and_writes_nothing]
```

Detaching an item the goal does not hold leaves its attachments unchanged.

Enforced at: `GoalRules.DetachOfNothingChangesNothing` (`work.goal.detach-of-nothing-changes-nothing`), in `Detach()`, which answers the rule's error for an item it does not hold, so `DetachFromGoalCommand` writes nothing and its caller hears that nothing changed

### Invariant: A pull request attachment names its repository

```meta
type: invariant
rule: work.goal.pull-request-names-its-repository
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.A_pull_request_without_a_repository_or_a_positive_number_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_pull_request_without_a_repository_or_a_number_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalCommandRuleProofs.A_pull_request_without_its_repository_is_neither_attached_nor_detached]
```

A pull request attachment carries a repository and a positive number (`work.goal.pull-request-names-its-repository`).
A bare number names a different pull request in every repository.

Enforced at: `GoalFieldRules.PullRequestNamesItsRepository` (`work.goal.pull-request-names-its-repository`), in `Goal Attachment`; the validation step of the handler pipeline asks it before the handler of `AttachToGoal` and `DetachFromGoal` runs

## Goal Assignment

```meta
type: invariants
related: [.devbook/domain/work/domain.goal.md#goal-assignment]
```

> The rule that spans every goal.

### Invariant: An item belongs to at most one goal

```meta
type: invariant
rule: work.goal.item-belongs-to-one-goal
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.GoalRuleProofs.Attaching_an_item_another_goal_holds_is_refused_and_moving_it_takes_it_out, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_an_item_another_goal_holds_is_refused_naming_that_goal, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_plan_or_a_pull_request_belongs_to_one_goal_too, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Moving_an_item_takes_it_out_of_the_other_goal, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.Attaching_to_the_goal_that_holds_it_already_is_no_conflict, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalInvariantTests.A_task_another_goal_holds_through_its_plan_may_be_attached_directly]
```

Attaching an item another goal already holds is refused (`work.goal.item-belongs-to-one-goal`), naming that goal, unless the attach asks to move it (`moveFromOtherGoal`): then the item leaves the other goal in the same change.
An item counted in two goals would move both when it is done.

Enforced at: `GoalAssignment.ItemBelongsToOneGoal` (`work.goal.item-belongs-to-one-goal`), in `Assign()`
