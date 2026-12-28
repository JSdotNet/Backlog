# Invariants

```meta
type: invariants
```

What each aggregate and domain service on [`domain.md`](domain.md) enforces, one chapter
each, with the unit tests that prove each rule.

## Factory Configuration

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#factory-configuration, .devbook/domain/factory/domain.md#factory-checker]
```

> What a configuration must satisfy before Backlog proposes it or a run pins it.

### Invariant: A configuration passes only when it trips no refusal

```meta
type: invariant
rule: factory.factory-configuration.passes-only-without-a-refusal
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.An_edit_that_fails_the_checker_is_never_committed_and_never_reaches_github, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.A_stored_configuration_the_checker_refuses_is_not_exported, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.A_committed_file_the_checker_refuses_is_never_pinned, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConformanceVectorTests.Every_vector_agrees_with_the_checker, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConformanceVectorTests.Every_refusal_the_contract_lists_has_an_invalid_vector_and_a_valid_one_exists, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryBlockNamesTests.The_earlier_name_beside_a_new_one_is_refused_at_its_step_alone]
```

A configuration passes only when it breaks none of the factory contract's refusals:

| Code | A configuration that |
| --- | --- |
| `shape` | breaks the schema, or is not JSON |
| `unknown-block` | names a phase outside delivery's blocks for the lane's flow, or `phase-plan` beside `phase-structure` or `phase-reproduce` |
| `prompt-text` | carries prompt text on a phase or check step |
| `missing-required-block` | has a lane without a block its flow requires |
| `kind-unclaimed` | leaves a kind of either flow unclaimed |
| `kind-claimed-twice` | has two lanes claim one kind; `arc42` and `architecture` are one |
| `personal-validation-bypassed` | reaches Create Pull Request without Personal Validation |
| `shared-start` | starts other than Update Base then Scope, or puts either in a lane |
| `unknown-condition` | holds an `appliesWhen` key other than `target` and `paths`, or `unlessSmall` off Personal Validation |
| `personal-validation-condition` | limits Personal Validation other than to the default branch, alone or with `unlessSmall` |
| `pair-broken` | pairs a step where the contract does not allow it |
| `continue-diverges` | gives a `continue` step another agent, model or effort than the step before it |
| `sliced-without-slices` | slices a step that does not follow Implement |
| `hand-back-unbudgeted` | has a paired step with no budget of its own hand back to an earlier step |
| `unbounded-cycle` | has a cycle with no budget on any of its steps |
| `unknown-outcome` | has a `next` key its block never reports |
| `unknown-field` | has a key outside the step's fields |
| `personal-validation-field` | gives Personal Validation a key but `gate`, `next`, `appliesWhen` |
| `fact-gate-timeout` | has a fact gate without a timeout |
| `pr-checks-before-validation` | reaches `pr-checks` before Personal Validation |
| `unknown-step` | names a step its lane does not hold |
| `missing-edge` | leaves an outcome its block reports without an edge |

Enforced at: `FactoryConfigurationRules.PassesOnlyWithoutARefusal` (`factory.factory-configuration.passes-only-without-a-refusal`), in `FactoryConfigurations.SaveAsync()` and `ExportAsync()`, `FactorySequencing.RequireAccepted()`

### Invariant: A configuration that breaks the schema is refused shape alone

```meta
type: invariant
rule: factory.factory-configuration.bad-shape-is-refused-alone
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.A_key_the_schema_does_not_hold_is_refused_shape_alone, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryCheckerTests.A_bad_value_anywhere_is_refused_shape_alone, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryCheckerTests.Text_that_is_not_a_configuration_is_refused_shape]
```

Text that is not JSON, or JSON the schema refuses, trips `shape` and no other code
(`shape`). The other rules read a well-formed graph.

Enforced at: `FactoryConfigurationRules.BadShapeIsRefusedAlone` (`factory.factory-configuration.bad-shape-is-refused-alone`), in `FactoryChecker.Check()`

### Invariant: Every refusal found is reported

```meta
type: invariant
rule: factory.factory-configuration.every-refusal-is-reported-once
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.Two_unknown_keys_on_one_step_are_one_refusal, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryCheckerTests.Every_refusal_found_is_reported_not_only_the_first, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryCheckerTests.A_refusal_says_where_it_applies]
```

A well-formed configuration is answered with every refusal it trips, each once, each
with where it applies.

Enforced at: `FactoryConfigurationRules.EveryRefusalIsReportedOnce` (`factory.factory-configuration.every-refusal-is-reported-once`), in `FactoryChecker.Check()`

### Invariant: A committed level is refused

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_committed_level_is_refused_as_shape_and_starts_no_run]
```

