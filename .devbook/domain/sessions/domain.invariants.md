# Invariants

```meta
type: invariants
```

What each aggregate and domain service on [`domain.md`](domain.md) enforces, one chapter each. Each rule names where it is enforced and the unit test that proves it.

## Delivery Run Recording

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#delivery-run-recording]
```

> The rules `Delivery Run Recording` will not let a calling session break. The domain chapter says what the capability is and why it exists; this says what it refuses.

### Invariant: Starting a run already under way reattaches to it

```meta
type: invariant
rule: sessions.delivery-run-recording.starting-a-run-under-way-reattaches
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.Starting_again_for_the_same_skill_reattaches, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.Starting_again_for_the_same_skill_reattaches_rather_than_forking_the_run, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_finished_run_is_not_reattached_to, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_run_for_another_skill_is_not_reattached_to, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_run_in_another_worktree_is_not_reattached_to, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SurfaceToolsTests.Start_run_carries_the_stage_list_over_and_reports_a_reattach]
```

Starting a run for a skill that has a run in progress in the same worktree continues that run rather than opening a second; a finished run is never reattached to.

Enforced at: `LocalDeliverySurfaceLifecycle.StartingARunUnderWayReattaches` (`sessions.delivery-run-recording.starting-a-run-under-way-reattaches`), in `LocalDeliverySurfaceLifecycle.StartRunAsync()`

### Invariant: A session that picks a run back up is added beside the others

```meta
type: invariant
rule: sessions.delivery-run-recording.a-picked-up-run-adds-its-session
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_run_records_every_session_that_drove_it, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_run_records_every_session_that_drove_it]
```

A reattaching session is appended to the sessions the run names, never put in place of the one that started it, and a session already named is not added twice.

Enforced at: `LocalDeliverySurfaceLifecycle.APickedUpRunAddsItsSession` (`sessions.delivery-run-recording.a-picked-up-run-adds-its-session`), in `LocalDeliverySurfaceLifecycle.StartRunAsync()`

### Invariant: A stage outside the run's list is refused

```meta
type: invariant
rule: sessions.delivery-run-recording.a-stage-outside-the-list-is-refused
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_stage_index_outside_the_list_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_index_outside_the_list_is_refused_rather_than_ignored]
```

An update to a stage index outside the list fixed when the run began is refused, never ignored.
A caller one stage off would otherwise go on reporting the wrong stage for the rest of the run.

Enforced at: `LocalDeliverySurfaceLifecycle.AStageOutsideTheListIsRefused` (`sessions.delivery-run-recording.a-stage-outside-the-list-is-refused`), in `LocalDeliverySurfaceLifecycle.UpdateStageAsync()`

### Invariant: An unknown stage status is refused

```meta
type: invariant
rule: sessions.delivery-run-recording.an-unknown-stage-status-is-refused
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_stage_status_the_vocabulary_does_not_have_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_status_the_vocabulary_does_not_have_is_refused]
```

A caller moves a stage only to `in_progress`, `done`, `blocked` or `skipped`; any other status, `pending` included, is refused and leaves the stage as it was.
Only starting a run writes `pending`.

Enforced at: `LocalDeliverySurfaceLifecycle.AnUnknownStageStatusIsRefused` (`sessions.delivery-run-recording.an-unknown-stage-status-is-refused`), in `LocalDeliverySurfaceLifecycle.UpdateStageAsync()`, against `DeliveryStageStatuses.Requestable`

### Invariant: An unknown trigger is refused

```meta
type: invariant
rule: sessions.delivery-run-recording.an-unknown-trigger-is-refused
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_trigger_the_contract_does_not_name_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_trigger_the_contract_does_not_name_is_refused]
```

Starting a run with a trigger the delivery engine does not name is refused.

Enforced at: `LocalDeliverySurfaceLifecycle.AnUnknownTriggerIsRefused` (`sessions.delivery-run-recording.an-unknown-trigger-is-refused`), in `LocalDeliverySurfaceLifecycle.StartRunAsync()`, against `DeliveryRunTriggers.All`

### Invariant: What started a run is never rewritten

```meta
type: invariant
rule: sessions.delivery-run-recording.what-started-a-run-is-never-rewritten
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_reattach_never_rewrites_what_started_the_run, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_reattach_fills_in_what_started_the_run_and_never_rewrites_it]
```

A run's trigger, schedule and repository are written once: a reattach fills in only those an earlier start left out.
A scheduled run a person picks back up was still fired by its schedule.

Enforced at: `LocalDeliverySurfaceLifecycle.WhatStartedARunIsNeverRewritten` (`sessions.delivery-run-recording.what-started-a-run-is-never-rewritten`), in `LocalDeliverySurfaceLifecycle.StartRunAsync()`

### Invariant: A recorded run is written in one status vocabulary

```meta
type: invariant
rule: sessions.delivery-run-recording.one-status-vocabulary
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_status_the_vocabulary_does_not_have_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_status_the_vocabulary_does_not_have_is_refused]
```

A run this context records is written `in_progress` while under way and finishes only on `done`, `blocked`, `parked` or `cancelled`; any other status word is refused.
Reviving an older generation's spelling from here would make the drift permanent rather than historical.

Enforced at: `LocalDeliverySurfaceLifecycle.ARecordedRunIsWrittenInOneStatusVocabulary` (`sessions.delivery-run-recording.one-status-vocabulary`), in `LocalDeliverySurfaceLifecycle.FinishRunAsync()`, against `DeliveryRunStatuses`; also held at `LocalDeliverySurfaceLifecycle.StartRunAsync()` and `FinishRunAsync()`, against `DeliveryRunStatuses`

## Stage Resolution

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#stage-resolution]
```

> The rules `Stage Resolution` holds every stage it reads to.

### Invariant: A pending stage and the gate are never compared

```meta
type: invariant
rule: sessions.stage-resolution.a-pending-stage-and-the-gate-are-never-compared
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_pending_stage_and_the_gate_are_never_compared, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStageResolutionTests.A_pending_stage_and_the_gate_are_never_compared]
```

A stage is compared against its configuration only once it is past pending, and the Personal Validation gate never is.

Enforced at: `DeliveryRunStageResolution.APendingStageAndTheGateAreNeverCompared` (`sessions.stage-resolution.a-pending-stage-and-the-gate-are-never-compared`), in `DeliveryRunStageResolution.Of()`

### Invariant: An inferred value says it was inferred

```meta
type: invariant
rule: sessions.stage-resolution.an-inferred-value-says-it-was-inferred
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_stage_the_phase_map_has_no_mode_for_says_it_was_inferred, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStageResolutionTests.Without_resolved_phases_mode_and_agent_are_inferred_from_what_ran, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStageResolutionTests.A_stage_the_phase_map_has_no_mode_for_is_inferred_and_says_why]
```

A mode or agent worked out from what was seen, rather than read from what the run recorded, is marked inferred.
A guess presented as a record would be indistinguishable from one.

Enforced at: `DeliveryRunStageExecution.AnInferredValueSaysItWasInferred` (`sessions.stage-resolution.an-inferred-value-says-it-was-inferred`), in `DeliveryRunStageExecution.Inferred`

