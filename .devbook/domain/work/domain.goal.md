# Goal

```meta
type: domain
```

## Goal

```meta
type: aggregate
related: [.devbook/domain/work/domain.goal.invariants.md#goal, .devbook/domain/work/features.goals.md#setting-a-goal, .devbook/domain/work/features.goals.md#attaching-work-to-a-goal, .devbook/domain/work/domain.md#iteration, .devbook/architecture/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#10-immutable-aggregates-derive-from-immutableaggregateroottself-tid]
aliases: [goal, goals]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalChangedTests.A_refused_change_raises_nothing_and_a_change_leaves_the_goal_it_was_made_on_as_it_was, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.GoalChangedTests.A_save_over_a_version_another_write_moved_on_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Storage.SqliteGoalRepositoryTests.A_save_over_a_version_another_write_moved_on_is_refused_and_writes_nothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Storage.SqliteGoalRepositoryTests.A_goal_stored_before_rows_had_a_version_reads_at_version_0]
```

Something a person is working towards, and when it should be reached. A goal holds:

- its `title`, such as "Customers get paid faster";
- an optional `outcome`, one line saying what is true once it is reached;
- an optional `due date`;
- its [Goal Attachments](#goal-attachment): the plans, tasks, pull requests and sessions whose work reaches it;
- the moment it was last changed, which travels with it to every device.

How far it has come is its [Goal Progress](#goal-progress), and whether it lands in time is its [Goal Forecast](#goal-forecast). Both are read afresh from the attached work on every reading, so a task finished elsewhere moves the goal at once.

A goal without a due date is due on the last day of [next](domain.md#iteration), in the person's chosen iteration length. That day is worked out on every reading, so the goal moves with the iteration until the person gives it a date.

The goal is the consistency boundary for its own attachments: [an item is attached once](domain.goal.invariants.md#invariant-an-item-is-attached-to-a-goal-once), and the counting rules see the whole set. That an item belongs to at most one goal is a rule across goals, held by [Goal Assignment](#goal-assignment). The goal's rules are in [its invariants](domain.goal.invariants.md#goal).

[Deleting a goal](requirements.goals.md#requirement-deleting-a-goal-leaves-its-work-unchanged) removes it and its attachments, and frees the work it held.

Every change a goal takes, its deletion included, raises [GoalChanged](domain.md#goalchanged).

A goal never changes in place. Each change makes a new version of it and leaves the version it was made on as it was, and the change is saved over the version the goal was read at. Every write of the goal, a pulled copy and a deletion included, moves the stored version on, so a change made on a goal that another write moved on since, such as a copy pulled from another device, is refused (`work.goal.changed-since-read`) and saved nowhere. Taking an agent's change back restores the stored goal without moving its version. Two versions of one goal are the same goal; a reader that must tell them apart compares their versions (local [ADR 0079 §10](../../architecture/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#10-immutable-aggregates-derive-from-immutableaggregateroottself-tid)).

### Goal Attachment

```meta
type: value-object
aliases: [attached item, GoalAttachment]
related: [.devbook/domain/work/domain.plan.md#roadmap-tag, .devbook/domain/work/domain.task.md#task, .devbook/domain/work/domain.task.md#projection-ref, .devbook/domain/sessions/domain.session-log.md#agent-session, .devbook/domain/sessions/domain.session-log.md#session-identity, .devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
```

One piece of work attached to a goal, of one of four kinds:

| Kind | Named by | Brings in |
|---|---|---|
| Plan | its [plan tag](domain.plan.md#roadmap-tag), without the `+` sigil | every entry its roadmap item [gathers by tag](domain.md#roadmap-item-gathering), in any repository, finished or not, including entries filed later |
| Task | its task id | the task, and the pull requests it links |
| Pull request | its repository and number | the pull request alone |
| Session | its agent and session id | the session, the tasks linked to it, and the pull request on its branch |

A plan counts exactly the entries its roadmap item's bar gathers by tag. These are the entries filed under `+tag` and those carrying the bare tag, as an entry filed before the sigil or tagged `#tag` is stored. A person tag spelled like the plan is not one of them. [Roadmap Item Gathering](domain.md#roadmap-item-gathering) holds that rule, and a goal counts a plan through it in process, so a goal and the roadmap never count a plan differently.

A session is named by its [Session Identity](../sessions/domain.session-log.md#session-identity): the agent and the full id the agent gave it, because a session id is unique only within its agent. The short id the screens show, "Session abcd1234", only finds a session and is never stored. Its **linked tasks** are the tasks whose `session` [Projection Ref](domain.task.md#projection-ref) names its session id. Its **branch pull request** is the newest one whose head is the session's branch, in its resolved repository; a session with no branch or resolved repository has none. Sessions owns the session, the task the link and GitHub the pull request, and all three are read on every reading (local
[ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md)).

Equality is by kind and identity. The attachment also stores the day it was made.

### Goal Progress

```meta
type: value-object
aliases: [progress, done/total, GoalProgress]
related: [.devbook/domain/work/requirements.goals.md#attaching-work-to-a-goal]
```

How much of a goal is [delivered](domain.md#delivered), as `done/total` over its items. Each item counts once:

- [an attached plan counts each of its entries](requirements.goals.md#requirement-an-attached-plan-counts-each-of-its-entries);
- [an attached task counts once with its pull requests](requirements.goals.md#requirement-an-attached-task-counts-once-with-its-pull-requests);
- [an attached pull request counts once](requirements.goals.md#requirement-an-attached-pull-request-counts-once);
- an attached session counts once with its tasks and pull request, a promise that waits for session attachments to be built ([ADR 0097](../../architecture/adr/0097-goals-and-impediments-replace-sprints.md));
- [a task in an attached plan counts once](requirements.goals.md#requirement-a-task-in-an-attached-plan-counts-once).

Beside `done/total` it carries how the open items stand: doing, blocked and to do. An open session is blocked when one of its linked tasks is marked blocked. It is doing when it is running or stalled, its pull request is open or a draft, or a linked task is in progress. Otherwise it is to do. It also carries how many items were done in the last iteration, shown as `+3`. Equality is by value.

### Goal Forecast

```meta
type: value-object
aliases: [forecast, landing date, lands, At risk, On track, GoalForecast]
related: [.devbook/domain/work/requirements.goals.md#the-goals-view]
```

When a goal is expected to land, and whether that is in time. The **landing date** comes from [the goal's done rate over the last four iterations](requirements.goals.md#requirement-a-goal-lands-from-the-done-rate-of-the-last-four-iterations) of the person's chosen [Iteration](domain.md#iteration) length. The open items at that rate give the iterations still needed, and the landing date is the last day of the last of them.

A goal is **At risk** when:

- it [lands after its due date](requirements.goals.md#requirement-a-goal-landing-after-its-due-date-is-at-risk) or, [without one](requirements.goals.md#requirement-a-goal-without-a-due-date-is-at-risk-when-it-lands-after-the-current-iteration), after [next](domain.md#iteration);
- [an open impediment holds it back](requirements.goals.md#requirement-an-open-impediment-puts-its-goal-at-risk), even one that reads [Ready to resolve](domain.md#ready-to-resolve);
- it [did no item in the last four iterations](requirements.goals.md#requirement-a-goal-with-no-recent-done-rate-and-open-items-is-at-risk) and still has open items.

Otherwise it is **On track**. A goal with no open item is On track unless an open impediment holds it back.

## Goal Assignment

```meta
type: domain-service
related: [.devbook/domain/work/domain.goal.invariants.md#goal-assignment, .devbook/domain/work/features.goals.md#attaching-work-to-a-goal]
aliases: [GoalAssignment]
```

Attaches an item to a goal, and holds the one rule that spans goals: an item belongs to at most one goal. It is a service because no single goal can see the others. A plan's entry that another goal holds as an attached task counts in that goal, not in the goal that holds its plan.

An item another goal holds is refused or moved as [its invariant](domain.goal.invariants.md#invariant-an-item-belongs-to-at-most-one-goal) says; the view asks the person first and moves it on yes. Both goals are saved in the same change.

Invocation semantics: command-invoked, on every attach. Its rules are in [its invariants](domain.goal.invariants.md#goal-assignment).