A configuration that commits a `level` under `autonomy` is refused (`shape`), so no file
raises a repository's autonomy.

Enforced at: structure — the schema's `autonomy` object, which holds no `level`, read by `FactoryShape.IsValid()`; its ordinary test is `FactorySequencingTests.A_committed_level_is_refused_as_shape_and_starts_no_run`

### Invariant: The retired withReview is refused

```meta
type: invariant
rule: factory.factory-configuration.a-key-outside-a-steps-fields-is-refused
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.FactoryConfigurationRuleProofs.The_retired_with_review_is_refused, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryConformanceVectorTests.The_retired_with_review_is_refused_and_with_previous_is_accepted]
```

A step carrying `withReview` is refused (`unknown-field`); `withPrevious` replaced it.

Enforced at: `FactoryConfigurationRules.AKeyOutsideAStepsFieldsIsRefused` (`factory.factory-configuration.a-key-outside-a-steps-fields-is-refused`), in `FactoryChecker.Check()`

## Autonomy Record

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#autonomy-record, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#24-only-the-person-raises-a-level-and-the-ceiling-caps-it]
```

> How the level may move, and what caps the level a run applies.

### Invariant: A raise goes up exactly one level

```meta
type: invariant
rule: factory.autonomy-record.a-raise-goes-up-one-level
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.Nothing_is_above_dark, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Raising_goes_one_level_after_windows_hello, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Nothing_is_above_dark]
```

A raise moves the level one step up, and a repository at Dark has nothing above it.

Enforced at: `AutonomyRecordRules.ARaiseGoesUpOneLevel` (`factory.autonomy-record.a-raise-goes-up-one-level`), in `FactoryAutonomy.RaiseAsync()`

### Invariant: A raise needs every precondition of its target

```meta
type: invariant
rule: factory.autonomy-record.a-raise-needs-every-precondition
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.Raising_to_factory_is_refused_without_asking_while_a_precondition_is_missing, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Raising_to_factory_is_refused_without_asking_while_a_precondition_is_missing, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Raising_from_manual_to_assisted_needs_only_the_ceiling]
```

A raise with any precondition of its target missing writes nothing and asks no
Windows Hello.

Enforced at: `AutonomyRecordRules.ARaiseNeedsEveryPrecondition` (`factory.autonomy-record.a-raise-needs-every-precondition`), in `FactoryAutonomy.RaiseAsync()`

### Invariant: A fact that cannot be read counts as missing

```meta
type: invariant
rule: factory.autonomy-record.an-unread-fact-counts-as-missing
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.A_fact_that_could_not_be_read_counts_as_missing, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_fact_that_could_not_be_read_counts_as_missing]
```

Required checks or branch protection that cannot be read are a missing precondition, so
a raise never passes on an unknown. A ceiling that cannot be read allows no more than Assisted.

Enforced at: `AutonomyRecordRules.AnUnreadFactCountsAsMissing` (`factory.autonomy-record.an-unread-fact-counts-as-missing`), in `FactoryAutonomy.Preconditions()`; an unread ceiling reads as `AutonomyLevels.DefaultCeiling`

### Invariant: A raise lands only on the level it was asked from

```meta
type: invariant
rule: factory.autonomy-record.a-raise-lands-only-where-it-was-asked-from
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.A_lower_while_windows_hello_asks_keeps_the_raise_from_landing, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.Clearing_the_protected_paths_while_windows_hello_asks_keeps_the_raise_from_landing, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.A_lower_while_windows_hello_asks_keeps_the_raise_from_landing, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Clearing_the_protected_paths_while_windows_hello_asks_keeps_the_raise_from_landing]
```

A level change, or a cleared precondition the record holds, while Windows Hello asks
keeps the raise from landing.

Enforced at: `AutonomyRecordRules.ARaiseLandsOnlyWhereItWasAskedFrom` (`factory.autonomy-record.a-raise-lands-only-where-it-was-asked-from`), in `FactoryAutonomy.RaiseAsync()`

### Invariant: A lower never raises

```meta
type: invariant
rule: factory.autonomy-record.a-lower-never-raises
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.Lower_never_raises, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Lower_never_raises, unit:dotnet:Backlog.Modules.Factory.UnitTests.FactoryAutonomyTests.Lowering_needs_no_confirmation_and_may_skip_levels]
```

A lower takes any level below the current one, and a target that is not below changes
nothing.

Enforced at: `AutonomyRecordRules.ALowerNeverRaises` (`factory.autonomy-record.a-lower-never-raises`), in `FactoryAutonomy.Lower()`

### Invariant: A run applies the lower of level and ceiling

```meta
type: invariant
rule: factory.autonomy-record.a-run-applies-the-lower-of-level-and-ceiling
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.A_level_above_its_ceiling_applies_as_the_ceiling, unit:dotnet:Backlog.Modules.Factory.UnitTests.AutonomyLevelsTests.A_run_applies_the_lower_of_level_and_ceiling, unit:dotnet:Backlog.Modules.Factory.UnitTests.AutonomyLevelsTests.Anything_else_reads_assisted]
```

The effective level is the lower of the person's level and the committed ceiling, and
a missing or damaged ceiling reads Assisted. The brief that started a run may hold it to a
lower level still, and never to a higher one.

Enforced at: `AutonomyLevels.ARunAppliesTheLowerOfLevelAndCeiling` (`factory.autonomy-record.a-run-applies-the-lower-of-level-and-ceiling`), in `AutonomyLevels.Effective()`; a missing or damaged ceiling is read as Assisted by `AutonomyLevels.ReadCeiling()`

### Invariant: A pulled level applies only when lower and set later

```meta
type: invariant
rule: factory.autonomy-record.a-pulled-level-applies-only-when-lower-and-later
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.AutonomyRecordRuleProofs.A_lower_set_before_this_devices_raise_does_not_apply, unit:dotnet:Backlog.Modules.Factory.UnitTests.AutonomyReplicasTests.A_lower_level_set_later_applies, unit:dotnet:Backlog.Modules.Factory.UnitTests.AutonomyReplicasTests.A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied]
```

A level from another device replaces this device's only when it is lower and was set
later; a higher one is kept as the other device's and not applied.

Enforced at: `AutonomyRecordRules.APulledLevelAppliesOnlyWhenLowerAndLater` (`factory.autonomy-record.a-pulled-level-applies-only-when-lower-and-later`), in `AutonomyReplicas.Merge()`

## Sequencer Run

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#sequencer-run, .devbook/domain/factory/domain.md#lane-walker]
```