## Claude API Request Log

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#claude-api-request-log]
```

> The rules the log of Claude Code's reported requests holds every request to.

### Invariant: A request is stored once

```meta
type: invariant
rule: sessions.claude-api-request-log.a-request-is-stored-once
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.The_same_request_twice_is_stored_once, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteClaudeApiRequestStoreTests.The_same_request_twice_is_stored_once_and_the_first_copy_wins]
```

A request is identified by its `request_id`, and the first copy to arrive is the one kept.
An exporter retries a batch it did not see acknowledged, so the same event arriving again is ordinary.

Enforced at: `SqliteClaudeApiRequestStore.ARequestIsStoredOnce` (`sessions.claude-api-request-log.a-request-is-stored-once`), in `SqliteClaudeApiRequestStore.AddAsync()`; also held at `SqliteClaudeApiRequestStore.AddAsync()`

### Invariant: A request without a request id is not kept

```meta
type: invariant
rule: sessions.claude-api-request-log.a-request-without-a-request-id-is-not-kept
tests: [unit:dotnet:Backlog.Channel.Mcp.UnitTests.Rules.SessionsOtlpRuleProofs.A_request_without_a_request_id_is_dropped, unit:dotnet:Backlog.Channel.Mcp.UnitTests.ClaudeCodeOtlpLogsTests.A_request_without_a_request_id_is_dropped_because_it_could_not_be_stored_once]
```

An event that carries no `request_id` is dropped on arrival, because it could not be told from its own retry.

Enforced at: `ClaudeCodeOtlpLogs.ARequestWithoutARequestIdIsNotKept` (`sessions.claude-api-request-log.a-request-without-a-request-id-is-not-kept`), in `ClaudeCodeOtlpLogs` (the desktop app's `/v1/logs` receiver); also held at `ClaudeCodeOtlpLogs` (the desktop app's `/v1/logs` receiver)

### Invariant: Only the api_request event is kept

```meta
type: invariant
rule: sessions.claude-api-request-log.only-the-api-request-event-is-kept
tests: [unit:dotnet:Backlog.Channel.Mcp.UnitTests.Rules.SessionsOtlpRuleProofs.Another_event_with_a_request_id_is_dropped, unit:dotnet:Backlog.Channel.Mcp.UnitTests.ClaudeCodeOtlpLogsTests.The_captured_json_export_yields_its_api_requests_and_nothing_else, unit:dotnet:Backlog.Channel.Mcp.UnitTests.ClaudeCodeOtlpLogsTests.Another_event_with_a_request_id_is_still_dropped]
```

Of the events Claude Code exports, only `claude_code.api_request` is kept; every other event is dropped on arrival.

Enforced at: `ClaudeCodeOtlpLogs.OnlyTheApiRequestEventIsKept` (`sessions.claude-api-request-log.only-the-api-request-event-is-kept`), in `ClaudeCodeOtlpLogs`; also held at `ClaudeCodeOtlpLogs`

### Invariant: Who made a request is not stored

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteClaudeApiRequestStoreTests.Who_made_a_request_is_neither_a_field_of_the_request_nor_a_column_of_its_table, unit:dotnet:Backlog.Channel.Mcp.UnitTests.ClaudeCodeOtlpLogsTests.The_captured_json_export_yields_its_api_requests_and_nothing_else]
```

The account, the organization and the e-mail address Claude Code attaches to every event are never stored with a request.

Enforced at: structure — `ClaudeApiRequest`, which has no field for them

### Invariant: An unknown figure stays unknown

```meta
type: invariant
rule: sessions.claude-api-request-log.an-unknown-figure-stays-unknown
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.An_unknown_figure_is_kept_unknown, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteClaudeApiRequestStoreTests.An_unknown_figure_is_kept_unknown_rather_than_zero]
```

A figure the event did not carry is stored as absent, never as zero.

Enforced at: `SqliteClaudeApiRequestStore.AnUnknownFigureStaysUnknown` (`sessions.claude-api-request-log.an-unknown-figure-stays-unknown`), in `SqliteClaudeApiRequestStore.AddAsync()`; also held at `ClaudeApiRequest`, whose figures are all optional; `SqliteClaudeApiRequestStore`

## Cost Attribution

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#cost-attribution]
```

> The rules `Cost Attribution` holds every figure it gives to.

### Invariant: A stage claims only its own requests

```meta
type: invariant
rule: sessions.cost-attribution.a-stage-claims-only-its-own-requests
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_stage_takes_the_main_loop_requests_inside_its_window, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_stage_takes_the_owner_sessions_main_loop_requests_inside_its_window, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_stage_takes_the_sub_agent_requests_whose_agent_name_or_query_source_matches_its_workers, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_sub_agent_request_after_the_stage_ends_is_still_its_workers_while_the_call_runs, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_stage_still_under_way_has_no_end_to_its_window]
```

A stage's reported cost counts the owner session's main-loop requests inside the stage's window and the requests of the stage's own workers, inside that window or inside the worker's call, and no other request.

Enforced at: `DeliveryRunCosts.AStageClaimsOnlyItsOwnRequests` (`sessions.cost-attribution.a-stage-claims-only-its-own-requests`), in `DeliveryRunCosts.StageRequests()`; also held at `DeliveryRunCosts.StageRequests()` and `WorkerRequests()`

### Invariant: A cost that cannot be told apart is estimated

```meta
type: invariant
rule: sessions.cost-attribution.a-cost-that-cannot-be-told-apart-is-estimated
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_stage_holding_unnamed_sub_agent_requests_is_estimated, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_stage_re_entered_after_requested_changes_is_estimated_rather_than_reported_in_part, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.Two_overlapping_calls_of_one_agent_claim_no_requests_and_fall_back_to_their_estimates, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_call_with_no_end_claims_its_agents_requests_in_the_stage_only_when_it_is_the_only_call, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_stage_whose_window_holds_unnamed_sub_agent_requests_is_estimated_rather_than_reported_in_part, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_named_sub_agent_request_keeps_the_stage_reported]
```

Four units are given an estimated cost, never a reported one:

- a stage re-entered after requested changes;
- a stage whose window holds a sub-agent's request that names no agent;
- a call that recorded no end, unless it is its agent's only call in the stage;
- two overlapping calls of one agent.

A reported figure over a window that holds only part of the work would read as the whole.

Enforced at: `DeliveryRunCosts.ACostThatCannotBeToldApartIsEstimated` (`sessions.cost-attribution.a-cost-that-cannot-be-told-apart-is-estimated`), in `DeliveryRunCosts.Of()`; also held at `DeliveryRunCosts.Of()` and `HasUnnamedSubAgentRequests()`

### Invariant: An estimate with an unpriced part is no figure

```meta
type: invariant
rule: sessions.cost-attribution.an-estimate-with-an-unpriced-part-is-no-figure
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.An_empty_rate_prices_nothing, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.With_neither_telemetry_nor_a_price_there_is_no_cost_rather_than_zero, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunCostsTests.A_figure_reads_in_dollars_and_never_as_zero]
```

An estimate is absent, never zero, when any kind of token it spent has no price.
A partial sum would read as the whole.

Enforced at: `ModelPriceTable.AnEstimateWithAnUnpricedPartIsNoFigure` (`sessions.cost-attribution.an-estimate-with-an-unpriced-part-is-no-figure`), in `ModelPriceTable.Estimate()`; also held at `ModelPriceTable.Estimate()`; `DeliveryRunCosts.Session()` and its stage estimates, which give no figure once a part that spent tokens has none

## Cost Baseline

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#cost-baseline]
```

> The rules `Cost Baseline` holds every comparison to.

### Invariant: A run is compared with the latest thirty finished runs of its skill

```meta
type: invariant
rule: sessions.cost-baseline.a-run-is-compared-with-the-latest-thirty-finished-runs-of-its-skill
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.Only_finished_earlier_runs_of_the_same_flow_count, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunBaselinesTests.Only_finished_earlier_runs_of_the_same_flow_that_started_before_count_and_only_the_latest_thirty, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunBaselinesTests.A_run_of_the_same_id_in_another_worktree_is_still_an_earlier_run, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunBaselinesTests.One_runaway_run_does_not_move_the_median]
```

