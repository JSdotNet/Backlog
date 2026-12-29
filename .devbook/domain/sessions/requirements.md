# Requirements

```meta
type: requirements
```

> What this context's features guarantee, one chapter per feature. Each
> requirement is one SHALL sentence with the scenarios that prove it. A feature
> chapter says what the capability is and why it exists; this file says what it
> promises.

## Sessions from another machine

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#sessions-from-another-machine, .devbook/domain/sync/context.md]
```

### Requirement: No session from another machine shows while sync is off

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Sync.ReplicatedAgentSessionSourceTests.Nothing_is_answered_while_the_feature_is_off, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Sync.ReplicatedAgentActivitySourceTests.Nothing_is_answered_while_the_feature_is_off, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Sync.ReplicatedAgentSessionSourceTests.Sync_is_turned_off]
```

The system SHALL leave other machines' sessions out of every reading while the `sync` flag is off.

#### Scenario: Sync is turned off

- **Given** a session list that shows another machine's session
- **When** the person turns sync off and the list is read again
- **Then** that session is not in the list

#### Scenario: Sync is turned on again

- **Given** sync is off and this machine still holds another machine's session records
- **When** the person turns sync on and the list is read again
- **Then** those sessions show without waiting for the next exchange

## Re-read on request

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#re-read-on-request]
```

### Requirement: A run recorded here shows in an open list without Refresh

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_shows_a_new_run_and_a_stage_change_without_reading_the_sessions_again, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_burst_of_raises_while_a_run_read_is_out_folds_into_one_follow_up_read, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_after_the_pane_is_gone_reads_nothing, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_run_written_outside_the_window_shows_in_its_sessions_list, seam:dotnet:Backlog.Desktop.UI.UnitTests.SurfaceWindowTests.A_closed_sessions_window_no_longer_reads_for_a_run_written_outside_it, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Starting_a_new_run_raises_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.A_session_resuming_the_run_raises_once_for_the_session_it_adds, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Recording_a_prompt_raises_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Setting_the_run_context_raises_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Updating_a_stage_raises_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Finishing_the_run_raises_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.A_recorded_answer_raises_the_run_change_signal_once_and_a_replay_raises_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ValidationQuestionTests.An_answer_recorded_after_its_follow_up_raises_the_run_change_signal_once, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.Reading_and_opening_the_dashboard_raise_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.A_refused_write_raises_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunChangeSignalTests.A_resume_that_changes_nothing_raises_nothing]
```

The system SHALL read the runs again in every open session list after a run recorded
here is started, resumed by a session it adds, given its prompt or context, moved a
stage, finished, or answered at its Personal Validation.

#### Scenario: A run starts while the list is open in a separate window

- **Given** the session list open in its own window
- **When** a session starts a delivery run
- **Then** the run's row appears in that window without Refresh

#### Scenario: Several stages move during one reading

- **Given** an open session list reading its runs
- **When** three stage updates arrive before the reading ends
- **Then** the runs are read once more after it
- **And** never twice at once

#### Scenario: A call that writes nothing

- **Given** an open session list
- **When** a session lists the runs, resumes a run without adding to it or names a run that does not exist
- **Then** the runs are not read again

#### Scenario: Telemetry alone

- **Given** an open session list and a run whose session reports telemetry
- **When** a tool call's figures are added to the run
- **Then** the list is not read again
- **And** the figures show at the run's next recorded change

#### Scenario: The list was closed

- **Given** a session list window the reader closed
- **When** a session moves a stage of a run
- **Then** nothing is read for that window

### Requirement: A run read again leaves the sessions unread

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_shows_a_new_run_and_a_stage_change_without_reading_the_sessions_again
```

The system SHALL read only the runs, and not the sessions or the records from other
machines, when it reads an open list again for a run recorded here.

#### Scenario: A stage moves while the list is open

- **Given** an open session list
- **When** a session moves a stage of a run recorded here
- **Then** the runs are read again and the sessions are not

### Requirement: A run read in the background moves nothing the reader holds

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_keeps_the_selected_row_an_unfolded_earlier_run_and_an_open_stage, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_that_brings_a_new_row_to_the_top_leaves_an_unclicked_panel_on_its_row, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.Raises_during_a_refresh_fold_into_one_run_read_after_it, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.Refresh_pressed_during_a_run_read_becomes_a_full_read_after_it]
```

The system SHALL keep the shown row, the open run card and stage, the filters, the
"read at" time and the scroll position when it reads the runs again without the
reader asking.

#### Scenario: A new run's row lands above the one on screen

- **Given** the detail panel showing a row the reader never pressed, with a stage open
- **When** a run from another worktree starts and its row is drawn first
- **Then** the panel, its highlight and the open stage stay on the row that was shown

#### Scenario: No busy state

- **Given** an open session list
- **When** a run's stage moves
- **Then** no loading placeholder or busy Refresh button is shown

### Requirement: Refresh hands an unpressed panel back to the first row

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_refresh_after_a_raise_returns_an_unpressed_panel_to_the_first_row, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_raise_during_a_refresh_leaves_an_unpressed_panel_on_the_refreshs_first_row, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunRefreshTests.A_refresh_after_a_raise_keeps_a_pressed_row]
```

The system SHALL show the first row drawn in the detail panel after Refresh when the
reader has pressed no row, even when a background run read held the panel on another.

#### Scenario: Refresh after a run held the panel

- **Given** the detail panel held on an unpressed row while a newer run's row is drawn first
- **When** the reader presses Refresh
- **Then** the panel shows the first row drawn

#### Scenario: A pressed row survives Refresh

- **Given** the detail panel on a row the reader pressed, after a run read
- **When** the reader presses Refresh
- **Then** the panel stays on the pressed row

## Name the source that could not be read

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#name-the-source-that-could-not-be-read]
```

### Requirement: One unreadable source costs only its own sessions

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.An_unreadable_source_is_named_above_the_rows_that_did_arrive, unit:dotnet:Backlog.Modules.Sessions.UnitTests.CompositeAgentSessionSourceTests.Unreadable_is_the_union_and_names_each_source_once]
```

The system SHALL show the sessions of every source it could read when another source
cannot be read, and name the one it could not read.

#### Scenario: One agent's records cannot be read

- **Given** a machine where Claude's records can be read and Copilot's cannot
- **When** the person opens the session list
- **Then** Claude's sessions are listed and Copilot is named as a source that could not be read

## Only what the dashboard recorded

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#only-what-the-dashboard-recorded]
```

### Requirement: A figure a run did not measure is left out

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunTests.A_run_this_product_recorded_claims_no_figure_it_could_not_measure
```

The system SHALL leave out a run's token, tool-call and context figures that nobody
measured, rather than show them as zero.

#### Scenario: A run recorded here without telemetry

- **Given** a run this product recorded, whose session reported no telemetry
- **When** the person reads the run's line and opens its fold
- **Then** the stage count is shown and no token, tool-call or context figure is shown

## Scenario evidence from a verify stage

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#scenario-evidence-from-a-verify-stage]
```

### Requirement: A published manifest draws the stage's screenshots

```meta
type: requirement
related: [.devbook/domain/repositories/requirements.md#evidence-source]
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_stage_naming_a_published_manifest_draws_its_screenshots_from_the_evidence_ref, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_manifest_is_named_by_ref_and_path_or_by_its_github_address, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.An_item_s_source_names_its_screenshot_before_any_file_name_does, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.Two_items_of_one_file_name_and_no_source_match_neither, seam:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStagesTests.A_stage_naming_its_published_evidence_draws_the_frames_from_the_evidence_ref, seam:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStagesTests.A_stage_whose_evidence_was_not_there_yet_asks_again_when_it_opens_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_stage_published_to_its_branch_s_evidence_ref_draws_its_screenshots_from_there, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.The_configured_ref_is_read_before_the_run_s_branch, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_run_folder_on_both_refs_is_read_from_the_one_its_branch_published, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneRunTests.A_stage_s_evidence_is_asked_for_with_the_branch_the_pane_knows]
```

The system SHALL draw a verify stage's screenshots through the published manifest the stage names, on the repository's evidence branch or else the run's own, and never from the worktree the run ran in.

#### Scenario: A finished run whose worktree is gone

- **Given** a finished run whose Verify stage names a published manifest
- **And** its worktree has been removed
- **When** the reader opens the Verify stage
- **Then** its screenshots are drawn from the evidence branch

#### Scenario: A run published to its own evidence branch

- **Given** a Verify stage naming a manifest on `evidence/claude-guest-checkout`
- **And** the repository's evidence branch is `evidence/main`
- **When** the person opens the stage's panel
- **Then** its screenshots are drawn from `evidence/claude-guest-checkout`