> How a run moves through its lane and which answers its gates take.

### Invariant: A step reported out of turn is refused

```meta
type: invariant
rule: factory.sequencer-run.a-step-out-of-turn-is-refused
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.A_step_reported_out_of_turn_or_with_an_outcome_its_block_does_not_report_is_refused, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.An_outcome_the_shared_start_does_not_report_is_refused, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.An_outcome_a_lane_steps_block_does_not_report_is_refused, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.An_outcome_a_ship_block_does_not_report_is_refused, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.LaneWalkerTests.A_step_reported_out_of_turn_or_with_an_outcome_its_block_does_not_report_is_refused]
```

A run takes an outcome only for the step it stands at (`sequencer.wrong_step`), and only
one that step's block reports (`sequencer.unknown_outcome`).

Enforced at: `SequencerRunRules.AStepOutOfTurnIsRefused` (`factory.sequencer-run.a-step-out-of-turn-is-refused`), in `LaneWalker.Complete()` and `ShipFlow.CompleteStepAsync()`

### Invariant: A spent budget takes the block's first outcome

```meta
type: invariant
rule: factory.sequencer-run.a-spent-budget-takes-the-first-outcome
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.A_spent_review_budget_goes_on_by_reviews_first_outcome_not_round_again, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.LaneWalkerTests.A_spent_review_budget_goes_on_by_reviews_first_outcome_not_round_again, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.LaneWalkerTests.The_ready_checks_missing_spends_its_budget_and_once_spent_goes_on_by_ready]
```

A step whose budget is spent takes its block's first outcome instead of handing back to
an earlier step, so no step hands back past its budget.

Enforced at: `SequencerRunRules.ASpentBudgetTakesTheFirstOutcome` (`factory.sequencer-run.a-spent-budget-takes-the-first-outcome`), in `LaneWalker.Complete()`

### Invariant: Only a measured small change passes Personal Validation into the default branch

```meta
type: invariant
rule: factory.sequencer-run.only-a-small-change-passes-validation
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.A_small_change_to_a_path_its_lane_does_not_list_holds_personal_validation, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.SmallChangeTests.Only_a_change_within_every_limit_passes, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.SmallChangeTests.A_path_on_the_never_list_is_never_small, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.SmallChangeTests.A_target_not_known_to_be_the_default_branch_passes_nothing, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.SmallChangeTests.Limits_outside_the_contract_pass_nothing, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_small_change_into_the_default_branch_passes_personal_validation, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_change_that_is_not_provably_small_holds_personal_validation, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_small_change_in_a_run_held_at_manual_holds_personal_validation]
```