A run's usual is the median over the latest 30 runs of the same skill that finished and started before it, never including the run itself.
A run with no start is placed by its last update, and a finished status is `done`, or an older dashboard's `completed` or `success`.

Enforced at: `DeliveryRunBaselines.ARunIsComparedWithTheLatestThirtyFinishedRunsOfItsSkill` (`sessions.cost-baseline.a-run-is-compared-with-the-latest-thirty-finished-runs-of-its-skill`), in `DeliveryRunBaselines.Earlier()`; also held at `DeliveryRunBaselines.Earlier()`, `DeliveryRunBaselines.Median()`

## Weekly Usage

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#weekly-usage]
```

> The rules `Weekly Usage` holds every share to.

### Invariant: Nothing reported inside the week is no share

```meta
type: invariant
rule: sessions.weekly-usage.nothing-reported-inside-the-week-is-no-share
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_session_that_reported_nothing_has_no_share, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WeeklyUsageTests.Nothing_reported_inside_the_week_is_no_share]
```

A session or run with no reported cost inside the week has no share, never a share of zero.

Enforced at: `WeeklyUsage.NothingReportedInsideTheWeekIsNoShare` (`sessions.weekly-usage.nothing-reported-inside-the-week-is-no-share`), in `WeeklyUsage.ShareOf()`; also held at `WeeklyUsage.ShareOf()`

## Run Attachment

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#run-attachment]
```

> The rules `Run Attachment` holds every row it builds to.

### Invariant: A run that names its sessions joins by identity

```meta
type: invariant
rule: sessions.run-attachment.a-run-that-names-its-sessions-joins-by-identity
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_run_naming_its_session_joins_that_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_run_naming_its_session_joins_that_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_scheduled_run_whose_session_the_list_holds_joins_that_session]
```

A run that names the sessions that drove it joins the first of them the list holds, and is never attached by its worktree, even when the list holds none of them.
The run said whose it is, and a guess would put it on someone else's row.

Enforced at: `SessionRows.ARunThatNamesItsSessionsJoinsByIdentity` (`sessions.run-attachment.a-run-that-names-its-sessions-joins-by-identity`), in `SessionRows.Of()`; also held at `SessionRows.Of()`

### Invariant: A run that names no session joins by place and time

```meta
type: invariant
rule: sessions.run-attachment.a-run-that-names-no-session-joins-by-place-and-time
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_session_that_ended_before_the_run_began_does_not_claim_it, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_run_joins_the_session_in_its_worktree_whose_window_it_overlaps, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_run_in_another_worktree_is_not_the_sessions_whatever_the_window_says, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_session_in_the_worktree_that_ended_before_the_run_began_does_not_claim_it, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_folder_in_another_letter_case_is_the_same_worktree, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_session_started_in_a_subfolder_still_claims_its_worktrees_runs, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_session_without_a_folder_is_matched_on_the_key_its_record_carried, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.Of_two_overlapping_sessions_the_one_that_started_with_the_run_wins]
```

A run naming no session joins one only when its worktree key matches, ignoring case, a key derived from the session's folder or one above it, and the session's activity window overlaps the run's.
The worktree alone names a place; only the overlap names a time.

Enforced at: `SessionRows.ARunThatNamesNoSessionJoinsByPlaceAndTime` (`sessions.run-attachment.a-run-that-names-no-session-joins-by-place-and-time`), in `SessionRows.Of()`; also held at `SessionRows.Of()`

### Invariant: A run that matches nothing is never dropped

```meta
type: invariant
rule: sessions.run-attachment.a-run-that-matches-nothing-is-never-dropped
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Stray_runs_follow_the_sessions, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.Sessions_keep_their_order_and_stray_runs_follow_most_recent_first, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.Scheduled_runs_with_no_session_are_one_row_per_schedule_and_repository]
```

A run that joins no session becomes a row of its own, or joins its schedule's row, and is never left out of the list.
Its session may be older than the reading reached or may have run elsewhere, and neither is a reason to hide the work.

Enforced at: `SessionRows.ARunThatMatchesNothingIsNeverDropped` (`sessions.run-attachment.a-run-that-matches-nothing-is-never-dropped`), in `SessionRows.Of()`; also held at `SessionRows.Of()`

## Session View

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#session-view]
```

> The rules `Session View` and the environment narrowing beside it keep.

### Invariant: Rows are narrowed before they are grouped

```meta
type: invariant
rule: sessions.session-view.rows-are-narrowed-before-they-are-grouped
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.Proof_a_purpose_narrowing_leaves_the_grouped_list_two_rows, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.Filtering_then_grouping_is_grouping_over_what_survived, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionEnvironmentTests.Narrowing_then_viewing_then_grouping_is_grouping_over_what_survived, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.Grouping_moves_rows_and_removes_none, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_purpose_narrows_the_list_and_each_option_counts_its_rows, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_plan_tag_beside_the_row_narrows_the_list_to_its_plan]
```

Every narrowing of the session list is applied before the list is grouped, never after, so an environment with nothing left in it loses its section rather than keeping an empty one.
The narrowings that read the title, by plan, plan state and purpose, are bound by it as the others are.

Enforced at: `SessionsPane.RowsAreNarrowedBeforeTheyAreGrouped` (`sessions.session-view.rows-are-narrowed-before-they-are-grouped`), in the Sessions pane's derived view (`SessionsPane.View`); also held at the Sessions pane's derived view (`SessionsPane.View`), which hands `AgentSessionGroups.Of()` only what the narrowings kept, `SessionPlans.On()`, `SessionPlans.InState()` and `SessionPurposes.On()` included

### Invariant: A plan's state is read off the whole reading

```meta
type: invariant
rule: sessions.session-view.a-plans-state-is-read-off-the-whole-reading
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_plan_state_reads_the_plans_off_the_whole_list, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.Every_tag_present_is_offered_with_its_plans_state, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_plan_state_keeps_every_row_of_a_plan_in_that_state, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_plan_state_reads_the_plans_off_the_whole_list_not_the_narrowed_one]
```

A plan is Imported when any of its sessions is a `+PLAN` session or a plan run, Draft when it has only `PLAN:` sessions, and of unknown state otherwise.
The state comes from every row of the reading, so a narrowing applied first never changes it. Plan State keeps every row of a plan in that state.

Enforced at: `SessionPlans.APlansStateIsReadOffTheWholeReading` (`sessions.session-view.a-plans-state-is-read-off-the-whole-reading`), in `SessionPlans.InState()`; also held at `SessionPlans.Of()`, `SessionPlans.InState()` (its `plans` parameter); the Sessions pane, which passes the plans of its whole reading

### Invariant: Open admits on the desktop record, never on state

```meta
type: invariant
rule: sessions.session-view.open-admits-on-the-desktop-record-never-on-state
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.The_open_view_keeps_exactly_the_unarchived_rows, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.The_open_view_keeps_exactly_the_unarchived_rows_whatever_their_state, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.An_open_finished_session_is_not_live, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.The_views_are_live_open_and_all_in_that_order]
```

The Open view keeps exactly the rows whose session's archived flag is false, whatever their `Session State`, and an open Finished row is never live.

Enforced at: `AgentSessionViews.OpenAdmitsOnTheDesktopRecordNeverOnState` (`sessions.session-view.open-admits-on-the-desktop-record-never-on-state`), in `AgentSessionViews.IsOpen()`; also held at `AgentSessionViews.Of()` and `AgentSessionViews.IsOpen()`; `AgentSessionViews.IsLive()` reads state alone

### Invariant: An Idle row still reads Finished

```meta
type: invariant
rule: sessions.session-view.an-idle-row-still-reads-finished
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.Proof_a_running_open_row_wears_no_idle_badge, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.An_open_finished_row_reads_idle_in_open_and_finished_everywhere_else]
```

The Idle badge is drawn only in the Open view, only on an open Finished row, and its title and screen-reader text still say Finished.
It is a note on the desktop record, not a fourth state.

Enforced at: `SessionsPane.AnIdleRowStillReadsFinished` (`sessions.session-view.an-idle-row-still-reads-finished`), in `SessionsPane.IsIdle()`; also held at `SessionsPane.IsIdle()` and `SessionsPane.IdleTitle`

## Session Grouping

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#session-grouping]
```

