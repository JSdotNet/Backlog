# Invariants

```meta
type: invariants
```

What the Plan on [`domain.plan.md`](domain.plan.md) enforces.

## Plan

```meta
type: invariants
related: [.devbook/domain/work/domain.plan.md#plan]
```

> The rules the Plan holds its items, milestones and dependencies to. They
> include the rules these parts enforce:
>
> - [Planned Window](domain.plan.md#planned-window);
> - [Milestone](domain.plan.md#milestone);
> - [Roadmap Tag](domain.plan.md#roadmap-tag);
> - [Repository Scope](domain.plan.md#repository-scope);
> - [Planning Lane](domain.plan.md#planning-lane);
> - [Dependency](domain.plan.md#dependency).

### Invariant: An empty plan is valid

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapPlanTests.EmptyPlan_IsAValidPlan
```

A plan with no items and no milestones is a valid plan.
It is what a first run holds, and what is left once everything has been delivered.

Enforced at: structure — `RoadmapPlan.Empty()`; its ordinary test is `RoadmapPlanTests.EmptyPlan_IsAValidPlan`

### Invariant: A cycle is refused

```meta
type: invariant
rule: work.plan.a-cycle-is-refused
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.A_dependency_that_closes_a_cycle_is_refused_and_the_plan_is_left_as_it_was, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.ADirectCycleIsRefused_AndThePlanIsLeftAsItWas, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.AnIndirectCycleIsRefused_HoweverManyStepsAway, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.ACycleThroughAMilestoneIsRefusedToo]
```

A dependency that would close a cycle, directly or through any number of nodes, is refused and leaves the plan as it was (`work.plan.a-cycle-is-refused`).
A cycle already written into a hand-edited file is read as it stands, so the rule is the refusal, not a property of every loaded plan.

Enforced at: `RoadmapPlanRules.ACycleIsRefused` (`work.plan.a-cycle-is-refused`), in `AddDependency()`, which refuses the edge with a conflict coded by the rule id

### Invariant: A dependency names a node in the plan

```meta
type: invariant
rule: work.plan.a-dependency-names-a-node
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.A_dependency_on_something_not_in_the_plan_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.ADependencyOnSomethingNotInThePlan_IsRefused, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RehydrationTests.ADanglingDependencyIsDroppedRatherThanFailingTheLoad, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapPlanTests.RemovingAnItem_AlsoForgetsEveryDependencyOnIt, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapPlanTests.RemovingAMilestone_AlsoForgetsEveryDependencyOnIt]
```

A dependency names an item or milestone in this plan; an edge to an unknown id is refused (`work.plan.a-dependency-names-a-node`).
An edge to nothing is not a weaker plan but a wrong one.

Enforced at: `RoadmapPlanRules.ADependencyNamesANode` (`work.plan.a-dependency-names-a-node`), in `AddDependency()`, which refuses a dependency on an unknown node as not found, and in `Rehydrate()`, which drops a dangling edge; `RemoveItem()` and `RemoveMilestone()` forget every edge to the node they remove

### Invariant: Nothing waits for itself

```meta
type: invariant
rule: work.plan.nothing-waits-for-itself
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Nothing_can_wait_for_itself, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.NothingCanWaitForItself, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanCommandRuleProofs.Nothing_is_made_to_wait_for_itself]
```

A dependency of a node on itself is refused (`work.plan.nothing-waits-for-itself`).

Enforced at: `PlanFieldRules.NothingWaitsForItself` (`work.plan.nothing-waits-for-itself`), in `AddDependency()`; the validation step of the handler pipeline asks it before the handler of `AddDependency` runs

### Invariant: A dependency declared twice is one dependency

```meta
type: invariant
rule: work.plan.a-dependency-declared-twice-is-one
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Declaring_the_same_dependency_twice_succeeds_and_holds_it_once, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.DeclaringTheSameDependencyTwice_ChangesNothingAndSucceeds]
```

Declaring a dependency the plan already holds changes nothing and succeeds, so a node never waits twice on the same node.

Enforced at: `RoadmapPlanRules.ADependencyDeclaredTwiceIsOne` (`work.plan.a-dependency-declared-twice-is-one`), in `AddDependency()`, which succeeds without recording the edge again; `Dependencies.Of()` collapses duplicates when a plan is loaded

### Invariant: A window does not end before it starts

```meta
type: invariant
rule: work.plan.a-window-does-not-end-before-it-starts
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_window_that_ends_before_it_starts_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlannedWindowTests.AWindowThatEndsBeforeItStarts_IsRefusedRatherThanThrown, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanCommandRuleProofs.An_item_is_neither_added_nor_updated_with_a_window_that_ends_before_it_starts, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanCommandRuleProofs.An_item_is_not_rescheduled_to_a_window_that_ends_before_it_starts]
```

A Planned Window ends on or after the day it starts; two dates that do not make one are refused (`work.plan.a-window-does-not-end-before-it-starts`).

Enforced at: `PlanFieldRules.AWindowDoesNotEndBeforeItStarts` (`work.plan.a-window-does-not-end-before-it-starts`), in `PlannedWindow.Create()`, which refuses, and `Of()`, which clamps the end to the start; the validation step of the handler pipeline asks it before the handler of `AddItem`, `UpdateItem` and `RescheduleItem` runs

### Invariant: A window counts both its days

```meta
type: invariant
rule: work.plan.a-window-counts-both-its-days
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_single_day_window_is_one_day_long, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlannedWindowTests.BothEndsAreInclusive_SoASingleDayIsOneDayLong]
```

Both days of a Planned Window are inclusive, so a single-day window is one day long rather than none.

Enforced at: `PlannedWindow.AWindowCountsBothItsDays` (`work.plan.a-window-counts-both-its-days`), in `PlannedWindow.Days`

### Invariant: A milestone is a day

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapPlanTests.AMilestoneIsADay_NotAOneDayItem
```