Where a lane sets `unlessSmall`, a change passes only when git measured it, it is within the lane's
files and lines, and every path is one the lane lists. A path on the walker's never-small list, or one
the repository protects, never passes, and neither does any change at Manual or on a target not known
to be the default branch. A fixer's brief holds its run at Manual, so its change never passes either.

Enforced at: `SequencerRunRules.OnlyASmallChangePassesValidation` (`factory.sequencer-run.only-a-small-change-passes-validation`), in `LaneWalker.Complete()`

### Invariant: An unknown target or change set holds a gate

```meta
type: invariant
rule: factory.sequencer-run.an-unknown-fact-holds-the-gate
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.An_unknown_target_or_default_branch_holds_the_gate, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.GateConditionsTests.An_unknown_target_or_default_branch_holds_the_gate, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.GateConditionsTests.Paths_apply_when_the_change_touches_one_and_unknown_paths_hold_the_gate]
```

A gate applies unless a known fact fails its condition, so missing knowledge only
holds a run back.

Enforced at: `SequencerRunRules.AnUnknownFactHoldsTheGate` (`factory.sequencer-run.an-unknown-fact-holds-the-gate`), in `GateConditions.Evaluate()`

### Invariant: An answer from before the gate does not count

```meta
type: invariant
rule: factory.sequencer-run.an-answer-from-before-the-gate-does-not-count
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.An_answer_from_before_the_gate_is_no_answer, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactoryGatesTests.An_answer_given_before_the_run_reached_the_approval_gate_does_not_count, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.An_answer_from_before_the_gate_or_a_stand_ins_echo_is_no_persons]
```

A gate takes only an answer given after the run reached it.

Enforced at: `SequencerRunRules.AnAnswerFromBeforeTheGateDoesNotCount` (`factory.sequencer-run.an-answer-from-before-the-gate-does-not-count`), in `FactorySequencing.PersonAnswer()`

### Invariant: A run's level only falls

```meta
type: invariant
rule: factory.sequencer-run.a-runs-level-only-falls
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.SequencerRunRuleProofs.A_level_raised_since_the_start_does_not_reach_the_run, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_level_lowered_since_the_start_applies_at_the_next_gate_and_a_raised_one_does_not, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_level_pulled_from_another_device_lowers_a_run_at_its_next_gate_and_never_raises_one]
```

A level lowered since the run started applies at its next gate, and a raised one waits
for the next run.

Enforced at: `AutonomyLevels.ARunsLevelOnlyFalls` (`factory.sequencer-run.a-runs-level-only-falls`), in `AutonomyLevels.InFlight()`, which the sequencer, the ship flow and the merge queue ask

## Ship Watch

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#ship-watch]
```

> What bounds a watch and what it queues.

### Invariant: A watch lasts at most seven days

```meta
type: invariant
rule: factory.ship-watch.a-watch-lasts-at-most-seven-days
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.ShipWatchRuleProofs.A_configuration_that_names_thirty_days_is_watched_seven, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.The_limits_default_to_three_rounds_and_seven_days_and_never_watch_longer]
```

A watch runs at most seven days, and each event gets three rounds unless the pinned
file's `ship` section names others.

Enforced at: `ShipWatchRules.AWatchLastsAtMostSevenDays` (`factory.ship-watch.a-watch-lasts-at-most-seven-days`), in `ShipLimits.From()`; the three rounds are `ShipLimits.DefaultBudget`

### Invariant: The same failure on the same head is queued once

```meta
type: invariant
rule: factory.ship-watch.the-same-failure-on-the-same-head-is-queued-once
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.ShipWatchRuleProofs.The_same_failure_on_the_same_head_is_not_queued_again, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.ShipWatchRuleProofs.A_branch_event_answered_on_a_head_is_not_queued_again_on_it, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.Complete_step_answers_the_event_and_the_same_failure_on_the_same_head_is_not_queued_again, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.A_branch_event_answered_on_a_head_is_not_queued_again_on_it]
```

An event a block finished on a head is not raised again on that head.

Enforced at: `ShipWatchRules.TheSameFailureOnTheSameHeadIsQueuedOnce` (`factory.ship-watch.the-same-failure-on-the-same-head-is-queued-once`), in `ShipFlow.TickAsync()`

### Invariant: A push is cleared again before it may merge

```meta
type: invariant
rule: factory.ship-watch.a-push-is-cleared-again-before-it-merges
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.ShipWatchRuleProofs.A_push_goes_through_the_reviewer_and_every_merge_check_again_before_it_is_cleared, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.ShipFlowTests.A_push_goes_through_the_reviewer_and_every_merge_check_again_before_it_is_cleared]
```

A new head is cleared only once the stand-in and every merge check pass on it.

Enforced at: `ShipWatchRules.APushIsClearedAgainBeforeItMerges` (`factory.ship-watch.a-push-is-cleared-again-before-it-merges`), in `ShipFlow.TickAsync()`

## Repository Pause

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#repository-pause]
```