> The rules `Session Grouping` holds every grouping to.

### Invariant: Grouping never removes a row

```meta
type: invariant
rule: sessions.session-grouping.grouping-never-removes-a-row
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Grouping_by_repository_carries_every_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionGroupTests.Every_grouping_carries_every_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionListTests.The_new_groupings_carry_every_row, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.Grouping_moves_rows_and_removes_none, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionGroupTests.Scheduled_rows_close_the_list_in_one_section_of_their_own, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.The_new_groupings_carry_every_row_exactly_once, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.By_plan_is_a_section_per_tag_with_the_plan_then_its_runs_then_its_entries_by_step]
```

Every row handed to a grouping comes out in exactly one of its sections, so a count taken before grouping is still correct after it.

Enforced at: `AgentSessionGroups.GroupingNeverRemovesARow` (`sessions.session-grouping.grouping-never-removes-a-row`), in `AgentSessionGroups.Of()`; also held at `AgentSessionGroups.Of()`, which closes the Repository grouping with a "No repository" section and the Plan grouping with a "Not part of a plan" section rather than leave those rows out, and puts each row in one When bucket, Standing included; `AgentSessionGroups.ScheduledApart()`, which moves the scheduled rows into one section and drops none

### Invariant: A standing session leaves Standing only while it runs

```meta
type: invariant
rule: sessions.session-grouping.a-standing-session-leaves-standing-only-while-it-runs
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_live_standing_session_sits_in_live_now, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.Under_when_the_standing_sessions_open_the_list_above_live_now]
```

Under When, a standing session that is not live sits in Standing, above Live now, whatever day it was last active.
While it runs it sits in Live now, and a Scheduled row is never standing.

Enforced at: `AgentSessionGroups.AStandingSessionLeavesStandingOnlyWhileItRuns` (`sessions.session-grouping.a-standing-session-leaves-standing-only-while-it-runs`), in `AgentSessionGroups.Of()`; also held at `AgentSessionGroups.Of()` (the When grouping), `SessionTitles.IsStanding()`

### Invariant: An environment is told apart by its id

```meta
type: invariant
rule: sessions.session-grouping.an-environment-is-told-apart-by-its-id
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Narrowing_is_on_the_id, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionGroupTests.Two_environments_sharing_a_name_are_two_sections, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionEnvironmentTests.A_renamed_machine_is_one_environment_under_its_newest_name, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionEnvironmentTests.Narrowing_is_on_the_id_and_not_the_name]
```

Grouping and narrowing by environment key on the `EnvironmentId`, never on the display name.
A machine can be renamed and two machines can share a name.

Enforced at: `AgentSessionEnvironments.AnEnvironmentIsToldApartByItsId` (`sessions.session-grouping.an-environment-is-told-apart-by-its-id`), in `AgentSessionEnvironments.On()`; also held at `AgentSessionGroups.Of()` (the Environment grouping), `AgentSessionEnvironments.On()`

### Invariant: A row's day is read against the moment the list was read

```meta
type: invariant
rule: sessions.session-grouping.a-rows-day-is-read-against-the-moment-the-list-was-read
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Days_are_counted_on_the_readers_clock, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionListTests.By_when_days_are_counted_on_the_readers_clock]
```

Only the When grouping reads a clock and a time zone, and both are handed in: the reader's zone, and the moment the list was read rather than the moment it is drawn.
So a press in the filter bar never moves a row from one day into another.

Enforced at: `AgentSessionGroups.ARowsDayIsReadAgainstTheMomentTheListWasRead` (`sessions.session-grouping.a-rows-day-is-read-against-the-moment-the-list-was-read`), in `AgentSessionGroups.Of()`; also held at `AgentSessionGroups.Of()` (its `now` and `zone` parameters); the Sessions pane, which passes the instant of its reading

## Session Request Queue

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#session-request-queue]
```

> The rules the queue holds every session request to (local ADR 0094 §3). The record and its queue are built: `SessionRequest` and the pure transitions in `SessionRequests`, in the Sessions contracts, and `SqliteSessionRequestStore`, which applies each transition inside one immediate transaction. The queue icons are built too, in the Tasks pane (on a prompt entry and beside a selected plan filter chip) and the roadmap item's dialog, through `SessionRequestActions`. So is the dispatcher side: the wait route, `SessionRequestWaitEndpoint`, and the MCP tools that claim, mark and list requests, `ClaimSessionRequest`, `MarkSessionRequest`, `ListSessionRequests` and their deliveries' three. The person orders the Requested requests in the session queue; no tool does. The queue's pause is built: a single-row table beside the requests, read by `SqliteSessionRequestStore.ClaimAsync()` and `NextAsync()`.

### Invariant: A request carries no entry text

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_new_entry_request_is_Requested_and_carries_only_its_target_repository_and_folder
```

A session request holds these and no field for anything an entry says:

- its kind;
- an entry id or a plan tag;
- a repository and a clone folder;
- its state, lease and claiming dispatcher;
- the session id it was answered with;
- when it was asked, and its place in the queue.

Entry text arrives through sync, imports and capture, so a brief built from it would run whatever anyone who can write an entry wrote.

Enforced at: structure — `SessionRequest`, which has no field for entry text (ADR 0094 §1)

### Invariant: Only the app creates a request

```meta
type: invariant
rule: sessions.session-request-queue.only-the-app-creates-a-request
tests: [unit:dotnet:Backlog.Channel.Mcp.UnitTests.Rules.SessionRequestAccessRuleProofs.Only_the_grants_the_app_makes_reach_start_session, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpManagerAccessTests.Only_the_grants_the_app_makes_reach_start_session, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpModAccessTests.The_new_tools_are_refused_to_every_other_grant_the_app_makes, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.EntrySessionToolsTests.An_entry_that_is_not_a_prompt_is_refused, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.EntrySessionToolsTests.An_entry_of_a_roadmap_plan_is_refused_because_a_plan_is_queued_as_a_whole]
```

A request is created only by the app, in two ways. The person presses a queue icon in the desktop app, or `start_session` is called under one of the two grants the app makes on start. Those are Herdr mods, for a herdr mod's Start session, and Manager, for a project manager (ADR 0094 §4, local ADR 0093 §11, local ADR 0094 §16). The tool queues on the Start session action's terms. The app also queues a resume or ship request for a run a request started (ADR 0094 §1). No other MCP tool, no grant a person or an agent made, and no import, sync or capture creates one.

Enforced at: `McpToolScopes`, which places `start_session` under `herdr:mods`, a scope only the app's Herdr mods grant holds; `McpManagerAccess.OnlyTheAppCreatesARequest` (`sessions.session-request-queue.only-the-app-creates-a-request`), asked by `McpManagerAccess.Admits()`, which admits it for the app's own Manager grant alone; and `SessionStartRules`, the terms the tool and the Start session action share. `StartEntrySession.Handler` is the only MCP tool that calls `IEntrySessionRequests.RequestAsync()`

### Invariant: One open request per entry or plan