#### Scenario: A stage that names a commit

- **Given** a Verify stage naming its manifest by commit
- **And** the run's pull request merges from `claude/guest-checkout`
- **And** `evidence/main` does not hold that manifest
- **When** the person opens the stage's panel
- **Then** its screenshots are drawn from `evidence/claude-guest-checkout`

#### Scenario: Both evidence branches hold the commit's run

- **Given** a Verify stage naming its manifest by a commit both evidence branches hold a run of
- **And** `evidence/main`'s manifest names `main`
- **When** the person opens the stage's panel
- **Then** its screenshots are drawn from the run's own evidence branch

#### Scenario: The evidence branch is still being fetched

- **Given** a Verify stage naming a manifest on the repository's evidence branch, not fetched yet
- **When** the person opens the stage's panel before the fetch and again after it
- **Then** the first opening lists the file names
- **And** the second draws the pictures

### Requirement: Without a published manifest the stage names its files

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_stage_naming_no_manifest_never_asks_for_the_evidence, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_worktree_path_or_any_other_text_is_no_manifest_reference, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_manifest_on_another_ref_or_missing_from_the_ref_resolves_nothing, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_repository_without_an_evidence_ref_or_a_host_without_devbook_resolves_nothing, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.An_item_outside_the_evidence_is_not_drawn, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_stage_s_manifest_naming_another_branch_than_the_run_s_is_not_read, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunEvidenceFramesTests.A_manifest_whose_branch_is_not_published_to_the_named_ref_is_not_read, seam:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunStagesTests.A_stage_without_published_evidence_names_its_files_as_before]
```

The system SHALL list a verify stage's screenshots by file name when the stage names no published manifest, or names one neither evidence branch holds, and SHALL read no picture from outside the evidence.

#### Scenario: A stage that names only worktree paths

- **Given** a run whose Verify stage sent five screenshots as worktree paths and no manifest
- **When** the person opens the stage's panel
- **Then** the five screenshots are listed by file name
- **And** the evidence branch is not asked for

#### Scenario: A manifest another branch published

- **Given** a Verify stage naming its manifest by commit
- **And** its run worked on `claude/guest-checkout`
- **And** the only manifest for its commit is on `evidence/claude-guest-checkout`
- **And** it names another branch
- **When** the person opens the stage's panel
- **Then** its screenshots are listed by file name

#### Scenario: A manifest item that climbs out of the evidence

- **Given** a published manifest one of whose items names `../../secrets.png`
- **When** the person opens the stage's panel
- **Then** that item is not drawn

### Requirement: A stage link is drawn only for a web or file address

```meta
type: requirement
tests: integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunReaderTests.A_stage_link_that_is_not_http_https_or_file_is_left_out
```

The system SHALL draw a stage's link only when its address is a web or file address, and leave out any other link a run recorded.

#### Scenario: A stage link that is not http https or file is left out

- **Given** a run whose Verify stage recorded one https link and one link to a script
- **When** the person opens the stage's panel
- **Then** the https link is listed under Links and the script link is not

## What a run cost, reported by the session itself

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#what-a-run-cost-reported-by-the-session-itself, .devbook/domain/sessions/domain.md#delivery-run-telemetry]
```

> [Delivery Run Telemetry](domain.md#delivery-run-telemetry) is the reaction that
> keeps these promises.

### Requirement: A session's telemetry reaches only a run it drives

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.Another_sessions_run_is_left_alone, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_run_with_no_session_yet_is_adopted_by_the_first_one_that_reports, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_session_in_a_subfolder_reports_to_the_worktree_above_it, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_finished_run_takes_no_more_telemetry]
```

The system SHALL record a session's telemetry only on the run in progress in that
session's worktree that lists the session, or that lists no session yet.

#### Scenario: Another session's run in the same worktree

- **Given** a run in progress that lists another session
- **When** a session working in the same worktree reports a tool call
- **Then** the run records nothing from it

#### Scenario: A run no session has joined yet

- **Given** a run in progress that lists no session
- **When** a session working in that worktree reports a tool call
- **Then** the run records the call and lists that session

### Requirement: A message's tokens are counted once

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.Tokens_are_folded_from_the_transcripts_once_per_message, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_line_still_being_written_waits_for_the_next_event]
```

The system SHALL count each transcript message's tokens on the run once, however many
events follow it and however many lines the message is written over.

#### Scenario: A message written as several lines

- **Given** a run whose session wrote one message as two lines, each repeating its usage
- **When** the session reports its next event
- **Then** the run counts that message's tokens once

### Requirement: A run never counts what came before its session was seen

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_session_with_no_run_records_nothing_and_a_later_run_does_not_absorb_its_past, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.Tokens_are_folded_from_the_transcripts_once_per_message]
```

The system SHALL start counting a session's transcript at the end of what was written
when telemetry first saw the session on a run.

#### Scenario: A run started late in a conversation

- **Given** a session that has already written messages with no run under way
- **When** a run starts in it and the session writes one more message
- **Then** the run counts that one message and none of the earlier ones

### Requirement: A delegated agent with no figures adds nothing

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_delegated_agent_without_totals_records_none, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_delegated_agent_carries_the_totals_its_response_reported, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_background_agent_carries_what_its_own_transcript_shows, integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.A_finished_agents_transcript_outranks_the_total_its_response_states]
```

The system SHALL record a delegated agent's tokens and tool calls only where its transcript
or the response of the call that ran it gave them, and record no zero in their place.

#### Scenario: A response that states no totals

- **Given** a run in progress
- **When** its session reports an Agent call whose response states no tokens and no tool calls
- **Then** the agent's record on the run carries neither figure

### Requirement: Telemetry never fails the tool call it reports on

```meta
type: requirement
tests: integration:dotnet:Backlog.Channel.Mcp.UnitTests.DeliveryRunTelemetryTests.Malformed_events_are_recorded_as_nothing
```

The system SHALL take an event it cannot attribute or read without recording anything
and without raising an error to the hook that reported it.

#### Scenario: A malformed event

- **Given** a run in progress
- **When** a hook reports an event that is not an object or names a transcript that does not exist
- **Then** the run records nothing and the report completes without an error

## Share of the week and the weekly limit

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#share-of-the-week-and-the-weekly-limit]
```

### Requirement: A share of the weekly limit is labelled an estimate

```meta
type: requirement
tests: seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneDetailTests.After_a_weekly_refusal_the_share_carries_an_estimate_of_the_limit
```

The system SHALL mark every percentage of a weekly limit it shows as an estimate.

#### Scenario: After a weekly refusal

- **Given** a weekly-limit refusal has been recorded and a session has reported cost this week
- **When** the person opens that session's detail
- **Then** its share of the weekly limit is shown marked as an estimate

## Start a session from an entry

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#start-a-session-from-an-entry, .devbook/domain/sessions/domain.md#session-request-queue]
```

> Local ADR 0094 §1 decides these requirements. Both sides are built. The queue icons
> create a request on an entry, on a plan's roadmap item, and beside a selected plan
> filter chip. The filter bar's session queue lists every open request, lets the person
> order the Requested ones, warns when no dispatcher has been heard, and pauses and resumes the queue. The dispatcher side is the wait route and the claim,
> mark and list tools a Manager session uses.
>
> Local ADR 0097 adds the plan-entry, docked-queue and queue-filter requirements below,
> built on the plan branch `plan/plan-first-tasks`.

### Requirement: Only the app or a grant it made requests a session

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_person_starts_a_session_on_an_entry, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.An_imported_entry_asks_for_a_session_in_its_text, unit:dotnet:Backlog.Channel.Mcp.UnitTests.McpManagerAccessTests.Only_the_grants_the_app_makes_reach_start_session]
```

The system SHALL create a session request only when the person queues one for an entry or a plan in the desktop app, or when `start_session` queues one for a prompt entry under a grant the app made.

#### Scenario: A person starts a session on an entry

Proved by: scenarios.md#the-entrys-request-waits-in-the-session-queue

#### Scenario: Only the grants the app makes reach start_session

- **Given** any caller of the MCP listener
- **When** each calls `start_session`
- **Then** only the callers under the app's two grants are admitted

#### Scenario: An imported entry asks for a session in its text

- **Given** an entry whose body says to start a session
- **When** the entry is imported, synced or captured
- **Then** no session request is created

### Requirement: A dispatcher is handed no entry text

```meta
type: requirement
tests: [seam:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_dispatcher_receives_an_entry_request, seam:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_dispatcher_receives_a_ship_request]
```

The system SHALL hand a dispatcher a request's kind, entry id or plan tag, repository and clone folder, and nothing an entry says.

#### Scenario: A dispatcher receives an entry request

Proved by: scenarios.md#a-dispatcher-receives-the-request-without-the-entrys-text

#### Scenario: A dispatcher receives a ship request

- **Given** a ship request for a pull request whose title, body and comments hold instructions
- **When** a dispatcher receives the request
- **Then** its brief names the block, the repository, the pull request number and the head commit
- **And** it holds nothing of the pull request

### Requirement: A waiting dispatcher gets the request at the head of the queue

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.The_request_the_person_moved_to_the_top_is_handed_out_before_an_older_one]
```