> How two pauses of different causes stack, and who lifts each.

### Invariant: A red target's pause never replaces a failures pause

```meta
type: invariant
rule: factory.repository-pause.a-red-target-goes-beneath-a-failures-pause
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.RepositoryPauseRuleProofs.A_red_target_never_replaces_a_failures_pause, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_red_target_never_replaces_a_failures_pause_so_a_green_target_does_not_lift_it, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.FactorySequencingTests.A_failure_pauses_over_a_red_targets_pause_and_keeps_it_beneath]
```

A red target's pause that lands on a failures pause goes beneath it, and a failures
pause that lands on a red target's keeps it beneath.

Enforced at: `RepositoryPauseRules.ARedTargetGoesBeneathAFailuresPause` (`factory.repository-pause.a-red-target-goes-beneath-a-failures-pause`), in `RepositoryPause.Over()`

### Invariant: A green target never lifts a failures pause

```meta
type: invariant
rule: factory.repository-pause.a-pause-lifts-only-for-its-own-cause
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.RepositoryPauseRuleProofs.Resume_lifts_only_the_cause_asked_for, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_green_target_lifts_a_red_targets_pause_but_never_a_failures_pause_and_records_no_resume, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_failures_pause_set_while_the_target_is_read_is_not_lifted_by_a_green_target]
```

A pause lifts only for its own cause: a green target lifts a red target's pause, and
only the person's Resume lifts a failures pause.

Enforced at: `RepositoryPauseRules.APauseLiftsOnlyForItsOwnCause` (`factory.repository-pause.a-pause-lifts-only-for-its-own-cause`), in `MergeQueueStore.Resume()`, `MergeQueue.TickAsync()` and `FactorySequencing.DecideGateAsync()`