A Milestone falls on exactly one day and has no duration, which is why it is not a one-day item.

Enforced at: structure — constructor (`Milestone`, which holds a single `On` date and no window)

### Invariant: Planning priority never touches the task

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapPlanTests.PlanningPriority_IsThePlansOwn_AndDoesNotTouchTheLinkedEntry
```

Setting an item's Planning Priority never writes to its linked Task.
The two are different judgements made for different reasons, and collapsing them would mean reprioritising a plan by touching an issue. This and the next rule are the split of *priority* inside Work: a task owns its execution priority, a plan its planning priority and sequence (local ADR 0085 §1).

Enforced at: structure — `Prioritise()`

### Invariant: The task priority never overwrites the plan

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanLinkTests.TheTaskPriority_HasNoWayIntoThePlan
```

A Task's own priority never changes an item's Planning Priority.

Enforced at: structure — all mutations (`RoadmapItem.Prioritise()` is internal, and none of the plan's operations that call it reads a Task)

### Invariant: An unresolved scope alias is kept

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RehydrationTests.AnAliasThatNoLongerResolves_IsKeptRatherThanDeleted
```

A Repository Scope alias the Repository Registry no longer resolves is kept, and reads as unresolved.
Dropping it would silently delete something the person wrote because a supplier's registry changed.

Enforced at: structure — constructor (`RepositoryScope`): `Of()` normalizes the aliases and never looks one up

### Invariant: Scope aliases are normalized and distinct

```meta
type: invariant
rule: work.plan.scope-aliases-are-normalized-and-distinct
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_scope_holds_each_alias_once_trimmed_and_lower_cased_in_one_order, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RepositoryScopeTests.AliasesAreNormalizedTheWayTheSettingsStoreWritesThem, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RepositoryScopeTests.DuplicatesCollapse_AndTypingOrderDoesNotAffectEquality]
```

A Repository Scope holds each alias once, trimmed and in lower case, and two scopes naming the same aliases are equal whatever order they were typed in.
The aliases are written as the settings store writes them, so a scope and the registry compare without translation.

Enforced at: `RepositoryScope.ScopeAliasesAreNormalizedAndDistinct` (`work.plan.scope-aliases-are-normalized-and-distinct`), in `RepositoryScope.Of()`

### Invariant: An empty scope is unfiled

```meta
type: invariant
rule: work.plan.an-empty-scope-is-unfiled
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_scope_of_only_blank_aliases_is_unfiled, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RepositoryScopeTests.AnEmptyScopeIsUnfiled_NotAnError]
```

A Repository Scope with no alias, or only blank ones, is valid and means the work is under no repository.
It is neither an error nor a default repository.

Enforced at: `RepositoryScope.AnEmptyScopeIsUnfiled` (`work.plan.an-empty-scope-is-unfiled`), in `RepositoryScope.Of()`, which drops a blank alias and returns `Unfiled` when none is left

### Invariant: A blank lane is the default lane

```meta
type: invariant
rule: work.plan.a-blank-lane-is-the-default-lane
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_blank_lane_is_the_default_lane, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningLaneTests.BlankIsTheDefaultLane, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningLaneTests.ALaneIsWhateverThePersonCalledIt]
```

A blank Planning Lane is the default lane, and any other name is kept as the person wrote it, trimmed.

Enforced at: `PlanningLane.ABlankLaneIsTheDefaultLane` (`work.plan.a-blank-lane-is-the-default-lane`), in `PlanningLane.Of()`

### Invariant: A task link is only an id

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanLinkTests.ATaskLink_IsABareId_KeptAsGiven_EvenWhenItNamesNoTask
```