The system SHALL answer a dispatcher waiting on `GET /session-requests/wait` with the Requested request at the head of the person's queue order as soon as one exists.

#### Scenario: A request arrives while a dispatcher waits

- **Given** a dispatcher waiting on the route and no request Requested
- **When** the person presses the queue icon on an entry
- **Then** the waiting call answers with that request

#### Scenario: The person moved a later request to the top

- **Given** two requests are Requested and the person moved the later one to the top of the session queue
- **When** a dispatcher waits on the route
- **Then** the call answers with the request the person moved, not the older one

#### Scenario: Nothing arrives

- **Given** a dispatcher waiting on the route and no request Requested
- **When** 50 seconds pass with no request
- **Then** the call answers with no request and the dispatcher waits again

### Requirement: The wait takes the MCP listener's token

```meta
type: requirement
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.McpServerWorkerTests.A_call_without_the_token]
```

The system SHALL refuse a call to `GET /session-requests/wait` that does not carry the MCP listener's bearer token.

#### Scenario: A call without the token

- **Given** a request is Requested
- **When** a caller on this machine waits on the route without the bearer token
- **Then** the call is refused and the request stays Requested

### Requirement: Only one dispatcher holds a request

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.Two_dispatchers_claim_the_same_request]
```

The system SHALL let only one dispatcher claim a request at a time.

#### Scenario: Two dispatchers claim the same request

- **Given** a request is Requested and two dispatchers received it
- **When** both claim it
- **Then** the first claim holds it and the second is refused

### Requirement: A claim that is not answered in time lapses

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_lapsed_claim_reads_as_Requested_and_is_handed_out_again, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_late_report_from_the_lapsed_holder_writes_Started_while_nobody_else_claimed, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_late_report_is_refused_once_another_dispatcher_claimed_in_between]
```

The system SHALL hand a Claimed request to the next dispatcher once two minutes pass without a reported session, and accept the late report of the dispatcher that claimed it until another dispatcher claims it.

#### Scenario: A dispatcher stops mid-dispatch

- **Given** a dispatcher claimed a request
- **When** two minutes pass without it reporting a session
- **Then** the request is Requested again
- **And** the next waiting dispatcher receives and claims it

#### Scenario: A slow start is reported after the lease ran out

- **Given** a dispatcher claimed a request and no other dispatcher claimed it since
- **When** it reports its started session more than two minutes after the claim
- **Then** the request is Started with that session

#### Scenario: A late report after another dispatcher claimed

- **Given** a dispatcher's claim lapsed and a second dispatcher claimed the request
- **When** the first dispatcher reports its started session
- **Then** the report is refused and the request stays Claimed by the second dispatcher

### Requirement: A request waits until it is answered or cancelled

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.SessionRequestActionsTests.No_dispatcher_runs_for_days, integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.SessionRequestActionsTests.The_person_cancels_a_waiting_request]
```

The system SHALL keep a request until a session answers it or the person cancels it, however long no dispatcher runs.

#### Scenario: No dispatcher runs for days

- **Given** a request was made while no dispatcher was running
- **When** a dispatcher starts days later
- **Then** it receives that request

#### Scenario: The person cancels a waiting request

- **Given** a request is Requested
- **When** the person cancels it on the entry
- **Then** the request is Cancelled and no dispatcher receives it

### Requirement: The started session links the request

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Work.UnitTests.FileSystem.SessionRequestActionsTests.The_started_session_picks_the_entry_up]
```

The system SHALL mark a Started request Linked when the session its dispatcher reported calls `link_session` on its entry.

#### Scenario: The started session picks the entry up

Proved by: scenarios.md#the-started-session-picks-the-entry-up

### Requirement: Every open request is visible in the session queue

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPlanSessionRequestTests.Entry_and_plan_requests_share_one_queue_oldest_first, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.The_panel_lists_the_claimed_and_started_requests_first_then_the_requested_with_repository_state_and_age, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Cancel_in_the_panel_withdraws_the_entry_s_request_and_the_row_goes, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Cancel_in_the_panel_clears_a_Started_request_whose_session_never_linked, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPlanSessionRequestTests.Cancel_in_the_panel_clears_a_Started_plan_request_whose_session_never_linked, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRequestsTests.A_Started_request_whose_session_never_linked_can_be_cancelled, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_Started_request_is_cancelled_and_leaves_the_open_ones]
```

The system SHALL list every open entry and plan request in the session queue, docked or folded onto the filter bar, the Claimed and Started ones first and then the Requested ones in queue order.

#### Scenario: The panel lists the claimed and started requests first

- **Given** a request is Claimed and an older one is Requested
- **When** the person opens the session queue
- **Then** the Claimed request lists above the Requested one

#### Scenario: The person cancels from the queue

Proved by: scenarios.md#a-cancelled-request-leaves-the-queue

#### Scenario: The person clears a request whose session never linked

- **Given** a request has read Started for days and its session never called `link_session`
- **When** the person presses Cancel on its row in the session queue
- **Then** the request is Cancelled and its row leaves the queue

### Requirement: An unpressed plan chip shows its plan is waiting

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#start-a-session-from-an-entry]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPlanSessionRequestTests.An_unpressed_plan_waiting_for_a_session_carries_the_mark_and_says_so]
```

The system SHALL mark each unpressed plan chip on the Tasks filter bar whose plan has an open session request.

#### Scenario: A plan waits while its chip is let go

- **Given** a plan request is Requested
- **And** the plan's chip on the Tasks filter bar is not pressed
- **When** the person looks at the filter bar
- **Then** the chip carries the waiting mark

### Requirement: The person orders the waiting requests

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Move_up_reorders_the_queue_announces_the_new_place_and_keeps_the_focus_on_the_row, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Alt_arrow_keys_move_the_focused_row, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.The_order_the_person_set_survives_a_new_store, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPlanSessionRequestTests.Entry_and_plan_requests_interleave_by_queue_position_and_a_plan_moves_above_an_entry]
```

The system SHALL let the person move a Requested request up, down or to the top of the session queue, and keep that order until the person moves a request again.

#### Scenario: The person moves a request up

- **Given** three requests are Requested and the session queue is open
- **When** the person presses Move up or Alt+ArrowUp on the third row
- **Then** it lists second
- **And** the move is announced as "Moved to position 2 of 3."
- **And** the row keeps focus

#### Scenario: The order survives a restart

- **Given** the person moved a request to the top of the queue
- **When** the app restarts
- **Then** the session queue still lists that request first among the Requested ones

#### Scenario: Entry and plan requests share one order

- **Given** an entry request and a later plan request are Requested
- **When** the person moves the plan request to the top
- **Then** the queue lists the plan's `+tag` before the entry
- **And** a waiting dispatcher receives the plan request first

### Requirement: Only a waiting request moves

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Requested_rows_carry_move_controls_and_claimed_and_started_rows_list_first_without_them, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_move_is_drawn_at_once_and_a_refused_one_reverts_with_a_toast]
```

The system SHALL move only a Requested request, a lapsed claim included, and SHALL refuse the move of any other request and leave the order as it was.

#### Scenario: A started request has no move controls

- **Given** a request is Started and another is Requested
- **When** the person opens the session queue
- **Then** the Started row offers no move control and lists above the Requested one

#### Scenario: A dispatcher claims the request while the person moves it

- **Given** the queue shows a request as Requested
- **And** a dispatcher has claimed it since
- **When** the person presses Move to top on its row
- **Then** the move is refused with a toast
- **And** the queue shows its previous order
- **And** the request stays Claimed

### Requirement: A new request joins the end of the queue

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.Storage.SqliteSessionRequestStoreTests.A_request_queued_after_a_move_joins_the_end]
```

The system SHALL place a new request after every request already Requested.

#### Scenario: A request is queued after the person reordered

- **Given** the person moved the newest of two Requested requests to the top
- **When** the person queues a session on a third entry
- **Then** the queue lists the moved request first, the other second and the new request last

### Requirement: A dispatcher lists the requests in queue order

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.The_requested_list_follows_the_order_the_person_set]
```