## Stand-In

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#stand-in]
```

> The order in which the stand-in decides Personal Validation.

### Invariant: A switch sends the change to the person first

```meta
type: invariant
rule: factory.stand-in.a-switch-sends-the-change-to-the-person
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.StandInRuleProofs.A_devbook_change_goes_to_the_person_while_its_switch_is_on, unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.StandInRuleProofs.A_protected_path_goes_to_the_person, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.StandInTests.A_devbook_change_goes_to_the_person_while_its_switch_is_on, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.StandInTests.A_protected_path_goes_to_the_person]
```

A devbook change while `devbookChanges` is on, or a change under a protected path while
`protectedAreas` is on, goes to the person before any check is read.

Enforced at: `StandInRules.ASwitchSendsTheChangeToThePerson` (`factory.stand-in.a-switch-sends-the-change-to-the-person`), in `StandIn.Evaluate()`

### Invariant: An unreadable change set goes to the person

```meta
type: invariant
rule: factory.stand-in.an-unreadable-change-set-goes-to-the-person
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.StandInRuleProofs.An_unreadable_change_set_goes_to_the_person_while_protected_areas_is_on, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.StandInTests.An_unreadable_change_set_goes_to_the_person_while_protected_areas_is_on]
```

While `protectedAreas` is on, a change set that cannot be read goes to the person.

Enforced at: `StandInRules.AnUnreadableChangeSetGoesToThePerson` (`factory.stand-in.an-unreadable-change-set-goes-to-the-person`), in `StandIn.Evaluate()`

### Invariant: A failing merge check sends the change back

```meta
type: invariant
rule: factory.stand-in.a-failing-merge-check-sends-the-change-back
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.StandInRuleProofs.A_failing_merge_check_sends_the_change_back, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.StandInTests.A_failing_merge_check_sends_the_change_back]
```

A merge check that did not pass answers revise, whatever the reviewer says.

Enforced at: `StandInRules.AFailingMergeCheckSendsTheChangeBack` (`factory.stand-in.a-failing-merge-check-sends-the-change-back`), in `StandIn.Evaluate()`

### Invariant: Without a reviewer the run waits

```meta
type: invariant
rule: factory.stand-in.without-a-reviewer-the-run-waits
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.StandInRuleProofs.Without_a_reviewer_the_run_waits, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.StandInTests.Without_a_reviewer_the_run_waits]
```

With no reviewer on another provider available, the stand-in answers wait and never
approve.

Enforced at: `StandInRules.WithoutAReviewerTheRunWaits` (`factory.stand-in.without-a-reviewer-the-run-waits`), in `StandIn.Evaluate()`

## Merge Queue

```meta
type: invariants
related: [.devbook/domain/factory/domain.md#merge-queue, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#27-backlogs-merge-queue-merges-and-no-agent-does]
```

> What a merge needs before the queue makes it.

### Invariant: The queue merges only at Dark or at Factory with auto-merge on

```meta
type: invariant
rule: factory.merge-queue.merges-only-at-dark-or-factory-with-auto-merge
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.MergeQueueRuleProofs.Below_factory_the_queue_merges_nothing_whatever_the_switch_says, unit:dotnet:Backlog.Modules.Factory.UnitTests.AutonomyLevelsTests.The_queue_merges_at_dark_and_at_factory_with_auto_merge_on, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.Below_dark_nothing_merges]
```

The queue merges a run's pull request only at an effective Dark, or at Factory with
`autoMerge` on.

Enforced at: `AutonomyLevels.MergesOnlyAtDarkOrFactoryWithAutoMerge` (`factory.merge-queue.merges-only-at-dark-or-factory-with-auto-merge`), in `AutonomyLevels.QueueMerges()`

### Invariant: Only a head scored merge-ready merges

```meta
type: invariant
rule: factory.merge-queue.only-a-head-scored-merge-ready-merges
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.MergeQueueRuleProofs.Nothing_merges_that_pr_merge_ready_did_not_score_ready, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.Nothing_merges_that_pr_merge_ready_did_not_score_ready, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.A_head_pushed_past_the_cleared_one_does_not_merge]
```

The queue merges only the cleared head, and only once `pr-merge-ready` scored it
`merge-ready`.

Enforced at: `MergeQueueRules.OnlyAHeadScoredMergeReadyMerges` (`factory.merge-queue.only-a-head-scored-merge-ready-merges`), in `MergeQueue.MergeAsync()`

### Invariant: One merge at a time per target branch

```meta
type: invariant
rule: factory.merge-queue.one-merge-at-a-time-per-target
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.MergeQueueRuleProofs.One_merge_at_a_time_per_target_until_its_checks_on_the_target_read_green, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.One_merge_at_a_time_per_target_until_its_checks_on_the_target_read_green]
```

A merge waits until the last merge into the same target reads green there, or its
watch ended.

Enforced at: `MergeQueueRules.OneMergeAtATimePerTarget` (`factory.merge-queue.one-merge-at-a-time-per-target`), in `MergeQueue.MergeAsync()`

### Invariant: Nothing merges onto a target that is not green

```meta
type: invariant
rule: factory.merge-queue.nothing-merges-onto-a-target-that-is-not-green
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.MergeQueueRuleProofs.Nothing_merges_onto_a_target_that_is_not_green, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.Nothing_merges_onto_a_target_that_is_not_green]
```

The queue merges only onto a target branch whose checks read green.

Enforced at: `MergeQueueRules.NothingMergesOntoATargetThatIsNotGreen` (`factory.merge-queue.nothing-merges-onto-a-target-that-is-not-green`), in `MergeQueue.MergeAsync()`

### Invariant: At most the repository's merges a day

```meta
type: invariant
rule: factory.merge-queue.at-most-the-repositorys-merges-a-day
tests: [unit:dotnet:Backlog.Modules.Factory.UnitTests.Rules.MergeQueueRuleProofs.At_most_the_repositorys_merges_a_day_and_the_rest_wait_for_tomorrow, unit:dotnet:Backlog.Modules.Factory.UnitTests.Shipping.MergeQueueTests.At_most_the_repositorys_merges_a_day_and_the_rest_wait_for_tomorrow]
```

A repository gets at most `mergesPerDay` merges on one calendar day, and the rest wait
for the next.

Enforced at: `MergeQueueRules.AtMostTheRepositorysMergesADay` (`factory.merge-queue.at-most-the-repositorys-merges-a-day`), in `MergeQueue.MergeAsync()`