A Task Link is a foreign id, and the plan never reads through it to decide anything about itself.

Enforced at: structure — constructor (`RoadmapItem.TaskId` is a bare `Guid?`, set by `LinkTo()`; the module has no Tasks reader)

### Invariant: Every item has a tag

```meta
type: invariant
rule: work.plan.every-item-has-a-tag
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.An_item_added_without_a_tag_gets_one_from_its_title, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.AnItemAddedWithoutATag_GetsOneDerivedFromItsTitle]
```

Every Roadmap Item has exactly one Roadmap Tag, derived from its title when none is given.

Enforced at: `RoadmapPlanRules.EveryItemHasATag` (`work.plan.every-item-has-a-tag`), in the `RoadmapItem` constructor

### Invariant: Renaming keeps the tag

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.RenamingTheTitle_LeavesTheTagAlone, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.UpdatingWithNoTag_RederivesFromTheTitle_BecauseTheFieldWasCleared]
```

Renaming an item's title never changes its tag.
An update that clears the tag field is an edit of the tag rather than a rename, and derives a new one from the title.

Enforced at: structure — `Rename()`

### Invariant: A tag is lowercase kebab-case

```meta
type: invariant
rule: work.plan.a-tag-is-lowercase-kebab-case
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_tag_derived_from_a_title_is_lowercase_kebab_case, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningTagTests.EveryProducedTagMatchesTheAgreedShape, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningTagTests.AnExplicitValueIsNormalizedThroughTheSameRules, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningTagTests.DiacriticsAreFoldedRatherThanDropped]
```

A Roadmap Tag is lowercase kebab-case, whether it was derived from a title or typed by the person.
A tag typed by hand goes through the same slug rule as a derived one, so the two cannot drift apart.

Enforced at: `PlanningTag.ATagIsLowercaseKebabCase` (`work.plan.a-tag-is-lowercase-kebab-case`), in `PlanningTag.From()` and `Of()`, which slugify every value

### Invariant: A title that slugifies to nothing gets the tag item

```meta
type: invariant
rule: work.plan.a-title-that-slugifies-to-nothing-gets-the-tag-item
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.PlanValueRuleProofs.A_title_of_only_punctuation_gets_the_tag_item, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanningTagTests.ATitleThatSlugifiesToNothing_FallsBackToAStableValue]
```

A title the slug rule reduces to nothing gets the tag `item`.
Work needs something to be filed against, and otherwise punctuation, an emoji or a script the slug rule strips would leave an empty tag.

Enforced at: `PlanningTag.ATitleThatSlugifiesToNothingGetsTheTagItem` (`work.plan.a-title-that-slugifies-to-nothing-gets-the-tag-item`), in `PlanningTag.From()` and `Of()`

### Invariant: Two items may share a tag

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.TwoItemsMayShareATag_AndBothAreFound, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.TheDistinctTagsInUseAreReported_OnceEach]
```