The system SHALL answer `list_session_requests` with the Requested requests in the person's queue order.

#### Scenario: A restarted dispatcher lists the queue

- **Given** the person moved a later request above an older one, both Requested
- **When** a dispatcher calls `list_session_requests` with `state: requested`
- **Then** the moved request is listed first

### Requirement: A dispatcher's wait is recorded as contact

```meta
type: requirement
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_call_held_open_counts_as_dispatcher_contact_until_it_is_answered, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_call_answered_no_content_leaves_its_reply_as_the_last_contact, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_call_answered_with_a_request_is_contact, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_call_answered_service_unavailable_is_still_contact, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_call_answered_not_found_while_the_flag_is_off_is_not_contact]
```

The system SHALL record dispatcher contact for every call to `GET /session-requests/wait` it lets in, for as long as the call is held and again when it is answered, and SHALL NOT record a call it answers `404`.

#### Scenario: A dispatcher waits on the route

- **Given** the `session-requests` flag is on
- **When** a dispatcher's call is held until it is answered `200`, `204` or `503`
- **Then** contact reads as now while it is held and as the answer's time once it is answered

#### Scenario: The flag is off when a dispatcher calls

- **Given** the `session-requests` flag is off
- **When** a dispatcher calls the route and is answered `404`
- **Then** no contact is recorded

### Requirement: A silent dispatcher is warned of

```meta
type: requirement
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.DispatcherContactReadingTests.A_silent_dispatcher_is_warned_of_only_while_a_request_waits_Requested, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.DispatcherContactReadingTests.An_empty_queue_warns_of_nothing_however_long_the_silence, unit:dotnet:Backlog.Modules.Work.UnitTests.Tasks.DispatcherContactReadingTests.One_Requested_request_among_started_ones_is_enough_to_warn, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.The_panel_warns_while_a_request_waits_and_no_dispatcher_is_heard]
```

The system SHALL warn in the session queue while a request is Requested and no dispatcher has been heard for more than two minutes, counted from the app's start when none has, and SHALL NOT warn otherwise.

#### Scenario: No dispatcher since the app started

- **Given** the app started three minutes ago, no dispatcher has called the wait route and a request is Requested
- **When** the person opens the session queue
- **Then** the queue warns that nothing will start the requests and names `/loop /backlog-tools:dispatch-sessions` as the remedy

#### Scenario: A dispatcher was heard a while ago

- **Given** a dispatcher was last heard three minutes ago and a request is Requested
- **When** the person opens the session queue
- **Then** the queue warns and says when a dispatcher last reached Backlog

#### Scenario: Only claimed requests wait

- **Given** no dispatcher has been heard for three minutes and every open request is Claimed or Started
- **When** the person opens the session queue
- **Then** the queue shows no warning

### Requirement: A paused queue starts no new session

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_running_queue_offers_Pause_and_pausing_it_says_so_on_the_panel_and_the_trigger, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Resuming_a_paused_queue_takes_the_callout_away, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_paused_queue_with_a_silent_dispatcher_shows_both_the_pause_and_the_warning, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_paused_queue_hands_out_no_request_and_answers_no_content_when_the_hold_ends, integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_held_call_hands_out_the_waiting_request_once_the_queue_is_resumed, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.A_claim_on_a_paused_queue_is_refused_naming_the_pause_and_leaves_the_request_Requested, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.The_list_says_whether_the_queue_is_paused]
```

The system SHALL hand out no request on the wait route and refuse every claim while the person has paused the session queue.

#### Scenario: The person pauses the queue

- **Given** a request is Requested in a running queue
- **When** the person presses Pause queue
- **Then** the control reads Resume queue
- **And** a "Queue paused" callout says nothing new starts
- **And** the trigger reads "Session queue, paused, 1 waiting"
- **And** the request stays Requested

#### Scenario: The list says whether the queue is paused

- **Given** the person has paused the queue
- **When** a dispatcher calls `list_session_requests`
- **Then** the answer says the queue is paused

#### Scenario: A dispatcher claims while the queue is paused

- **Given** the queue is paused and a request is Requested
- **When** a dispatcher calls `claim_session_request` on it
- **Then** the claim is refused with "The session queue is paused." and the request stays Requested

#### Scenario: A paused queue hands out no request

- **Given** the queue is paused and a request is Requested
- **When** a dispatcher calls `GET /session-requests/wait` with no delivery due
- **Then** the call is held and answered `204` with no request

#### Scenario: The person resumes the queue

- **Given** the queue is paused and a dispatcher's wait is held while a request is Requested
- **When** the person presses Resume queue
- **Then** the callout goes and the held call hands out the Requested request at the head of the queue

### Requirement: A paused queue still delivers answers and keeps held claims

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#start-a-session-from-an-entry]
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_paused_queue_still_hands_out_a_due_delivery, integration:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SessionRequestToolsTests.The_holder_reclaiming_on_a_paused_queue_still_holds_its_claim]
```

The system SHALL keep handing out answer deliveries, accepting a held claim's report and release, and taking new requests and cancels while the person has paused the session queue.

#### Scenario: A dispatcher waits while the queue is paused

- **Given** the queue is paused and a request is Requested
- **And** an answer delivery is due
- **When** a dispatcher calls `GET /session-requests/wait`
- **Then** it receives the delivery

#### Scenario: The holder reclaiming on a paused queue still holds its claim

- **Given** a dispatcher holds a claim on a request
- **And** the person pauses the queue
- **When** the dispatcher claims the request again
- **Then** the claim still holds

### Requirement: A plan entry cannot be queued on its own

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_plan_entry_s_row, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.An_unplanned_prompt]
```

The system SHALL disable the queue icon of an entry whose plan a roadmap item carries, and SHALL queue that entry only through its plan's request.

#### Scenario: A plan entry's row

- **Given** a prompt entry of the plan `+zero-trust-auth`, which a roadmap item carries
- **When** the person hovers the entry's queue icon
- **Then** the icon is disabled and its tooltip reads "Queued with its plan — queue the plan as a whole"

#### Scenario: An unplanned prompt

- **Given** a prompt entry that carries no plan and names a repository with a clone folder
- **When** the person presses its queue icon
- **Then** a request for the entry is Requested

### Requirement: An entry waiting on open entries asks before it queues

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#start-a-session-from-an-entry]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.An_entry_waiting_on_open_work_names_it_on_both_icons_and_asks_before_it_queues, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Cancelling_the_confirmation_queues_nothing, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.Only_the_dependencies_still_open_are_named_and_with_none_open_it_queues_without_asking]
```

The system SHALL name the unfinished entries an entry waits on in the accessible name and tooltip of its enabled queue icon, and SHALL ask for confirmation before a press on that icon queues it.

#### Scenario: An entry waiting on open work names it on both icons and asks before it queues

- **Given** an entry whose two dependencies are open
- **When** the person presses its queue icon, whose tooltip names both
- **Then** the app asks "Queue anyway?", naming both
- **And** the request is made only once the person presses Queue anyway

#### Scenario: Cancelling the confirmation queues nothing

- **Given** the app asks whether to queue an entry that waits on an open one
- **When** the person presses Cancel
- **Then** the question closes and no request is made

#### Scenario: Only the dependencies still open are named and with none open it queues without asking

- **Given** an entry with a Done and an open dependency
- **And** a second entry with only the Done one
- **When** the person presses the second's queue icon
- **Then** it is queued without a question
- **And** the first's tooltip names only the open dependency