```meta
type: invariant
rule: sessions.session-request-queue.one-open-request-per-entry-or-plan
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.An_open_request_blocks_a_duplicate, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Claimed_or_Started_request_also_blocks_a_duplicate, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Linked_or_Cancelled_request_does_not_block_a_new_one, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_second_ask_for_an_entry_with_an_open_request_returns_the_open_one_and_stores_nothing]
```

A second ask for an entry or plan with a request in Requested, Claimed or Started answers that request and queues nothing; once it is Linked or Cancelled, a new ask queues a new one.
A second click while the first waits must not start the same work twice.

Enforced at: `SessionRequests.OneOpenRequestPerEntryOrPlan` (`sessions.session-request-queue.one-open-request-per-entry-or-plan`), in `SessionRequests.OpenDuplicateOf()`; also held at `SessionRequests.OpenDuplicateOf()`, applied by `SqliteSessionRequestStore.RequestAsync()` inside one immediate transaction

### Invariant: Only a Requested request can be claimed

```meta
type: invariant
rule: sessions.session-request-queue.only-a-requested-request-can-be-claimed
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_second_claim_on_a_held_request_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_second_claim_on_a_held_request_is_refused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Started_Linked_or_Cancelled_request_cannot_be_claimed, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.Two_dispatchers_claiming_at_once_get_one_claim_between_them, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_claim_refused_for_its_state_says_so_whether_or_not_the_queue_is_paused]
```

A claim succeeds only on a request in Requested while the queue runs, and moves it to Claimed in the same write. A claim on any other state is refused for that state, paused or not. A claim on a Requested request while the queue is paused is refused for the pause.
So two dispatchers waiting at once never both start one request.

Enforced at: `SessionRequests.OnlyARequestedRequestCanBeClaimed` (`sessions.session-request-queue.only-a-requested-request-can-be-claimed`), in `SessionRequests.Claim()`; also held at `SessionRequests.Claim()`, applied by `SqliteSessionRequestStore.ClaimAsync()` inside one immediate transaction (ADR 0094 §3)

### Invariant: Only a Requested request moves

```meta
type: invariant
rule: sessions.session-request-queue.only-a-requested-request-moves
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Only_a_Requested_request_moves, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.Only_a_Requested_request_moves_and_a_refused_move_changes_nothing, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_lapsed_claim_reads_as_Requested_and_moves, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_move_of_a_claimed_request_is_refused_and_changes_nothing, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_move_and_a_claim_at_once_never_leave_the_claimed_request_moved]
```

A move succeeds only on a request that reads Requested, a lapsed claim included, and places it among the Requested requests alone; a move of a Claimed, Started, Linked or Cancelled request is refused and changes no order.
A dispatcher already acts on a Claimed or Started request, so moving it would change nothing it does, and a move racing a claim must not reorder what the claim took.

Enforced at: `SessionRequests.OnlyARequestedRequestMoves` (`sessions.session-request-queue.only-a-requested-request-moves`), in `SessionRequests.Move()`; also held at `SessionRequests.Move()`, applied by `SqliteSessionRequestStore.MoveAsync()` inside one immediate transaction (ADR 0094 §4)

### Invariant: A paused queue hands out no request

```meta
type: invariant
rule: sessions.session-request-queue.a-paused-queue-hands-out-no-request
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_paused_queue_refuses_a_claim, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Requested_request_cannot_be_claimed_while_the_queue_is_paused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_lapsed_claim_cannot_be_claimed_again_while_the_queue_is_paused, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Requested_request_can_be_claimed_once_the_queue_runs_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_paused_queue_hands_out_no_next_request_and_resuming_hands_out_the_oldest_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_claim_on_a_paused_queue_is_refused_and_the_request_stays_Requested, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_pause_between_two_claims_refuses_the_second, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_pause_does_not_revoke_a_claim_already_held, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_lapsed_holder_still_reports_late_on_a_paused_queue_but_nobody_reclaims, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_paused_queue_still_takes_a_new_request_and_a_cancel, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_pause_and_a_resume_are_written_and_survive_a_new_store, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_database_written_before_the_pause_existed_reads_as_running]
```

While the queue is paused, the next request reads as none and every claim on a Requested request, a lapsed one included, is refused with "The session queue is paused." and leaves it Requested. A pause changes no request's state, revokes no held claim, and refuses no request, cancel, report or release.
A person who pauses the queue must be able to trust that a dispatcher starts nothing new, including one that claims at the moment of the pause.
A queue never paused, or kept in a database written before the pause existed, runs.

Enforced at: `SessionRequests.APausedQueueHandsOutNoRequest` (`sessions.session-request-queue.a-paused-queue-hands-out-no-request`), in `SessionRequests.Claim()`; also held at `SessionRequests.Claim()`, applied by `SqliteSessionRequestStore.ClaimAsync()`, which reads the pause inside the claim's immediate transaction, and `SqliteSessionRequestStore.NextAsync()`, which answers none while paused, so `SessionRequestWaitEndpoint` hands out no request (ADR 0094 §3 and §4)

### Invariant: A lapsed claim returns the request to Requested

```meta
type: invariant
rule: sessions.session-request-queue.a-lapsed-claim-returns-the-request-to-requested
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_lapsed_claim_can_be_claimed_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_claim_reads_as_Claimed_until_its_lease_ends_and_as_Requested_from_then, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_lapsed_claim_can_be_claimed_by_the_next_dispatcher, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_lapsed_claim_reads_as_Requested_and_is_handed_out_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_lapsed_holder_still_reports_its_session_while_nobody_else_claimed, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_lapsed_holder_cannot_report_after_another_dispatcher_claimed]
```

A claim holds the request for two minutes; a request still Claimed when its lease ends reads as Requested to every other dispatcher, and the next one may claim it.
The dispatcher whose lease ran out may still report its `started` session while nobody else claimed the request since, because that session was started.
Once another dispatcher claims it, the late report is refused, and a lapsed holder can never release it.
A dispatcher that stopped mid-dispatch does not keep the request from the next one, and a slow start is not dispatched a second time by the same dispatcher.

Enforced at: `SessionRequest.ALapsedClaimReturnsTheRequestToRequested` (`sessions.session-request-queue.a-lapsed-claim-returns-the-request-to-requested`), in `SessionRequest.StateAt()`; also held at `SessionRequest.StateAt()`, which every read of `SqliteSessionRequestStore` and every transition in `SessionRequests` asks, and `SessionRequests.Report()`, applied by `SqliteSessionRequestStore.ReportStartedAsync()` inside one immediate transaction (ADR 0094 §3)