A Roadmap Tag already carried by another item is accepted, and asking for that tag returns every item that carries it.
A tag names a grouping rather than one item, so a person may file two items under one tag on purpose.

Enforced at: structure — `AddItem()` and `UpdateItem()` never compare a tag with the other items'; `ItemsTagged()` returns every item carrying it; its ordinary test is `PlanTaggingTests.TwoItemsMayShareATag_AndBothAreFound`

### Invariant: A knowledge ref is never read through

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanLinkTests.AKnowledgeRef_DecidesNothingAboutThePlan, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.ABrainNoteAddress_IsKeptAsWritten_OnAddAndOnUpdate]
```

The plan never reads through a Knowledge Ref to decide anything about itself.

Enforced at: structure — constructor (`KnowledgeReferences`, which holds strings nothing in `RoadmapPlan` resolves)

### Invariant: Links are never validated or repaired

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanLinkTests.ADanglingTaskLinkAndAMissingKnowledgeRef_AreKeptAsWritten, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanTaggingTests.KnowledgeReferencesAreTrimmedAndDeduplicated_OnAdd]
```

A Task Link or a Knowledge Ref may name something that no longer exists, and neither is validated or repaired.

Enforced at: structure — constructor (`RoadmapItem.TaskId` is a bare `Guid?`, and `KnowledgeReferences.Of()` only trims and removes duplicates)

### Invariant: All changes go through the plan

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanLinkTests.APartOfThePlan_ChangesOnlyThroughThePlan
```

Items, milestones and dependencies change only through the plan.

Enforced at: structure — all mutations (every mutator on `RoadmapItem`, `Milestone` and `Dependencies` is internal)

### Invariant: A reschedule leaves the dependencies alone

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanEditingTests.EditingDoesNotTouchDependencies, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanDependencyTests.ReschedulingDoesNotDragTheDependentWorkAlong]
```

Moving or editing an item changes neither its own dependencies nor the window of anything that waits on it.
Dependent work not dragged along is how a date that no longer fits becomes visible.

Enforced at: structure — `Reschedule()` and `UpdateItem()`, which change the one item's window and never its `Dependencies`

### Invariant: A hand move hands the window to the person

```meta
type: invariant
rule: work.plan.a-hand-move-hands-the-window-to-the-person
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Moving_an_imported_window_by_hand_clears_its_import_provenance, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanImportProvenanceTests.Rescheduling_ClearsIt, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanImportProvenanceTests.ALaneOnlyDrop_KeepsIt_BecauseNoDateWasOverruled, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.EditingTheWindow_ClearsTheImportProvenance, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PinItemEndTests.PinEnd_ToTheDateTheImporterPlaced_StillHandsTheWindowToThePerson, integration:dotnet:Backlog.Modules.Work.UnitTests.UI.Roadmap.RoadmapBandKeepUpTests.The_editor_offers_no_update_from_tasks_and_a_save_that_leaves_the_dates_keeps_the_placement]
```

A change to an item's dates clears its `placed_by_import`, and a change that leaves both dates as they were keeps it.
A drop onto another lane, or a Save that leaves the dates alone, overrules no date the importer chose.

Enforced at: `RoadmapPlanRules.AHandMoveHandsTheWindowToThePerson` (`work.plan.a-hand-move-hands-the-window-to-the-person`), in `RoadmapItem.MoveTo()`, which clears the value only when the window changes, and `RoadmapItem.PinEnd()`, which always clears it

### Invariant: The importer never moves a window a person placed