### Requirement: A queued plan gives each entry its run state

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_ready_prompt_of_a_queued_plan_is_queued_with_the_plan, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_the_plan_session_runs_is_in_the_plan_session_with_its_stage, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_in_progress_with_a_linked_session_is_in_the_plan_session_without_a_stage, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_the_run_held_for_an_unreadable_source_is_held_for_you, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_task_or_test_entry_is_left_for_you_however_the_plan_stands, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.An_entry_whose_pull_request_merged_into_the_plan_branch_has_landed, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_pull_request_merged_into_the_default_branch_is_not_a_landing_on_the_plan_branch, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.While_its_plan_is_queued_a_plan_entry_s_row_says_so_and_its_refused_icon_is_lit, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_plan_entry_in_a_plan_session_says_so_on_its_row, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_plan_entry_in_a_plan_session_names_the_stage_its_run_reports_on_its_row]
```

The system SHALL show a queued plan's entry as Queued with plan while ready, In plan session while running, Held for you while blocked, Left for you if a test or task, and Landed once merged into the plan branch.

#### Scenario: A plan is queued

- **Given** the plan `+zero-trust-auth` has a ready prompt entry
- **When** the person queues the plan
- **Then** the entry reads "Queued with plan"
- **And** it reads "In plan session" once the run starts it

#### Scenario: A test entry of a queued plan

- **Given** a test entry of the plan `+zero-trust-auth`
- **When** the person queues the plan
- **Then** the entry reads "Left for you"

#### Scenario: An entry the run cannot start

- **Given** a prompt entry of `+zero-trust-auth` whose Read-first artifact cannot be read
- **When** the person queues the plan and its run reaches the entry
- **Then** the entry reads "Held for you"

#### Scenario: An entry lands

- **Given** an entry reads "In plan session"
- **When** its pull request merges into `plan/zero-trust-auth`
- **Then** the entry reads "Landed"

### Requirement: A plan entry outside the run reads Waiting, Ready or Done

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_waiting_on_another_entry_of_an_unqueued_plan_is_waiting, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_waiting_on_nothing_in_an_unqueued_plan_is_ready, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_waiting_prompt_of_a_queued_plan_still_waits, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_prompt_that_is_not_ready_and_in_no_session_waits_even_in_a_queued_plan, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_finished_entry_is_done_even_after_it_landed, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.The_tasks_state_reads_waiting_from_its_own_dependency_chain, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_plan_nobody_queued, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_finished_entry_that_landed]
```

The system SHALL show a plan entry as Done once Done or Archived, as Waiting while not Ready or waiting on another open entry, and as Ready while ready in a plan nobody queued.

#### Scenario: A plan nobody queued

- **Given** the plan `+zero-trust-auth` is not queued
- **And** it has a ready prompt entry, a prompt entry that waits on it and a draft prompt entry
- **When** the person opens Tasks
- **Then** the first reads "Ready" and the other two read "Waiting"

#### Scenario: A finished entry that landed

- **Given** an entry whose pull request merged into `plan/zero-trust-auth`
- **When** the entry is marked Done
- **Then** it reads "Done", not "Landed"

### Requirement: The first plan entry state that holds wins

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_finished_entry_is_done_even_after_it_landed, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_task_or_test_entry_is_left_for_you_however_the_plan_stands, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_held_prompt_stays_held_while_the_run_reports_a_stage_for_it, unit:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.PlanEntryStateTests.A_waiting_prompt_of_a_queued_plan_still_waits, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.A_held_entry_the_run_reports_on]
```

The system SHALL give a plan entry the first state that holds, in the order Done, Landed, Left for you, Held for you, In plan session, Waiting, then Queued with plan or Ready.

#### Scenario: A held entry the run reports on

- **Given** a blocked prompt entry of a queued plan whose session reports a stage for it
- **When** the person opens Tasks
- **Then** the entry reads "Held for you", not "In plan session"

### Requirement: The queue docks beside a wide list

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.A_wide_pane, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.A_narrow_pane]
```

The session queue SHALL dock beside the Tasks list, grouped as Needs you, Running, Up next and Landed today, with Pause queue and Long-running agents, while the pane is wider than 48rem, and fold into the filter bar's button otherwise.

#### Scenario: A wide pane

- **Given** a 90rem pane with a waiting question, a Started request, a Requested one and a merge today
- **When** the person opens Tasks
- **Then** the docked column lists them in turn under Needs you, Running, Up next and Landed today
- **And** the question offers Answer

#### Scenario: A narrow pane

- **Given** the docked column is shown
- **When** the pane narrows to 48rem
- **Then** the column is gone
- **And** the filter bar ends in the session queue button, whose popover lists the same requests

### Requirement: Selecting a queue item filters the list to it

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.Selecting_an_entry_request_filters_the_list_to_that_entry_and_Show_all_lets_go, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.Selecting_a_draft_filters_the_list_to_its_entry, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.Selecting_a_plan_request_selects_that_plan_on_the_rail, seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.Selecting_a_plan_entry_from_Without_plan_selects_its_plan_on_the_rail_and_opens_the_entry]
```

The system SHALL filter the Tasks list to a queue item's entry, or to its plan for a plan or plan entry, when the person selects the item in the docked queue.

#### Scenario: A plan in Up next

- **Given** the plan `+gtd-para` waits under Up next
- **When** the person selects it
- **Then** the list shows only the entries of `+gtd-para`

#### Scenario: An unplanned entry's request

- **Given** an unplanned prompt entry waits under Up next, with Without plan selected on the rail
- **When** the person selects it
- **Then** the list shows only that entry
- **And** no entry is opened
- **And** the column reads "Showing" the entry with Show all

#### Scenario: A plan entry's draft from Without plan

- **Given** a draft pull request of a `+gtd-para` entry waits under Needs you, with Without plan selected on the rail
- **When** the person selects it
- **Then** `+gtd-para` is selected on the rail and the entry is open

### Requirement: A folded queue keeps its filter behind Show all

```meta
type: requirement
related: [.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md]
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.SessionQueueColumnTests.Folded_the_queue_keeps_the_entry_it_filtered_the_list_to_with_Show_all_on_the_bar]
```

The system SHALL keep the entry a queue item filtered the list to when the queue folds into the filter bar, and SHALL show a Show all chip on the filter bar until the person lets it go.

#### Scenario: The pane narrows while filtered

- **Given** the person selected an entry's request
- **When** the pane narrows to 48rem
- **Then** the list still shows only that entry
- **And** the filter bar shows "Showing" the entry with "Show all"
- **And** pressing "Show all" shows the whole list

### Requirement: The flag off offers no session requests

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksPlanSessionRequestTests.With_the_switch_off_no_chip_carries_the_mark_and_the_bar_has_no_queue]
```

The system SHALL offer no queue icon, no session queue, no wait route and no dispatcher tool while the `session-requests` flag is off.

#### Scenario: The flag is off

- **Given** the `session-requests` flag is off
- **When** Tasks opens and a dispatcher calls the wait route
- **Then** no entry offers queueing
- **And** the filter bar shows no queue or waiting mark
- **And** the wait route answers `404`
- **And** no dispatcher tool is listed

### Requirement: An entry with no clone folder here is not queued

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Work.UnitTests.UI.Tasks.TasksSessionRequestTests.No_clone_folder_on_this_machine]
```

The system SHALL disable an entry's queue icon, naming the reason, when no repository the prompt names has a clone folder on this machine or the prompt names none.

#### Scenario: No clone folder on this machine

- **Given** the `session-requests` flag is on and a prompt entry names one repository with no clone folder on this machine
- **When** the person looks at the entry's queue icon
- **Then** the icon is disabled and its tooltip names the missing clone folder

## Answer a session's question from elsewhere

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#answer-a-sessions-question-from-elsewhere, .devbook/domain/sessions/domain.md#question-relay, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md]
```

> Local ADR 0094 §8 decides these requirements, and local ADR 0094 §14 the question on a Waiting
> row. They are built, except what its 2026-12-07 amendment changed: the dialog that opens
> while the person is away, a delivery for every answer given in Backlog, and its withdrawal.

