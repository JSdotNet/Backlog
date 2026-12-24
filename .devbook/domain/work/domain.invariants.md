# Invariants

```meta
type: invariants
```

What each domain service and the shared value object on [`domain.md`](domain.md) enforce. The rules of the four aggregates are on [the Task's](domain.task.invariants.md#task), [the Plan's](domain.plan.invariants.md#plan), [the Goal's](domain.goal.invariants.md#goal) and [the Impediment's](domain.impediment.invariants.md#impediment) subpages.

## Occurrence Spawning

```meta
type: invariants
related: [.devbook/domain/work/domain.md#occurrence-spawning]
```

> The rules Occurrence Spawning holds the next occurrence of a repeating task to, whichever save or pull runs it.

### Invariant: The next occurrence carries the repeat and starts fresh

```meta
type: invariant
related: [.devbook/domain/work/requirements.task.md#recurring-tasks]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.A_successor_carries_the_repeat_and_leaves_the_occurrence_behind, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.A_successor_points_at_the_same_devbook_chapters, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.A_completed_repeat_with_no_due_date_spawns_an_undated_successor]
```

The next occurrence carries what [Occurrence Spawning](domain.md#occurrence-spawning) lists as what the repeat is of, and starts at `ready` with everything about the finished occurrence left empty.

Enforced at: structure — `RecurrencePolicy.NextOccurrence()`; its ordinary test is `RecurringTaskTests.A_successor_carries_the_repeat_and_leaves_the_occurrence_behind`

### Invariant: An occurrence has at most one successor

```meta
type: invariant
rule: work.occurrence-spawning.an-occurrence-has-at-most-one-successor
related: [.devbook/domain/work/requirements.task.md#recurring-tasks]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Rules.OccurrenceSpawningRuleProofs.Ticking_an_occurrence_again_spawns_no_second_successor, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.Completing_a_repeating_entry_creates_exactly_one_successor, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.RecurringTaskTests.Unticking_and_ticking_again_keeps_the_one_successor, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_successor_already_pulled_is_not_spawned_again, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.TaskReplicaMergeRecurrenceTests.A_replayed_page_spawns_nothing_more]
```

Each occurrence of a repeating task gets at most one successor, whichever device spawns it and however many ticks reach it.

Enforced at: `OccurrenceSpawning.AnOccurrenceHasAtMostOneSuccessor` (`work.occurrence-spawning.an-occurrence-has-at-most-one-successor`), in `OccurrenceSpawning.SpawnAsync()`, which spawns nothing when a task with `OccurrenceSpawning.SuccessorId()` of the occurrence already exists, live or deleted

## Plan Sequencing

```meta
type: invariants
related: [.devbook/domain/work/domain.md#plan-sequencing]
```

> The rules Plan Sequencing holds its answers about the graph to.

### Invariant: A contradiction is reported, never corrected

```meta
type: invariant
rule: work.plan-sequencing.a-contradiction-is-reported-never-corrected
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Work_opening_before_what_it_waits_on_closes_is_accepted_and_reported, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.OverlappingDatesAcrossADependency_AreReportedNotRefused, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.ReschedulingDoesNotDragTheDependentWorkAlong, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanEditingTests.EditingDatesIntoAContradiction_IsAllowedAndReported]
```

A change that makes work open on or before the close of what it waits on is accepted, and the contradiction is reported, never refused or repaired.
A plan may be temporarily wrong, because that is how a person finds out a date does not fit.

Enforced at: `PlanSequencing.AContradictionIsReportedNeverCorrected` (`work.plan-sequencing.a-contradiction-is-reported-never-corrected`), in `PlanSequencing.Contradictions()`, a pure query over the nodes; `AddDependency()`, `Reschedule()` and `UpdateItem()` accept the change that makes one

## Roadmap Item Gathering

```meta
type: invariants
related: [.devbook/domain/work/domain.md#roadmap-item-gathering]
```

> The rules Roadmap Item Gathering holds its totals to, whoever asks for them.

### Invariant: Registered effort is summed

```meta
type: invariant
rule: work.roadmap-item-gathering.registered-effort-is-summed
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.The_total_is_the_sum_of_every_registered_estimate, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupDtoTotalsTests.AMixOfEstimatedAndUnestimated_SumsTheOne_AndCountsTheOther]
```

An item's total registered effort is the sum of the story points registered on what it gathers.

Enforced at: `RoadmapItemRollupDto.RegisteredEffortIsSummed` (`work.roadmap-item-gathering.registered-effort-is-summed`), in `RoadmapItemRollupDto.TotalEffort`

### Invariant: No estimate is invented

```meta
type: invariant
rule: work.roadmap-item-gathering.no-estimate-is-invented
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.Unestimated_work_adds_nothing_to_the_total_and_is_counted_as_unestimated, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupDtoTotalsTests.Null_ContributesNothing_ButRaisesTheUnestimatedCount]
```

Gathered work that registered no estimate adds nothing to the total, and is counted as unestimated instead.

Enforced at: `RoadmapItemRollupDto.NoEstimateIsInvented` (`work.roadmap-item-gathering.no-estimate-is-invented`), in `RoadmapItemRollupDto.UnestimatedCount`, `EstimatedCount` and `TotalEffort`

### Invariant: Something reached both ways is counted once

```meta
type: invariant
rule: work.roadmap-item-gathering.something-reached-both-ways-is-counted-once
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.Something_reached_by_name_and_by_tag_is_gathered_once_and_wears_both, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupMergeTests.TheSameThingReachedBothWays_isCountedOnce_andWearsBoth, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupMergeTests.Keys_compareCaseInsensitively_soOneThingIsNotTwo, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AnEntryBothLinkedAndTagged_IsCountedOnce_WearingBoth, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AChapterBothReferencedAndRoadmapTagged_IsCountedOnce_WearingBoth, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderBrainTests.GatheringByTag_ReachesEveryNoteNamingTheTag_CaseInsensitively_OnceEach]
```

A task, chapter or Brain note an item reaches both by name and by tag appears once in what it gathers, marked as reached both ways.
A person deciding whether a link is safe to remove needs to see that the tag still holds the work.

Enforced at: `RoadmapRollup.SomethingReachedBothWaysIsCountedOnce` (`work.roadmap-item-gathering.something-reached-both-ways-is-counted-once`), in `RoadmapRollup.Merge()`, keyed without regard to case; `RoadmapItemRollupBuilder` reads each entry once and marks it reached both ways

### Invariant: A plan tag matches with or without its sigil

```meta
type: invariant
rule: work.roadmap-item-gathering.a-plan-tag-matches-with-or-without-its-sigil
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.An_entry_wearing_the_plan_sigil_is_gathered_by_the_bare_slug, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AnEntryWearingThePlanSigil_AndOneWearingTheBareSlug_BothRollUp, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.APersonTagSpellingTheSlug_DoesNotRollUp]
```

A task tagged `+slug` and a task tagged with the bare `slug` are both gathered by the item whose tag is `slug`, and a task tagged `@slug` is not.
A task tagged before the [Plan Sigil](domain.md#plan-sigil) existed still counts toward its item.

Enforced at: `PlanTagMatch.APlanTagMatchesWithOrWithoutItsSigil` (`work.roadmap-item-gathering.a-plan-tag-matches-with-or-without-its-sigil`), in `PlanTagMatch.Carries()` and `SlugsCarried()`, which lift only a leading `+` before comparing; `RoadmapItemRollupBuilder` gathers by `Carries()`

### Invariant: Unknown progress is never finished

```meta
type: invariant
rule: work.roadmap-item-gathering.unknown-progress-is-never-finished
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.Something_that_registered_no_progress_is_not_done, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupDtoProgressTests.SomethingThatRegisteredNoProgress_IsNotDone, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AKnowledgeChapter_RegistersNoProgress]
```

A gathered thing that registered no progress, as a devbook chapter does, carries none and never reads as done.
Progress has four states, and unknown is not a fifth.

Enforced at: `RoadmapGatheredLink.UnknownProgressIsNeverFinished` (`work.roadmap-item-gathering.unknown-progress-is-never-finished`), in `RoadmapGatheredLink.IsDone`, true only for `RoadmapProgress.Done`

### Invariant: A wait on work the item did not gather is dropped

```meta
type: invariant
rule: work.roadmap-item-gathering.a-wait-on-work-the-item-did-not-gather-is-dropped
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.A_dependency_on_something_the_item_did_not_gather_is_not_carried, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.ADependencyOnSomethingTheItemDidNotGather_IsNotCarried, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.ADependencyOnSomethingAbsent_OrdersNothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupWaveTests.AWaitOnSomethingNotGathered_CountsAsNothing]
```

A gathered thing carries as its dependencies only the other things this same item gathered.
A wait on work outside the item still blocks that work, but it is not an edge between two things the item can draw.

Enforced at: `RoadmapItemRollupBuilder.AWaitOnWorkTheItemDidNotGatherIsDropped` (`work.roadmap-item-gathering.a-wait-on-work-the-item-did-not-gather-is-dropped`), in `RoadmapItemRollupBuilder.GatheredDependencies()`; `RoadmapRollup.InDependencyOrder()` ignores a key that is not in the list

### Invariant: Finished effort counts registered estimates only

```meta
type: invariant
rule: work.roadmap-item-gathering.finished-effort-counts-registered-estimates-only
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.Finished_effort_sums_only_the_estimates_of_finished_work, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupDtoProgressTests.DoneEffort_SumsOnlyWhatIsFinished_AndTotalEffortStillSumsTheLot, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupDtoProgressTests.FinishedWorkThatRegisteredNoEstimate_RaisesTheDoneCount_ButNotTheDoneEffort]
```

The finished effort is the sum of the estimates registered on finished work, and the finished count counts every finished thing, estimated or not.
A reading from effort alone would overstate how far along an item is as soon as finished work turned out to be unsized.

Enforced at: `RoadmapItemRollupDto.FinishedEffortCountsRegisteredEstimatesOnly` (`work.roadmap-item-gathering.finished-effort-counts-registered-estimates-only`), in `RoadmapItemRollupDto.DoneEffort`; `RoadmapItemRollupDto.DoneCount` counts every finished thing

### Invariant: An entry's own dates win over its sessions'

```meta
type: invariant
rule: work.roadmap-item-gathering.an-entrys-own-dates-win-over-its-sessions
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.A_start_the_entry_recorded_wins_over_its_sessions, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AnEntrysOwnDates_WinOverItsSessions]
```

A gathered entry's start and end come from the dates the task recorded on it, and a linked AI session supplies only a date the entry lacks.

Enforced at: `RoadmapItemRollupBuilder.AnEntrysOwnDatesWinOverItsSessions` (`work.roadmap-item-gathering.an-entrys-own-dates-win-over-its-sessions`), in `RoadmapItemRollupBuilder.Dates()`

### Invariant: A session never ends open work

```meta
type: invariant
rule: work.roadmap-item-gathering.a-session-never-ends-open-work
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.A_session_that_ended_does_not_end_open_work, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.AnUndatedEntry_WithLinkedSessions_StartsWithTheFirstSession, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.NeedsSessionDates_OnlyForAnEntryWithSessionsAndAMissingDate]
```

A linked session dates the end of an entry only when the entry's work is over.
A session ending says nothing about open work being finished.

Enforced at: `RoadmapItemRollupBuilder.ASessionNeverEndsOpenWork` (`work.roadmap-item-gathering.a-session-never-ends-open-work`), in `RoadmapItemRollupBuilder.Dates()`; `NeedsSessionDates()` asks for a session's dates only for an entry missing one

### Invariant: Nothing is placed before what it waits on

```meta
type: invariant
rule: work.roadmap-item-gathering.nothing-is-placed-before-what-it-waits-on
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.A_step_comes_after_the_one_it_waits_on_whatever_order_it_arrived_in, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.AStepComesAfterTheOneItWaitsOn_WhateverOrderItArrivedIn, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.AChain_ComesOutInChainOrder, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.EveryStepComesBackExactlyOnce]
```

In the order of an item's steps, every step comes after each gathered step it waits on.

Enforced at: `RoadmapRollup.NothingIsPlacedBeforeWhatItWaitsOn` (`work.roadmap-item-gathering.nothing-is-placed-before-what-it-waits-on`), in `RoadmapRollup.InDependencyOrder()`

### Invariant: Steps equally free keep the order they were gathered in

```meta
type: invariant
rule: work.roadmap-item-gathering.steps-equally-free-keep-the-order-they-were-gathered-in
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.Steps_free_at_once_come_out_in_the_order_they_were_gathered, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.TwoStepsWaitingOnNothing_KeepTheOrderTheyArrivedIn, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.AStepFreedLaterStillLosesATieToOneThatArrivedEarlier]
```

Of two steps equally free to go next, the one gathered first comes first.
The order invents no ranking of its own.

Enforced at: `RoadmapRollup.StepsEquallyFreeKeepTheOrderTheyWereGatheredIn` (`work.roadmap-item-gathering.steps-equally-free-keep-the-order-they-were-gathered-in`), in `RoadmapRollup.InDependencyOrder()`, which picks the earliest free step

### Invariant: A cycle of waits is released at the earliest waiter

```meta
type: invariant
rule: work.roadmap-item-gathering.a-cycle-of-waits-is-released-at-the-earliest-waiter
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.A_cycle_is_broken_at_the_step_gathered_first, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.ACycle_FallsBackToAppearanceOrder_RatherThanThrowing, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupOrderTests.WorkDownstreamOfACycle_StillLandsAfterIt, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapRollupWaveTests.ACycle_StillPlacesEveryStepExactlyOnce]
```

When every remaining step waits on another, the earliest gathered of them is released and the ordering goes on, rather than the item being refused.
A person may write a cycle of tasks, so a typed `after:` must not break the reading.

Enforced at: `RoadmapRollup.ACycleOfWaitsIsReleasedAtTheEarliestWaiter` (`work.roadmap-item-gathering.a-cycle-of-waits-is-released-at-the-earliest-waiter`), in `RoadmapRollup.InDependencyOrder()`, which releases the earliest waiter when no step is free

### Invariant: A whole plan is gathered the way each item is

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.BuildPlan_AgreesWithBuild_ForTheSameItem
```

Gathering every item of a plan in one pass answers each item exactly as gathering that item alone does.

Enforced at: structure — `RoadmapItemRollupBuilder.BuildPlan()`, which builds each item through the same `Build()` over one read of each supplier; its ordinary test is `RoadmapItemRollupBuilderTests.BuildPlan_AgreesWithBuild_ForTheSameItem`

### Invariant: Every item of a plan is answered

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemRollupBuilderTests.BuildPlan_AnswersEveryItem_IncludingTheOnesThatGatheredNothing
```

A plan-wide gathering holds an answer for every item of the plan, and an item that gathered nothing answers empty.
"Gathered nothing" is then never confused with "was not asked about".

Enforced at: structure — `RoadmapItemRollupBuilder.BuildPlan()`; its ordinary test is `RoadmapItemRollupBuilderTests.BuildPlan_AnswersEveryItem_IncludingTheOnesThatGatheredNothing`

### Invariant: Gathering never writes

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.RoadmapItemRollupServiceReadOnlyTests.Gathering_an_item_and_a_whole_plan_only_reads
```

Gathering changes nothing in the plan, in a task, in a chapter or in a Brain note, and stores none of what it reads, the actual dates included.
An unreachable supplier therefore shrinks a total rather than corrupting a plan.

Enforced at: structure — `IRoadmapItemRollup`, whose two operations only answer; `RoadmapItemRollupService` calls nothing on the backlog but `ListAsync()` and nothing on the Brain but `IRoadmapBrainNotes.ReadAsync()`, and `RoadmapItemRollupBuilder` is a pure function

## My Day

```meta
type: invariants
related: [.devbook/domain/work/domain.md#my-day]
```

> The rules My Day holds the tasks and the plans a person picked for today to.

### Invariant: A task and a plan are in My Day by one rule

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.MyDayTests, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.A_plan_stamped_today_is_in_My_Day_and_one_on_no_day_or_a_later_day_is_not, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanMyDayTests.With_Clear_My_Day_overnight_off_an_unfinished_plan_carries_over_and_a_finished_one_does_not]
```

Whether a task or a plan is in today's My Day is answered by the same rule over its date, today, the day it was finished and the Clear My Day overnight setting.
Two rules would let a plan and its own entries disagree about today.

Enforced at: structure — `MyDay.Includes()` in `Backlog.Modules.Work.Contracts`, which the plan's reading calls with the plan's date and the day its last entry was ticked off; its ordinary test is `MyDayTests`

### Invariant: Putting a plan on My Day never moves its window

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PutPlanOnMyDayTests.Putting_a_plan_on_My_Day_stamps_its_item_and_leaves_the_window_where_it_was_planned
```

Setting or clearing a plan's My Day date leaves its Planned Window where it was.
My Day is this morning's choice, not a plan for when the work happens.

Enforced at: structure — `RoadmapPlan.PutPlanOnMyDay()`

### Invariant: Every item carrying the tag takes the date

```meta
type: invariant
rule: work.plan.every-item-carrying-the-tag-takes-the-date
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Putting_a_plan_on_my_day_dates_every_item_that_carries_its_tag, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PutPlanOnMyDayTests.A_shared_tag_is_one_plan_so_every_item_carrying_it_takes_the_date]
```

Putting a plan on My Day dates every Roadmap Item that carries its tag, because a shared tag is one plan.

Enforced at: `RoadmapPlanRules.EveryItemCarryingTheTagTakesTheDate` (`work.plan.every-item-carrying-the-tag-takes-the-date`), in `RoadmapPlan.PutPlanOnMyDay()`

## Iteration

```meta
type: invariants
related: [.devbook/domain/work/domain.md#shared-value-objects, .devbook/domain/work/domain.md#iteration]
```

> The rules every iteration window keeps, whatever its length. The
> [Iteration](domain.md#iteration) is the one shared value object in this context, so
> this chapter holds the rules of the `## Shared Value Objects` grouping under its name.

### Invariant: An iteration has one of four lengths

```meta
type: invariant
rule: work.iteration.one-of-four-lengths
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.IterationRuleProofs.A_length_that_is_none_of_the_four_is_refused]
```

An iteration's length is Day, Week, Two weeks or Month; a window of any other length is refused.

Enforced at: `IterationRules.OneOfFourLengths` (`work.iteration.one-of-four-lengths`), in `Iterations.Current()` and the step behind `Previous()` and `Following()`, which throw an `ArgumentOutOfRangeException` naming the rule: an undefined length is a caller's bug

### Invariant: A week runs Monday to Friday

```meta
type: invariant
rule: work.iteration.week-runs-monday-to-friday
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.IterationRuleProofs.A_Saturday_reads_the_Monday_to_Friday_after_it_as_next, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Week_on_a_Saturday_reads_the_week_before_and_the_week_after, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Week_on_a_Wednesday_reads_its_own_week_as_next]
```

A Week window starts on a Monday and ends on the Friday after it.

Enforced at: `IterationRules.WeekRunsMondayToFriday` (`work.iteration.week-runs-monday-to-friday`), in `Iterations.Current()`

### Invariant: Two-week windows keep to their start

```meta
type: invariant
rule: work.iteration.two-weeks-keep-to-their-start
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.IterationRuleProofs.Two_weeks_count_whole_fortnights_from_a_midweek_start, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Two_weeks_keep_to_the_start_date, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Two_weeks_count_back_from_a_start_after_today, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Two_weeks_without_a_start_count_from_the_Monday_of_this_week]
```

A Two weeks window starts on the two-week start or a whole number of fourteen days from it, and lasts fourteen days; until a start is chosen it counts from the Monday of the current week.

Enforced at: `IterationRules.TwoWeeksKeepToTheirStart` (`work.iteration.two-weeks-keep-to-their-start`), in `Iterations.Current()`

### Invariant: A month is a calendar month

```meta
type: invariant
rule: work.iteration.month-is-a-calendar-month
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.IterationRuleProofs.A_day_mid_month_reads_its_calendar_month, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Month_reads_the_calendar_month, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Month_in_January_reads_December_of_the_year_before_as_last]
```

A Month window starts on the first day of a calendar month and ends on its last day.

Enforced at: `IterationRules.MonthIsACalendarMonth` (`work.iteration.month-is-a-calendar-month`), in `Iterations.Current()`

### Invariant: Last comes just before next

```meta
type: invariant
rule: work.iteration.last-comes-just-before-next
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.Rules.IterationRuleProofs.Last_is_the_week_directly_before_next, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Day_on_a_Monday_reads_the_Friday_before_and_the_Monday, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Day_steps_over_a_blocked_date, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Following_steps_one_window_forward, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.History_reads_four_windows_ending_with_last_oldest_first]
```

The last window is the window of the same length directly before the next window, and no window of that length lies between them.

Enforced at: `IterationRules.LastComesJustBeforeNext` (`work.iteration.last-comes-just-before-next`), in `Iterations.Previous()` and `Iterations.Following()`

### Invariant: A Day window is a worked day

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Day_on_a_Saturday_reads_the_next_Monday_and_the_Friday_before, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.Day_steps_over_a_blocked_date, unit:dotnet:Backlog.Modules.Work.UnitTests.Goals.IterationsTests.A_week_with_no_worked_day_reads_Day_as_Monday_to_Friday]
```

A Day window, and each one before or after it, falls on a worked date of the person's working week, and a week with no worked day reads as Monday to Friday. After 380 dates in a row without a worked one, the step takes the next weekday even when it is blocked.

Enforced at: structure — `Iterations.Current()`, `Iterations.Previous()` and `Iterations.Following()`; its ordinary test is `IterationsTests.Day_steps_over_a_blocked_date`