```meta
type: invariant
rule: work.plan.the-importer-never-moves-a-window-a-person-placed
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.An_import_may_not_move_a_window_a_person_placed, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanImportProvenanceTests.TheImporterMayNotMoveAWindowAPersonPlaced, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.PlanImportProvenanceTests.TheImporterMayReplaceItsOwnWindow, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.ImportPlanItemsTests.AReimport_KeepsAWindowMovedByHand_AndStillRevisesTheRest]
```

An import may place again only a window that still carries `placed_by_import`, and is refused for any other (`work.plan.the-importer-never-moves-a-window-a-person-placed`).
Only an import that creates the item anew sets the value, so once a person has placed the window it stays theirs.

Enforced at: `RoadmapPlanRules.TheImporterNeverMovesAWindowAPersonPlaced` (`work.plan.the-importer-never-moves-a-window-a-person-placed`), in `PlaceByImport()`, which refuses with a conflict coded by the rule id; `AddImportedItem()` is the only other operation that sets the value

### Invariant: Gathered tasks outrank a completion by hand

```meta
type: invariant
rule: work.plan.gathered-tasks-outrank-a-completion-by-hand
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.An_item_its_open_tasks_carry_is_not_finished_by_a_hand_set_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.OnceTasksCarryTheItem_TheirProgressWins_OverTheHandSetDay, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.WhenTasksCarryTheItemAndAreAllDone_ItEndsWhenTheLastTaskWasTickedOff, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.OnceTasksCarryTheItem_TheLayoutFollowsTheTasks_NotTheHandSetDay]
```

While an item gathers at least one task, it is finished only when every gathered task is done, and its `completed_on` is kept but not read.
The day is kept rather than cleared, so it reads again if every task leaves the item.

Enforced at: `RoadmapItemCompletion.GatheredTasksOutrankACompletionByHand` (`work.plan.gathered-tasks-outrank-a-completion-by-hand`), in `RoadmapItemCompletion.IsFinished()`, `IsCompletedByHand()` and `FinishedOn()`, the one reading the layout, keep-up, the roadmap's bars and the dashboard share

### Invariant: A devbook chapter does not carry an item

```meta
type: invariant
rule: work.plan.a-devbook-chapter-does-not-carry-an-item
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapGatheringRuleProofs.An_item_that_gathered_only_a_chapter_is_finished_by_its_hand_set_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.AKnowledgeChapter_IsNoTask_SoTheHandSetDayStillCounts, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.AnItemWhoseWorkWasNotRead_ReadsAsHavingGatheredNothing]
```

An item that gathered only devbook chapters is an item no task carries, so its completion by hand counts.
A chapter registers no progress, so it cannot say the work is over.

Enforced at: `RoadmapItemCompletion.ADevbookChapterDoesNotCarryAnItem` (`work.plan.a-devbook-chapter-does-not-carry-an-item`), in `RoadmapItemCompletion.HasTasks()`, which counts gathered backlog entries only

### Invariant: A completion day is not after today

```meta
type: invariant
rule: work.plan.a-completion-day-is-not-after-today
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.The_complete_command_refuses_a_day_after_today_and_saves_nothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.TheCompleteCommand_RefusesADayAfterToday_AndSavesNothing, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.TheCompleteCommand_TakesToday]
```

Completing an item on a day after today is refused and leaves the item as it was (`work.plan.a-completion-day-is-not-after-today`).
Finished work cannot end in the future.

Enforced at: `CompleteItemCommandHandler.ACompletionDayIsNotAfterToday` (`work.plan.a-completion-day-is-not-after-today`), in `CompleteItemCommandHandler`, against today on its clock

### Invariant: Completing again replaces the completion day

```meta
type: invariant
rule: work.plan.completing-again-replaces-the-completion-day
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Completing_a_completed_item_again_keeps_only_the_newest_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.CompleteItem_AgainOnAnotherDay_MovesTheDay]
```

Completing an item that is already completed keeps only the newest day.