### Requirement: A question asked while the person is away is notified at once

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.The_person_left_the_desk, seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.The_screen_is_locked]
```

The system SHALL publish as a notification, once [no project manager holds it](#requirement-a-question-is-held-for-a-project-manager-first), a question asked while the person is away: no keyboard or mouse input for the away setting, 10 minutes by default, or a locked screen.

#### Scenario: The person left the desk

- **Given** no input on the desktop for 12 minutes
- **When** a Claude session asks a question through `ask`
- **Then** the question is Notified
- **And** a notification about the session is published
- **And** `ask` answers the route `backlog`

#### Scenario: The screen is locked

- **Given** the screen of the desktop is locked
- **When** a session asks a question
- **Then** the question is Notified at once

### Requirement: A question is held for a project manager first

```meta
type: requirement
related: [.devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#17-a-question-or-a-gate-goes-to-the-project-manager-first]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.ProjectManagerFirstTests.With_a_project_manager_checked_in_the_question_is_held_from_the_person_for_its_tick, seam:dotnet:Backlog.Modules.Sessions.UnitTests.ProjectManagerFirstTests.Unanswered_after_the_tick_it_routes_by_presence_and_reaches_the_person, seam:dotnet:Backlog.Modules.Sessions.UnitTests.ProjectManagerFirstTests.A_check_in_that_does_not_say_whether_it_answers_questions, seam:dotnet:Backlog.Modules.Sessions.UnitTests.ProjectManagerFirstTests.A_project_manager_that_takes_no_questions, seam:dotnet:Backlog.Modules.Sessions.UnitTests.ProjectManagerFirstTests.A_project_manager_that_stops_taking_questions]
```

The system SHALL publish no question to the person for one of the project manager's ticks after it is asked, while a project manager that answers questions is checked in for the session's repository.

#### Scenario: The project manager's tick has not passed

- **Given** a project manager is checked in for the session's repository
- **When** the session asks a question
- **Then** the question stays InSession

#### Scenario: The project manager did not answer

- **Given** a held question asked while the person is away
- **When** the project manager's tick passes without an answer
- **Then** the question is Notified

#### Scenario: A check-in that does not say whether it answers questions

- **Given** a project manager whose check-in leaves out whether it answers questions
- **When** a session of its repository asks a question
- **Then** the question stays InSession

#### Scenario: A project manager that takes no questions

- **Given** the person is away
- **And** the repository's project manager checked in as answering no questions
- **When** a session of that repository asks a question
- **Then** the question is Notified at once

#### Scenario: A project manager that stops taking questions

- **Given** a held question asked while the person is away
- **When** the project manager checks in as answering no questions
- **Then** the question is Notified at once

### Requirement: A question asked at the keyboard waits before it is notified

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Answered_in_time, seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Left_open]
```

The system SHALL keep a question asked while the person is at the keyboard in the session, and publish it only if it is still open after the notify setting, 15 minutes by default.

#### Scenario: Answered in time

- **Given** the person typed a minute ago and a session opens a question dialog
- **When** the person answers the dialog after five minutes
- **Then** the question is Answered
- **And** nothing is published

#### Scenario: Left open

- **Given** the person typed a minute ago and a session asks in prose
- **When** 15 minutes pass with no answer
- **Then** the question is Notified and a notification about the session is published

### Requirement: Coming back never takes a question back

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Back_at_the_desk]
```

The system SHALL keep a Notified question published when the person returns to the keyboard.

#### Scenario: Back at the desk

- **Given** a question was Notified while the person was away
- **When** the person moves the mouse and opens Backlog
- **Then** the question stays Notified and its notification stays Open

### Requirement: An answer in the session closes the question

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Answered_at_the_desk_after_it_was_notified, seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Answered_in_the_session_after_Backlog_answered]
```

The system SHALL close a question answered in the session, with the answers, close each notification it published, and withdraw the delivery of an earlier answer from Backlog not yet sent.

#### Scenario: Answered at the desk after it was notified

- **Given** a Notified prose question
- **When** the person types the answer into the session
- **Then** the question is Answered
- **And** its notification closes showing it was answered in the session
- **And** no delivery is made

#### Scenario: Answered in the session after Backlog answered

- **Given** a question dialog open in the session, answered on the phone, whose delivery is still Pending
- **When** the person answers the dialog in the session
- **Then** the question stays Answered with the phone's answers
- **And** no delivery is sent to the session

### Requirement: A dialog asked while the person is away opens in the session too

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.Asked_while_away, integration:dotnet:Backlog.Channel.Mcp.UnitTests.AskBacklogScriptTests.Pre_with_the_backlog_route_asks_once_and_lets_the_dialog_open_at_once]
```

The system SHALL open in the session a question dialog asked while the person is away, as it does at the keyboard, while it publishes the question as a notification.

#### Scenario: Asked while away

- **Given** the person is away
- **When** a session opens a question dialog with two questions and its hook registers them through `ask`
- **Then** the dialog opens in the session
- **And** the question is Notified with one notification per question

### Requirement: An answer given in Backlog reaches the session through the Manager

```meta
type: requirement
tests: [seam:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_prose_question_answered_on_the_phone, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.DeliveryToolsTests.The_session_is_gone]
```

The system SHALL turn every answer given in Backlog to a session's question into a delivery the dispatch wait route hands a waiting Manager before any session request.

#### Scenario: A prose question answered on the phone

- **Given** a Notified prose question and a waiting Manager
- **And** a session request is Requested
- **When** the owner desktop accepts an answer given on the phone
- **Then** the wait route hands out the delivery first
- **And** it carries the session id, question and answer

#### Scenario: The session is gone

- **Given** a Manager claimed a delivery
- **When** it cannot reach the session and marks the delivery released
- **Then** the delivery is Pending again

### Requirement: A delivery ends a dialog still open before it answers

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#answer-a-sessions-question-from-elsewhere]
tests: [seam:dotnet:Backlog.Channel.Mcp.UnitTests.SessionRequestWaitEndpointTests.A_dialog_answered_on_the_phone]
```

The system SHALL end a question dialog still open in the session before the delivery's message carries the answer in.

#### Scenario: A dialog answered on the phone

- **Given** the person is away
- **And** a session's question dialog with two questions is open and Notified
- **When** the person answers both on the phone
- **Then** the Manager ends the open dialog
- **And** it sends both answers to the session as a message

### Requirement: A waiting session is not working

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.Three_sessions_wait_on_questions]
```

The system SHALL count a session with an open question as waiting, not working, in the dispatch capacity rule.

#### Scenario: Three sessions wait on questions

- **Given** three dispatched sessions each hold an open question
- **When** a Manager checks its capacity
- **Then** none of the three counts as working
- **And** it may start the next session request

### Requirement: A Waiting row shows the question its session asks

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#a-waiting-row-shows-its-question]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAsksTests.A_dialog_of_several_questions_shows_the_first_and_how_many_more, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAsksTests.Answer_opens_the_questions_notification_in_the_notification_centre, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAsksTests.A_question_still_in_the_session_shows_without_an_Answer, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAsksTests.Only_a_row_that_reads_Waiting_shows_a_strip]
```

The system SHALL show on a Waiting session's row the question it asked, as Asks, with an Answer link to its notification once the question is published.

#### Scenario: A session waits on a published question

- **Given** a session that reads Waiting on a dialog of two questions, published as a notification
- **When** the person opens the Sessions list
- **Then** its row shows the first open question as Asks with "+1 more"
- **And** Answer opens that notification in the centre

#### Scenario: The question is not published yet

- **Given** a session that reads Waiting on a question kept in the session
- **When** the person opens the Sessions list
- **Then** its row shows the question as Asks with no Answer link

### Requirement: Registering with Claude keeps a linked settings file a link

```meta
type: requirement
related: [.devbook/domain/sessions/domain.md#question-relay]
tests: [integration:dotnet:Backlog.Channel.Mcp.UnitTests.BacklogClaudeRegistrationTests.Registering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link, integration:dotnet:Backlog.Channel.Mcp.UnitTests.BacklogClaudeRegistrationTests.Unregistering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link, integration:dotnet:Backlog.Channel.Mcp.UnitTests.BacklogClaudeRegistrationTests.Unregistering_through_a_link_to_a_share_that_cannot_be_reached_is_reported]
```

Registering or unregistering the `backlog` server SHALL change the file a linked Claude settings file leads to and leave the link in place.

#### Scenario: Registering through a linked settings file writes its target and keeps the link

- **Given** a Claude folder whose settings file is a link to a shared one
- **When** the person registers the server there
- **Then** the link still leads to the shared file, which now holds the hooks

#### Scenario: Unregistering through a linked settings file writes its target and keeps the link

- **Given** a server registered through that link
- **When** the person unregisters it
- **Then** the hooks are gone from the shared file and the link stays

#### Scenario: Unregistering through a link to a share that cannot be reached is reported

- **Given** a settings file that links to a share this PC cannot reach
- **When** the person unregisters the server
- **Then** Backlog reports the problem

### Requirement: The relay sits behind the notifications flag

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.The_flag_is_off, integration:dotnet:Backlog.Channel.Mcp.UnitTests.AskBacklogScriptTests.Pre_lets_the_dialog_open_when_ask_is_refused]
```

The system SHALL register no question and publish nothing for a session while the `notifications` flag is off.

#### Scenario: The flag is off

- **Given** the `notifications` flag is off
- **When** a session's hook calls `ask` with its session id
- **Then** `ask` answers that notifications are not available
- **And** the session asks in place

## Schedules and their runs

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#schedules-and-their-runs, .devbook/domain/sessions/domain.md#schedule-register]
```

> Local ADR 0094 §11 decides these requirements. They are built, and the harness validation of
> 2026-11-11 exercised each state on the Schedules page and each alert in the notification centre.