### Invariant: A request never expires

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Requested_request_never_expires, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_Requested_request_is_still_waiting_a_year_on]
```

A Requested request stays Requested however long no dispatcher runs; only the person's cancel ends it unanswered.

Enforced at: structure — `SessionRequests` and `SqliteSessionRequestStore`, which have no expiry (ADR 0094 §3)

### Invariant: Linked and Cancelled are final

```meta
type: invariant
rule: sessions.session-request-queue.linked-and-cancelled-are-final
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_Linked_or_Cancelled_request_cannot_be_cancelled, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Linked_or_Cancelled_request_cannot_be_cancelled, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_late_link_session_on_a_cancelled_Started_request_links_nothing, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.Only_a_Started_request_can_be_Linked, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.Cancel_is_written_and_a_Cancelled_request_is_never_handed_out]
```

A Linked or Cancelled request changes no further: it cannot be claimed, reported, linked again or cancelled.

Enforced at: `SessionRequests.LinkedAndCancelledAreFinal` (`sessions.session-request-queue.linked-and-cancelled-are-final`), in `SessionRequests.Cancel()`; also held at `SessionRequests.Claim()`, `Report()`, `Link()` and `Cancel()` (ADR 0094 §3)

### Invariant: A session is keyed by its transcript id, and a desktop id is its alias

```meta
type: invariant
rule: sessions.session-request-queue.a-session-is-keyed-by-its-transcript-id
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.Marking_started_stores_the_transcript_id, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Link_session_given_a_desktop_alias_stores_the_transcript_id, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Link_session_finds_a_link_stored_under_the_desktop_alias, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Link_session_keeps_a_desktop_alias_no_record_names, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.Mcp.TrackerToolsTests.Link_session_also_tells_the_queue_the_sessions_desktop_id, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.Marking_started_stores_the_transcript_id_a_desktop_alias_resolves_to, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.DeliveryToolsTests.A_delivery_stored_under_a_desktop_alias_reports_the_transcript_id_and_its_desktop_session, unit:dotnet:Backlog.Desktop.UI.UnitTests.WorkLinksProjectionSessionPresenceTests.A_link_stored_under_a_desktop_alias_resolves_to_its_session, unit:dotnet:Backlog.Desktop.UI.UnitTests.WorkLinksProjectionSessionPresenceTests.A_session_linked_under_both_its_ids_is_drawn_once, unit:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.LinkedSessionStatesTests.A_link_under_the_desktop_alias_reads_its_sessions_state, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_session_asked_for_by_its_desktop_alias_is_shown_and_marked]
```

A session link, a Started request and an answer delivery name a Claude session by its Claude Code transcript id.
A Claude desktop app id, `local_<guid>`, is accepted wherever a session id is, and is stored as the transcript id its desktop record names; one no record names yet is kept as given.
A link, request or delivery stored under the desktop id still resolves to the same session, so a session linked under either id is linked once.

Enforced at: `DesktopSessionIds.ASessionIsKeyedByItsTranscriptId` (`sessions.session-request-queue.a-session-is-keyed-by-its-transcript-id`), in `DesktopSessionIds.ResolveAsync()`; also held at `DesktopSessionIds` (`ResolveAsync()`, `CanonicalAsync()`, `AliasesAsync()`), which `LinkSession.Handler.Handle()`, `MarkSessionRequest.Handler` and the delivery tools and wait route resolve through; `WorkLinksProjection`, `LinkedSessionStates` and `SessionsPane.IsFocused()`, which find a session under either id (ADR 0094 §3)

## Agent Limits

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#agent-limits]
```

> The limits every start is checked against (local ADR 0094 §18–§20). Built: `AgentLimitSettings`, `AgentLimitsReading` and the pure `AgentLimits` in the Sessions contracts, `AgentLimitsReader` in the Sessions module, `SqliteAgentLimitStore`, the MCP tools `get_agent_limits`, `set_kill_switch` and `resume_repository` (`GetAgentLimits`, `SetKillSwitch`, `ResumeRepository`), the hold in `ClaimSessionRequest` and `SessionRequestWaitEndpoint`, and the Settings page `AgentLimitsSettingsPage`.

### Invariant: A held request is neither claimed nor handed out

```meta
type: invariant
rule: sessions.agent-limits.a-held-request-is-not-started
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.AgentLimitRuleProofs.The_kill_switch_holds_every_request_before_any_other_limit, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.The_kill_switch_holds_every_request_before_any_other_limit, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.An_entry_at_its_cap_is_held_and_one_under_it_is_not, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.A_paused_repository_holds_its_requests_and_not_another_repositorys, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.A_claim_is_refused_while_the_kill_switch_is_on_and_taken_once_it_is_cleared, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.A_claim_in_a_paused_repository_is_refused_and_another_repositorys_is_taken, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.A_claim_is_refused_once_the_budget_or_the_entry_cap_is_spent, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_request_the_limits_hold_is_passed_over_for_the_next_one_they_do_not, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.Nothing_is_handed_out_while_the_kill_switch_is_on, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.Nothing_is_handed_out_while_the_limits_cannot_be_read, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.A_claim_is_refused_while_the_limits_cannot_be_read, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_project_managers_approve_is_refused_once_the_days_budget_is_spent, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_project_managers_approve_is_refused_once_the_entry_has_spent_its_cap, unit:dotnet:Backlog.Modules.Factory.UnitTests.Sequencing.ProjectManagerGatesTests.The_project_managers_approve_is_refused_when_the_spend_cannot_be_read, unit:dotnet:Backlog.Modules.Factory.UnitTests.Gates.SessionAgentSpendLimitsTests.The_days_budget_spent_reads_as_reached, unit:dotnet:Backlog.Modules.Factory.UnitTests.Gates.SessionAgentSpendLimitsTests.The_entrys_cap_spent_reads_as_reached_and_a_run_with_no_entry_has_none]
```

A Requested request is held by the kill switch, by its repository's failure pause, by the daily budget once today's spend reached it, or by the per-item cap once its entry's spend reached it, in that order. A claim on a held request is refused with the reason and leaves it Requested. The wait hands out the next request nothing holds instead.
A limit the person set must stop a start even when a dispatcher never read its check-in answer.
Limits that cannot be read hold every request, so a failed read never lets the kill switch lapse.
A held request changes no state, and a reached limit stops no running session.
The daily budget and the per-item cap also hold back a project manager's approval of a gate, refused with `sequencer.limit_reached`, and a spend that cannot be read refuses it with `sequencer.unread_fact`.

Enforced at: `AgentLimits.AHeldRequestIsNotStarted` (`sessions.agent-limits.a-held-request-is-not-started`), through `AgentLimitsReading.HoldOf()`, asked by `ClaimSessionRequest.Handler` before the claim and by `SessionRequestWaitEndpoint.WaitAsync()` before it hands a request out (ADR 0094 §18–§20); a project manager's approval is held back by `FactorySequencing.DecideGateAsync()`, which reads the spend through `SessionAgentSpendLimits` (ADR 0094 §17)

### Invariant: Three failed sessions in a row pause a repository until the person resumes it

```meta
type: invariant
rule: sessions.agent-limits.three-failures-in-a-row-pause-a-repository
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.AgentLimitRuleProofs.Three_failed_sessions_in_a_row_pause_the_repository, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.Three_failed_sessions_in_a_row_pause_the_repository, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.Two_failures_do_not_pause_and_a_landed_session_resets_the_count, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.A_cancelled_or_unfinished_session_counts_neither_way, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.A_session_that_ended_without_finishing_its_run_failed_and_a_live_one_has_not_yet, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.Resume_counts_only_the_sessions_requested_after_it, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.Resume_lifts_a_repository_paused_after_three_failures, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.AgentLimitRuleProofs.A_session_stopped_on_a_usage_limit_neither_fails_nor_resets_the_count, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.A_session_stopped_on_a_usage_limit_neither_fails_nor_resets_the_count, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.A_session_whose_last_activity_is_a_limit_refusal_stopped_on_it_and_one_that_ran_on_after_one_failed, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.The_reader_reads_the_usage_limit_refusals_from_the_session_records, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentLimitsTests.The_reader_reads_a_linked_sessions_usage_limit_stop_recorded_before_its_request]
```

A repository is paused while its last three dispatched requests asked since its last resume failed: the run finished `blocked`, or the session ended without finishing one. A run `done` or `parked` resets the count, and a cancelled request or a session still running counts neither way.
A session stopped on a usage limit counts neither way either: the last thing its records hold is a refusal for a usage limit, with no run started and no human turn after it. The orchestrator resumes it once the limit resets.
Its records are matched by session id, for each request started or linked since the last resume, however long before the request they were written.
Only `resume_repository` or the Settings page's Resume lifts it, and no agent holds the Herdr mods grant it needs.