Enforced at: `RoadmapPlanRules.CompletingAgainReplacesTheDay` (`work.plan.completing-again-replaces-the-completion-day`), in `RoadmapPlan.CompleteItem()`

### Invariant: Reopening clears the completion day

```meta
type: invariant
rule: work.plan.reopening-clears-the-completion-day
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapPlanRuleProofs.Reopening_an_item_clears_its_completion_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.ReopenItem_ClearsTheDay, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.ReopenItem_OnAnOpenItem_LeavesItOpen]
```

Reopening an item clears its `completed_on`, and reopening an open item changes nothing.

Enforced at: `RoadmapPlanRules.ReopeningClearsTheDay` (`work.plan.reopening-clears-the-completion-day`), in `RoadmapPlan.ReopenItem()`

### Invariant: Completing leaves the window where it was planned

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.CompleteItem_RecordsTheDay_AndLeavesTheWindowWhereItWasPlanned
```

Completing or reopening an item changes its `completed_on` and nothing else, its Planned Window included.

Enforced at: structure — `RoadmapPlan.CompleteItem()` and `ReopenItem()`

### Invariant: Moving or editing a completed item keeps it completed

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.CompleteItemTests.MovingOrEditingACompletedItem_KeepsItCompleted
```

A reschedule, a pinned or unpinned end, a new priority or an edit of a completed item leaves its `completed_on` as it was.
Only Reopen opens it again.

Enforced at: structure — `Reschedule()`, `PinEnd()`, `UnpinEnd()`, `Prioritise()` and `UpdateItem()`, none of which writes `completed_on`

### Invariant: Keep-up never moves an item completed by hand

```meta
type: invariant
related: [.devbook/domain/work/features.plan.md#planning-work-that-has-no-task-yet]
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.TheKeepUpProjection_LeavesAnItemCompletedByHandWhereItWasPlanned
```

The keep-up projection reads an item completed by hand with the window it is stored with, even when the import sized it by its effort.

Enforced at: structure — an item no task carries is never laid out by its effort: `RoadmapItemParts.Of()` places it `Stored`, or `WhereItRan` once a person completed it, and `RoadmapProjection.One()` hands back the stored item for both; its ordinary test is `RoadmapItemCompletionTests.TheKeepUpProjection_LeavesAnItemCompletedByHandWhereItWasPlanned`

### Invariant: What waits on an item completed by hand waits until its completion day

```meta
type: invariant
related: [.devbook/domain/work/features.plan.md#planning-work-that-has-no-task-yet]
rule: work.plan.what-waits-on-a-completion-by-hand-waits-until-its-day
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.Rules.RoadmapCompletionRuleProofs.What_waits_on_an_item_completed_by_hand_is_released_on_its_completion_day, unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.RoadmapItemCompletionTests.WhatWaitsOnAnItemCompletedByHand_IsReleasedWhenItWasCompleted_NotWhenItsWindowEnds]
```

An item completed by hand holds back the items that wait on it until its `completed_on`, not until its planned end.

Enforced at: `RoadmapProjection.WhatWaitsOnACompletionByHandWaitsUntilItsDay` (`work.plan.what-waits-on-a-completion-by-hand-waits-until-its-day`), in `RoadmapProjection.Lay()`, which closes an item completed by hand on its `completed_on`

### Invariant: A window sized by effort is never shorter than its start day

```meta
type: invariant
related: [.devbook/domain/work/features.plan.md#placing-a-plan-in-time]
tests: unit:dotnet:Backlog.Modules.Work.UnitTests.Plans.EffortWindowTests.AWindowIsNeverShorterThanItsStartDay
```

A window sized by its effort, an item's or a part's, runs at least the day it starts, however little effort it gathered.

Enforced at: structure — `EffortWindow.EndFrom()` walks `WorkingHours.LastDayOf()`, which takes the first worked day's whole hours before it can stop, so no branch ends a window before it; its ordinary test is `EffortWindowTests.AWindowIsNeverShorterThanItsStartDay`