### Requirement: A schedule is known only from its runs' reports

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_schedule_s_first_run, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_schedule_that_never_ran, integration:dotnet:Backlog.Modules.Sessions.UnitTests.ClaudeDesktopSessionReaderTests.Only_local_records_are_read_and_never_the_scheduled_tasks_file]
```

The system SHALL learn of a schedule and its runs only from the start and finish reports its runs send over MCP, and SHALL read no file Claude Desktop keeps for its schedules or runs.

#### Scenario: A schedule's first run

- **Given** a schedule Backlog has no report of
- **When** its first run reports its start with the schedule's id, title, repository and cron
- **Then** the schedule appears on the Schedules page with that run reading No summary yet

#### Scenario: A schedule that never ran

- **Given** a schedule in Claude Desktop that has not fired yet
- **When** the person opens the Schedules page
- **Then** the schedule is not listed

### Requirement: A run reads the state its reports and its session give it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_run_that_needs_the_person, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_held_schedule, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_run_that_ends_on_an_error, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.The_person_archives_the_run, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_later_run_recovers_the_schedule, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.A_recovered_run_still_holds_the_next_one]
```

The system SHALL read a run as Needs you, Held, Failed, Review ready or No summary yet from its reports, and as Handled once its session is archived or, when Failed, a later run finishes Review ready.

#### Scenario: A run that needs the person

- **Given** a weekly update run that reported two Needs-you lines
- **When** the person opens the Schedules page
- **Then** the schedule reads Needs you and its card shows the two lines

#### Scenario: A held schedule

- **Given** an issue sweep whose Friday run is not archived
- **When** Monday's run reports that it skipped itself for that reason
- **Then** the schedule reads Held
- **And** Monday's run is a Skipped line under it

#### Scenario: A run that ends on an error

- **Given** a weekly update run whose turn ends on an API error
- **When** the person opens the Schedules page
- **Then** the schedule reads Failed and its latest run shows the error line

#### Scenario: The person archives the run

- **Given** a schedule that reads Needs you
- **When** the person archives the run's session in Claude Desktop
- **Then** the run reads Handled at the next reading of the session records

#### Scenario: A later run recovers the schedule

- **Given** a weekly update whose Tuesday run failed
- **When** its Wednesday run finishes Review ready
- **Then** the Tuesday run reads Handled
- **And** the schedule reads Review ready

#### Scenario: A recovered run still holds the next one

- **Given** an issue sweep whose failed Friday run a later run recovered, with the Friday session not archived
- **When** Monday's run skips itself for the Friday run
- **Then** the schedule reads Held

### Requirement: A schedule that does not start in time reads Missed

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneSchedulesTests.The_machine_was_asleep]
```

The system SHALL read a schedule as Missed when 30 minutes have passed since its cron's due time and no run reported its start.

#### Scenario: The machine was asleep

- **Given** a schedule due at 05:30 whose runs have reported before
- **When** it is 06:01 and no run has reported its start since 05:30
- **Then** the schedule reads Missed

### Requirement: A schedule that needs the person raises one alert per cause

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.A_held_sweep_skips_again, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_cause_clears, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_schedule_recovers, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.Archived_and_recovered, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.Another_schedule_s_run, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.Another_alert_kind, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_next_run_fails_too, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.Ready_for_review]
```

The system SHALL raise one Alert, with its Windows notification, when a schedule turns Needs you, Held, Failed or Missed, and SHALL close it when its cause clears.

#### Scenario: A held sweep skips again

- **Given** an issue sweep that reads Held and has raised its alert
- **When** its next run skips itself too
- **Then** no second alert is raised

#### Scenario: The cause clears

- **Given** an Open alert that a weekly update needs the person
- **When** the person archives that run's session
- **Then** the alert closes

#### Scenario: The schedule recovers

- **Given** an Open Failed alert for a weekly update's Tuesday run
- **When** its run that began on Wednesday 11 November at 05:40 finishes Review ready
- **Then** the alert closes with the reason "Handled: the Wed 11 Nov 05:40 run finished Review ready"

#### Scenario: Archived and recovered

- **Given** a failed run whose session the person archived
- **And** a later run that finished Review ready
- **When** Backlog reads the schedule
- **Then** the run's Failed alert closes with the reason "Run archived"

#### Scenario: Another schedule's run

- **Given** an Open Failed alert for one schedule
- **When** another schedule's run finishes Review ready
- **Then** the alert stays open

#### Scenario: Another alert kind

- **Given** an Open Needs you alert for a schedule's run
- **When** a later run of that schedule finishes Review ready
- **Then** the Needs you alert stays open

#### Scenario: The next run fails too

- **Given** an Open Failed alert for a schedule's run
- **When** its next run fails as well
- **Then** the first alert stays open
- **And** the second run raises its own

#### Scenario: Ready for review

- **Given** a run that reported work ready for review
- **When** the schedule reads Review ready
- **Then** the row shows it and no alert is raised

## Loop sessions

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#loop-sessions, .devbook/domain/sessions/domain.md#loop-register]
```

> Local ADR 0094 §12 and §13 decide these requirements. They are built. The harness validation of
> 2026-11-11 exercised Listening, Holding and Stalled rows, Pause, Resume and Stop, and the loop
> alerts.

### Requirement: A loop session's state is read from its check-ins

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_Manager_waits_for_requests, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.Usage_is_over_the_limit, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_Manager_that_only_waits_after_a_hold]
```

The system SHALL read a loop session as Listening when it checks in and nothing holds it, and as Holding until that check-in's heartbeat passes when work waits at a capacity limit.

#### Scenario: A Manager waits for requests

- **Given** a Manager whose wait call reached Backlog 40 seconds ago
- **When** the person opens the Sessions list
- **Then** its row in the Agents section reads Listening

#### Scenario: Usage is over the limit

- **Given** a Manager with a usage limit of 80% and three requests waiting
- **When** plan usage reads 84% at its check-in
- **Then** it reads Holding and names the usage limit

#### Scenario: A Manager that only waits after a hold

- **Given** a Manager with a 5-minute heartbeat that checked in Holding at noon
- **When** its wait call reaches Backlog at 12:06 and it sends no `check_in`
- **Then** it reads Listening

### Requirement: Backlog's own reading decides whether a loop holds

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#loop-sessions]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_reading_that_cannot_decide, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_reading_with_room]
```

The system SHALL decide whether a checked-in loop is Holding from its own capacity reading at the check-in, and from what the loop says only where that reading cannot decide.

#### Scenario: A reading that cannot decide

- **Given** a Manager whose CPU reads unavailable and whose other figures have room
- **When** it checks in saying it holds
- **Then** it reads Holding

#### Scenario: A reading with room

- **Given** a Manager whose four figures all read within its limits
- **When** it checks in saying it holds with requests waiting
- **Then** it reads Listening

### Requirement: A loop that goes quiet reads Stalled or Not running

```meta
type: requirement
related: [.devbook/domain/sessions/features.md#loop-sessions]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_hung_loop]
```

The system SHALL read a loop session as Stalled when its process is alive with no check-in past its heartbeat plus 10 minutes, and as Not running when it has no process or its session is archived.

#### Scenario: A hung loop

- **Given** a Manager with a 30-minute heartbeat whose session still has a process
- **When** 41 minutes pass with no check-in
- **Then** it reads Stalled

### Requirement: The check-in answer carries the person's wish and the work waiting

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.The_person_pauses_the_Manager, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.Own_limits, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.The_person_pauses_the_queue]
```

The system SHALL answer every `check_in` with the `pause`, `resume` or `stop` the person last set on the loop, and a dispatcher's with the work waiting for it and the room Backlog measured against the limits that check-in sent.

#### Scenario: The person pauses the Manager

- **Given** a Listening Manager
- **When** the person pauses it and it next checks in
- **Then** the answer carries `pause`
- **And** the Manager starts no request until an answer carries `resume`

#### Scenario: Own limits

- **Given** a Manager that checks in with a usage limit of 50%
- **When** plan usage reads 60%
- **Then** the answer says there is no room and names the usage limit

#### Scenario: The person pauses the queue

- **Given** a Manager at its usage limit
- **And** two session requests in a paused queue
- **When** it checks in
- **Then** the answer carries no session request waiting
- **And** the Manager reads Listening

### Requirement: Only a project manager says which work it takes

```meta
type: requirement
related: [.devbook/domain/sessions/domain.md#loop-check-in]
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.A_dispatcher_says_it_answers_no_questions]
```

The system SHALL refuse a `check_in` that says whether the loop answers questions or decides gates, unless a project manager makes it.

#### Scenario: A dispatcher says it answers no questions

- **Given** a Manager running as a dispatcher
- **When** it checks in as answering no questions
- **Then** the check-in is refused
- **And** no check-in is recorded

### Requirement: The app measures capacity for a loop

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.LoopToolsTests.Sessions_waiting_on_questions, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.PlanUsageCheckInTests.The_estimate_is_over_the_limit, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.PlanUsageCheckInTests.Claude_reports_no_percentage, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.PlanUsageCheckInTests.The_reset_has_passed]
```

The system SHALL measure CPU, free memory, the dispatched sessions working without the Waiting ones, and plan usage as the weekly all-models percentage Claude reports for the dispatcher's account until that percentage resets.

#### Scenario: Sessions waiting on questions

- **Given** a Manager with a limit of three sessions
- **And** three dispatched sessions all Waiting
- **When** it checks in with a request waiting
- **Then** the answer says there is room

#### Scenario: The estimate is over the limit

- **Given** a Manager with a usage limit of 80%
- **And** a weekly usage estimate of 163%
- **When** it checks in while Claude reports 14% for its account
- **Then** the answer reads plan usage as 14%
- **And** it says there is room

#### Scenario: Claude reports no percentage

- **Given** a Manager whose account has no percentage from Claude
- **When** it checks in with its other figures within their limits
- **Then** the answer reads plan usage as unavailable
- **And** it says there is room

#### Scenario: The reset has passed

- **Given** a Manager with a usage limit of 80%
- **And** a percentage from Claude of 95%, past its reset time
- **When** it checks in with its other figures within limits
- **Then** the answer reads plan usage as unavailable
- **And** it says there is room

### Requirement: A loop that stops raises one alert

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_Manager_stops_with_requests_waiting, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_Brain_tender_stops_with_nothing_waiting]
```