Enforced at: `AgentLimits.ThreeFailuresInARowPauseARepository` (`sessions.agent-limits.three-failures-in-a-row-pause-a-repository`), in `AgentLimits.PausedRepositories()`, over `AgentLimits.OutcomeOf()` and `AgentLimits.StoppedOnAUsageLimit()`, which `AgentLimitsReader` feeds the usage-limit refusals `AgentSessionRecordStore` keeps in the session records; `SqliteAgentLimitStore.ResumeRepositoryAsync()` (ADR 0094 §19)

### Invariant: The kill switch answers a dispatcher's check-in with stop and delivers nothing

```meta
type: invariant
rule: sessions.agent-limits.the-kill-switch-answers-stop
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.KillSwitchRuleProofs.A_dispatcher_check_in_is_answered_stop_while_the_kill_switch_is_on, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.A_dispatcher_check_in_carries_the_limits_and_the_kill_switch_answers_stop, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.AgentLimitToolsTests.The_brain_tender_is_not_stopped_by_the_kill_switch, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteAgentLimitStoreTests.The_kill_switch_turns_on_with_when_and_off_again_and_keeps_the_budget, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.No_answer_delivery_is_handed_out_while_the_kill_switch_is_on]
```

While the kill switch is on, every dispatcher's `check_in` answer carries the command `stop`, the time the switch was set, and the limits it read. The wait hands out no answer delivery, and `claim_delivery` refuses one. A loop of another role is not stopped by it.

Enforced at: `LoopCheckInPayload.TheKillSwitchAnswersStop` (`sessions.agent-limits.the-kill-switch-answers-stop`), in `LoopCheckInPayload.From()`, which `CheckIn.Handler` answers through; `SessionRequestWaitEndpoint.WaitAsync()` and `ClaimDelivery.Handler` (ADR 0094 §20)