The system SHALL raise one Alert, with its Windows notification, when a loop turns Stalled, or Not running while work waits for it, and SHALL close it when the loop checks in again.

#### Scenario: The Manager stops with requests waiting

- **Given** a Manager with three session requests waiting
- **When** its session is archived
- **Then** one alert says the dispatcher stopped and how many requests wait

#### Scenario: The Brain tender stops with nothing waiting

- **Given** a Brain tender with no work waiting
- **When** its process ends
- **Then** it reads Not running and no alert is raised

### Requirement: Schedules and loop sessions leave with the Sessions area

```meta
type: requirement
tests: [integration:dotnet:Backlog.HostComposition.UnitTests.McpEndpointGateTests.The_flag_is_off, seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionAlertPublisherTests.The_flag_is_turned_on_again]
```

The system SHALL offer no Schedules page, Agents section, run report tool or `check_in` tool, and raise no schedule or loop alert, while the `sessions` flag is off.

#### Scenario: The flag is off

- **Given** the `sessions` flag is off
- **When** a scheduled run's hook reports its start
- **Then** the report tool is not on the MCP endpoint
- **And** nothing is recorded

#### Scenario: The flag is turned on again

- **Given** a schedule that reads Needs you, whose alert closed when the `sessions` flag was turned off
- **When** the person turns the flag on again
- **Then** one alert that the schedule needs the person is raised again

### Requirement: Cancel requests waits for no other Manager

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneAgentsTests.A_Manager_stopped_with_requests_waiting]
```

The system SHALL offer Cancel requests on a Not running Manager's detail only while no other Manager checks in, and SHALL ask before it cancels the waiting requests.

#### Scenario: A Manager stopped with requests waiting

- **Given** a Manager that reads Not running with two Requested requests
- **And** no other Manager checking in
- **When** the person presses Cancel requests and confirms
- **Then** both requests read Cancelled

## A filter bar over the list

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#a-filter-bar-over-the-list]
```

### Requirement: Every opening starts on the default view

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.Reopened_after_narrowing]
```

The system SHALL open the session list on Live, every other filter on its first option and Group by on When, whatever the reader chose before.

#### Scenario: Reopened after narrowing

- **Given** the reader left the list on All, one machine and Group by Repository
- **When** the reader closes the list and opens it again
- **Then** it shows Live, All machines and Group by When

## The detail of one session

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#the-detail-of-one-session]
```

### Requirement: A hidden pressed row hands the panel to the first row

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneDetailTests.The_filter_hides_the_pressed_row]
```

The system SHALL show the first row drawn in the detail panel when a filter hides the row the reader pressed.

#### Scenario: The filter hides the pressed row

- **Given** the reader pressed a finished session's row under All
- **When** the reader switches Show to Live
- **Then** the detail panel shows the first row Live draws

## Record a run as it happens

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#record-a-run-as-it-happens]
```

### Requirement: Asking to see the runs answers with what the window did

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.No_window_is_open]
```

The system SHALL answer a session's request to see the runs with whether the window showed the pane, found the area off or had no window open, and with no address.

#### Scenario: No window is open

- **Given** the app runs with no window open
- **When** a session asks to see the runs
- **Then** the answer says no window is open and carries no address

### Requirement: A run read back carries each stage's last output

```meta
type: requirement
tests: [integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_that_names_its_trace_is_read_back_with_that_text, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_updated_for_its_status_alone_keeps_its_text, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_that_reports_again_is_read_back_with_the_later_text, integration:dotnet:Backlog.Modules.Sessions.UnitTests.DeliverySurfaceLifecycleTests.A_stage_that_reported_nothing_reads_as_having_none, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SurfaceToolsTests.Get_run_carries_each_stage_output_under_the_key_output, seam:dotnet:Backlog.Modules.Sessions.UnitTests.Mcp.SurfaceToolsTests.List_runs_carries_each_stage_output_of_every_run]
```

The system SHALL answer a session that reads a run back, alone or in the list of its worktree's runs, with the last output each stage reported, as it was sent, and with none for a stage that reported none.

#### Scenario: A stage that names its trace is read back with that text

- **Given** a stage reported an output of several lines that names its trace
- **When** a session reads the run back
- **Then** the stage carries that text, uncut and with its line breaks

#### Scenario: A stage updated for its status alone keeps its text

- **Given** a stage reported an output
- **When** the stage is updated with a status and no output
- **Then** the stage is read back with the output it reported before

#### Scenario: A stage that reports again is read back with the later text

- **Given** a stage reported an output
- **When** the stage reports another output
- **Then** the stage is read back with the later output alone

#### Scenario: A stage that reported nothing reads as having none

- **Given** no update of a stage carried any text
- **When** a session reads the run back
- **Then** the stage reads as having no output

## A price table for runs without telemetry

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#a-price-table-for-runs-without-telemetry]
```

### Requirement: A malformed or repeated price row saves nothing

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.ModelPriceSettingsTests.A_rate_written_with_a_comma, seam:dotnet:Backlog.Modules.Sessions.UnitTests.ModelPriceSettingsTests.A_second_row_for_the_same_model]
```

The system SHALL refuse a model price row whose rate is not written with a decimal point, or whose model already has a row, and save nothing from it.

#### Scenario: A rate written with a comma

- **Given** the Model prices page with a row for one model
- **When** the person types a rate of 0,30
- **Then** the rate is refused, nothing is saved and the headline count does not move

#### Scenario: A second row for the same model

- **Given** the Model prices page with a row for one model
- **When** the person adds a second row naming that model
- **Then** the row is refused and nothing is saved

## Lesson cards

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#lesson-cards]
```

### Requirement: A lesson card changes no configuration

```meta
type: requirement
tests: [seam:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryEconomicsPageTests.The_person_presses_a_card_s_button]
```

The system SHALL change no configuration overlay from a lesson card, offering the change only as a request the person copies into a session.

#### Scenario: The person presses a card's button

- **Given** a lesson card that points to a cheaper configuration for Implement
- **When** the person presses its button
- **Then** the request is on the clipboard and the overlay is unchanged

## From a task's side panel

```meta
type: requirements
related: [.devbook/domain/sessions/features.md#from-a-tasks-side-panel]
```

### Requirement: A pull request linked by reference is recorded only once GitHub answers for it

```meta
type: requirement
tests: [seam:dotnet:Backlog.Desktop.UI.UnitTests.LinkPullRequestByReferenceTests.A_number_GitHub_does_not_know_is_refused_and_nothing_is_recorded, seam:dotnet:Backlog.Desktop.UI.UnitTests.LinkPullRequestByReferenceTests.A_pull_request_in_a_repository_not_registered_is_refused_under_the_field]
```

The system SHALL record a pull request linked by number or link only when GitHub answers for it in a repository registered in Settings, and otherwise record nothing and say why under the field.

#### Scenario: A number GitHub does not know is refused and nothing is recorded

- **Given** a task in a registered repository
- **When** the person links a pull request number GitHub does not know
- **Then** the field says so and nothing is recorded on the entry

#### Scenario: A pull request in a repository not registered is refused under the field

- **Given** a task
- **And** a link to a pull request in a repository not registered in Settings
- **When** the person links it
- **Then** the link is refused under the field and nothing is recorded