## Question Relay

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#question-relay]
```

> The rules the relay holds every waiting question and every delivery to (local ADR 0094 §9). `WaitingQuestions` holds the transitions, the delivery's claim among them. `QuestionRelay` holds the route, the publishing and the answers, and `SqliteWaitingQuestionStore` the record. The session-request tools and the dispatch wait route hand the deliveries to the Manager.

### Invariant: Presence picks the route once

```meta
type: invariant
rule: sessions.question-relay.presence-picks-the-route-once
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Asked_while_away_it_is_routed_to_backlog, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Asked_at_the_keyboard_it_stays_in_the_session_until_the_notify_delay_passes, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Asked_while_away_it_is_routed_to_backlog_and_due_at_once, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.A_held_question_is_published_by_the_escalation_timer_once_the_delay_passes]
```

A Waiting Question's route is set from the person's Presence when it is asked, and never changes: an InSession question becomes Notified only when its escalate at passes.
The caller passes the question and never a route, because only the desktop knows where the person is.

Enforced at: `WaitingQuestions.PresencePicksTheRouteOnce` (`sessions.question-relay.presence-picks-the-route-once`), in `WaitingQuestions.Ask()`; also held at `WaitingQuestions.Ask()` (the route, set once), `QuestionRelay.AskAsync()` (presence read when asked), `QuestionRelay.EscalateDueAsync()`

### Invariant: Presence never takes a question back

```meta
type: invariant
rule: sessions.question-relay.presence-never-takes-a-question-back
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_published_question_is_never_published_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Publishing_takes_one_notification_per_question_and_never_goes_back]
```

A Notified question never returns to InSession; only an answer or the session's end ends it.
Opening Backlog to answer is input too, so a question taken back on input would close as the person reached for it.

Enforced at: `WaitingQuestions.PresenceNeverTakesAQuestionBack` (`sessions.question-relay.presence-never-takes-a-question-back`), in `WaitingQuestions.Notify()` and `Postpone()`; also held at `WaitingQuestions.Notify()`, `Postpone()` (InSession only); nothing moves a Notified question back

### Invariant: One Waiting Question per tool use

```meta
type: invariant
rule: sessions.question-relay.one-waiting-question-per-tool-use
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.The_same_tool_use_finds_the_first_question, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Registering_the_same_session_and_tool_use_finds_the_first_question, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Registering_the_same_session_and_tool_use_twice_returns_the_existing_question, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteWaitingQuestionStoreTests.Registering_the_same_session_and_tool_use_twice_returns_the_first]
```

A second `ask` for the same session and tool use answers the question already registered and publishes nothing new.
Hooks installed at two scopes both fire for one dialog.

Enforced at: `WaitingQuestions.OneWaitingQuestionPerToolUse` (`sessions.question-relay.one-waiting-question-per-tool-use`), in `WaitingQuestions.DuplicateOf()`; also held at `WaitingQuestions.DuplicateOf()`, `SqliteWaitingQuestionStore.RegisterAsync()` (one immediate transaction)

### Invariant: Answered and Closed are final

```meta
type: invariant
rule: sessions.question-relay.answered-and-closed-are-final
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Answered_and_Closed_are_final, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Answered_and_Closed_are_final, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.A_replayed_answer_changes_nothing]
```

An Answered or Closed question changes state no further; an answer that arrives after it closed is not delivered.
The one change left is to its delivery: one not yet sent is withdrawn when the person answers in the
session or the session ends. The question stays Answered with Backlog's answers
([An answer in the session withdraws a delivery not yet sent](#invariant-an-answer-in-the-session-withdraws-a-delivery-not-yet-sent)).

Enforced at: `WaitingQuestions.AnsweredAndClosedAreFinal` (`sessions.question-relay.answered-and-closed-are-final`), in `WaitingQuestions.Close()`; also held at `WaitingQuestions.Answer()`, `Close()`, `Notify()`

### Invariant: An answer in the session closes the question everywhere

```meta
type: invariant
rule: sessions.question-relay.an-answer-in-the-session-closes-the-question-everywhere
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.Answered_in_the_session_it_is_answered, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Answered_in_the_session_it_is_answered_with_the_answers_and_gets_no_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Answered_in_the_session_closes_its_notifications_with_the_answers]
```

A question still open when it is answered in the session moves to Answered, closes each of its notifications with the answers, and gets no delivery.

Enforced at: `WaitingQuestions.AnAnswerInTheSessionClosesTheQuestionEverywhere` (`sessions.question-relay.an-answer-in-the-session-closes-the-question-everywhere`), in `WaitingQuestions.Close()`; also held at `WaitingQuestions.Close()`, `QuestionRelay.CloseAsync()` (each notification closed with its answer)

### Invariant: An answer in the session withdraws a delivery not yet sent

```meta
type: invariant
rule: sessions.question-relay.an-answer-in-the-session-withdraws-an-undelivered-delivery
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.An_answer_in_the_session_withdraws_a_pending_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.An_answer_in_the_session_withdraws_a_pending_delivery_and_keeps_backlogs_answers, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.An_answer_in_the_session_leaves_a_claimed_delivery_to_its_dispatcher, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.An_answer_in_the_session_withdraws_a_claim_whose_lease_ran_out, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.The_session_ending_withdraws_a_claimed_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.A_withdrawn_delivery_is_never_offered_again, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.A_delivered_answer_is_not_withdrawn, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.Every_answer_accepted_in_backlog_becomes_a_pending_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.An_answer_accepted_for_a_dialog_is_a_pending_delivery_even_right_after_a_get_answer, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Answered_in_the_session_after_Backlog_answered, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.A_delivered_answer_is_not_withdrawn_by_an_answer_in_the_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.The_session_ending_withdraws_the_undelivered_answers_of_its_questions, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteWaitingQuestionStoreTests.A_withdrawn_delivery_is_no_longer_listed_as_undelivered, unit:dotnet:Backlog.Modules.Notifications.UnitTests.Mcp.NotificationToolsRelayTests.Close_after_backlog_answered_withdraws_the_unsent_delivery_and_answers_backlogs_answers]
```

A question answered in Backlog first, whose delivery is still Pending, gets no message once the person answers it in the session: the delivery is withdrawn and never handed out again.
The question stays Answered with Backlog's answers. A Claimed delivery is being sent, and its own message reaches the hooks as a prompt, so an answer in the session leaves it to its dispatcher; the session ending withdraws a Claimed one too, since nobody can receive it.
A Delivered delivery is not undone: its message already reached the session.
Whichever answer comes first wins, and a stale one never reaches a session that already has its answer.

Enforced at: `WaitingQuestions.AnAnswerInTheSessionWithdrawsAnUndeliveredDelivery` (`sessions.question-relay.an-answer-in-the-session-withdraws-an-undelivered-delivery`), in `WaitingQuestions.Close()`

### Invariant: Only a paired device's answer reaches the session

```meta
type: invariant
rule: sessions.question-relay.only-a-paired-devices-answer-reaches-the-session
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.An_answer_from_a_revoked_device_is_dropped, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayDeviceTests.An_answer_from_a_paired_device_becomes_a_delivery_and_records_its_device, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayDeviceTests.A_prose_answer_from_a_paired_device_becomes_the_managers_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayDeviceTests.An_answer_from_a_device_not_paired_now_is_dropped_and_audited, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayDeviceTests.A_device_that_cannot_be_checked_throws_so_the_answer_is_replayed, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.RosterPairedDevicesTests.A_device_listed_once_and_then_gone_is_revoked, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.RosterPairedDevicesTests.A_device_never_listed_is_unknown, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.NotificationSyncTests.A_reply_from_a_device_not_paired_now_is_rejected_and_the_question_can_be_answered_again]
```

The owner's notification exchange rejects a reply from a device not paired now before it is accepted, so the question's notification stays answerable ([A reply comes from a device paired now](../notifications/domain.invariants.md#invariant-a-reply-comes-from-a-device-paired-now)). The relay's check below is defence in depth.
An answer becomes a delivery only when the device it came from is one of the owner's paired devices now, or this desktop.
An answer from a revoked or unknown device is dropped: the question stays open, and the audit log records the device and the question.
A device that cannot be checked is never taken as paired; the answer waits for the next start.

Enforced at: `QuestionRelay.OnlyAPairedDevicesAnswerReachesTheSession` (`sessions.question-relay.only-a-paired-devices-answer-reaches-the-session`), in `QuestionRelay.HandleAnswerAsync()`; also held at `NotificationSyncSession.ReplyComesFromADevicePairedNow` (before `Accept()`), `QuestionRelay.HandleAnswerAsync()` (asks `IPairedDevices` before recording), `RosterPairedDevices.StandingOfAsync()` (the owner's device list)

### Invariant: A delivery carries only the stored question and the accepted answer

```meta
type: invariant
rule: sessions.question-relay.a-delivery-carries-only-the-stored-question-and-the-accepted-answer
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_delivery_carries_the_stored_question_and_the_accepted_answer, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_delivery_carries_the_stored_question_and_the_accepted_answer, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_dialog_of_several_questions_is_delivered_numbered_one_per_line, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_delivery_is_handed_out_before_an_older_session_request]
```

A delivery holds the session id, the question as the session asked it and the answer the owner accepted, and nothing else the Manager could act on.
The Manager never answers a question itself, and writes its message from these alone.

Enforced at: `WaitingQuestions.ADeliveryCarriesOnlyTheStoredQuestionAndTheAcceptedAnswer` (`sessions.question-relay.a-delivery-carries-only-the-stored-question-and-the-accepted-answer`), in `WaitingQuestions.DeliveryText()`; also held at `WaitingQuestions.DeliveryText()`, `AnswerDeliveryPayload.From()` (ADR 0094 §9)

### Invariant: Only one Manager holds a delivery

```meta
type: invariant
rule: sessions.question-relay.only-one-manager-holds-a-delivery
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_second_dispatcher_cannot_claim_a_held_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_second_dispatcher_cannot_claim_a_held_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_lapsed_claim_reads_as_pending_again_and_can_be_claimed_by_another, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.Delivered_is_final, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.Only_the_holder_marks_a_delivery, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_lapsed_claim_nobody_took_since_is_still_marked_delivered_by_its_claimant, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AnswerDeliveriesTests.A_released_delivery_is_pending_and_held_back_from_the_route_for_one_lease, unit:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.DeliveryToolsTests.A_lapsed_claim_reads_as_pending_and_its_holder_can_no_longer_release_it]
```

A delivery is claimed only while Pending, under a two-minute lease; a lease that runs out reads as Pending again, and Delivered is final.
Only the dispatcher holding the claim marks it, but its `delivered` still counts after its lease ran out while nobody else claimed it, because the answer was sent.
A release holds the delivery back from the wait route and from a new claim for one lease.

Enforced at: `WaitingQuestions.OnlyOneManagerHoldsADelivery` (`sessions.question-relay.only-one-manager-holds-a-delivery`), in `WaitingQuestions.ClaimDelivery()`; also held at `WaitingQuestions.ClaimDelivery()`, `MarkDelivered()`, `ReleaseDelivery()`, applied in one write by `SqliteWaitingQuestionStore.ChangeAsync()` (ADR 0094 §9)

### Invariant: Deliveries come before session requests, and only for a session the desktop app holds open

```meta
type: invariant
rule: sessions.question-relay.deliveries-go-only-to-a-session-the-desktop-app-holds-open
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsRuleProofs.A_delivery_whose_session_the_desktop_app_does_not_hold_open_is_passed_over, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_delivery_is_handed_out_before_an_older_session_request, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.Deliveries_are_handed_out_oldest_answer_first, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_delivery_whose_session_the_desktop_app_does_not_hold_open_is_not_handed_out, unit:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_released_delivery_is_held_back_for_one_lease]
```

The dispatch wait route hands out a due delivery, oldest answer first, before any session request, because its session already holds a worktree.
A delivery whose session has no open record in the Claude desktop app is never handed out.
A CLI session gets its answer only in the session, and an ended one has nobody to send it to.

Enforced at: `WaitingQuestions.DeliveriesGoOnlyToASessionTheDesktopAppHoldsOpen` (`sessions.question-relay.deliveries-go-only-to-a-session-the-desktop-app-holds-open`), in `WaitingQuestions.FirstDeliverable()`; also held at `SessionRequestWaitEndpoint.WaitAsync()`, `WaitingQuestions.DueDeliveries()`, `DesktopSessionIds` (ADR 0094 §9)

## Machine Registry

```meta
type: invariants
related: [.devbook/domain/sessions/domain.md#machine-registry]
```

> The rule the machine list holds every session record to.

### Invariant: A machine is known by its device identity

```meta
type: invariant
rule: sessions.machine-registry.machine-is-known-by-its-device-identity
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionsAdapterRuleProofs.A_machine_that_sent_two_records_and_this_device_echoed_back_are_one_row_each, unit:dotnet:Backlog.Modules.Sessions.UnitTests.FileSystem.SessionMachineRegistryTests]
```

A machine's `MachineId` is the device identity Sync pairs on, never its name. The
registry lists a machine once per id, this device first, and passes over a
record whose environment id is not a device identity.

Enforced at: `SessionMachineRegistry.MachineIsKnownByItsDeviceIdentity` (`sessions.machine-registry.machine-is-known-by-its-device-identity`), in `SessionMachineRegistry.GetMachinesAsync()`
