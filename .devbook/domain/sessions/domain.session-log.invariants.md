# Invariants

```meta
type: invariants
```

What the Session Log on [`domain.session-log.md`](domain.session-log.md) enforces. Each rule names where it is enforced and the unit test that proves it.

## Session Log

```meta
type: invariants
related: [.devbook/domain/sessions/domain.session-log.md#session-log]
```

> The rules the Session Log holds every reading and every record to, including those of the delivery runs and session rows it owns. No domain type holds the log. The readers in the sessions infrastructure, and for a replicated record the Sync module and the sync infrastructure, keep these rules, so `Enforced at:` names them.

### Invariant: A session appears once

```meta
type: invariant
rule: sessions.session-log.a-session-appears-once
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_local_reading_wins_over_the_record_of_the_same_session, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.One_session_filed_under_two_folders_is_one_row_not_two, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.Two_live_files_claiming_one_session_are_one_row, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_session_that_is_both_live_and_transcribed_is_listed_once_as_live, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.CompositeAgentSessionSourceTests.A_local_reading_wins_over_the_record_of_the_same_session]
```

A session appears once in the log, however many records the environment holds for it.
An agent may leave one record per process and another per transcript, or file one transcript under two working folders when the session moved between them. The session went somewhere, it did not become two.

Enforced at: `CompositeAgentSessionSource.ASessionAppearsOnce` (`sessions.session-log.a-session-appears-once`), in `CompositeAgentSessionSource.GetSessionsAsync()`; also held at `ClaudeTranscripts.Newest()`, `ClaudeSessionReader` (one live row per session id), `CompositeAgentSessionSource.GetSessionsAsync()`

### Invariant: The latest record describes the session

```meta
type: invariant
rule: sessions.session-log.the-latest-record-describes-the-session
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.Two_live_files_claiming_one_session_are_one_row, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_live_session_with_two_transcripts_is_still_one_row]
```

Within one reading, when several records describe one session, the one the agent wrote most recently describes it, because it is the one the agent went on writing.

Enforced at: `ClaudeSessionReader.TheLatestRecordDescribesTheSession` (`sessions.session-log.the-latest-record-describes-the-session`), in `ClaudeSessionReader` (the most recently active live file); also held at `ClaudeTranscripts.Newest()`, `ClaudeSessionReader` (the most recently active live file)

### Invariant: Duplicates collapse before counting

```meta
type: invariant
rule: sessions.session-log.duplicates-collapse-before-counting
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.The_dropped_record_leaves_the_count, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_duplicate_transcript_does_not_take_up_a_place_under_the_cap]
```

Records of one session collapse before anything is counted or capped, so the number a reading reports is of sessions, never of files.

Enforced at: `CompositeAgentSessionSource.DuplicatesCollapseBeforeCounting` (`sessions.session-log.duplicates-collapse-before-counting`), in `CompositeAgentSessionSource.GetSessionsAsync()`; also held at `ClaudeTranscripts.Newest()`, `CompositeAgentSessionSource.GetSessionsAsync()`

### Invariant: State is derived, never carried

```meta
type: invariant
rule: sessions.session-log.state-is-derived-never-carried
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_record_answers_as_a_finished_session, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Sync.ReplicatedAgentSessionSourceTests.State_is_derived_from_the_timestamp_and_goes_stale_on_its_own, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_live_file_that_has_gone_quiet_is_stalled]
```

A session's `Session State` is worked out from the evidence on every reading, and is never stored or sent.

Enforced at: `RecordedAgentSessionSource.StateIsDerivedNeverCarried` (`sessions.session-log.state-is-derived-never-carried`), in `RecordedAgentSessionSource`; also held at `AgentSessionStates.Of()`, `SessionRecordMapping` (no state on the wire), `RecordedAgentSessionSource`

### Invariant: Live states need evidence of life

```meta
type: invariant
rule: sessions.session-log.live-states-need-evidence-of-life
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.An_old_copilot_descriptor_is_finished, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_transcript_becomes_a_finished_session_with_the_folder_it_states, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_copilot_session_updated_moments_ago_is_running, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.An_open_session_keeps_the_state_its_liveness_evidence_gives_it]
```

A session reads Running or Stalled only on evidence that it is live, recent activity counting as that evidence, and reads Finished without it.

Enforced at: `CopilotSessionReader.LiveStatesNeedEvidenceOfLife` (`sessions.session-log.live-states-need-evidence-of-life`), in `CopilotSessionReader`; also held at `ClaudeSessionReader`, `CopilotSessionReader`, `SessionRecordMapping` (silence past `StaleAfter` reads Finished, never Stalled)

### Invariant: There is no Failed state

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionLogInvariantTests.A_session_state_is_running_stalled_finished_or_waiting_and_never_failed
```

`Session State` has no Failed value, because a record that stops says nothing about why.

Enforced at: structure — `AgentSessionState` (Running, Stalled, Finished, and Waiting, which the question relay gives a live session)

### Invariant: An open Waiting Question makes a live session Waiting

```meta
type: invariant
rule: sessions.session-log.an-open-waiting-question-makes-a-live-session-waiting
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_running_session_holding_an_open_question_reads_waiting, unit:dotnet:Backlog.Modules.Sessions.UnitTests.WaitingQuestionsTests.An_open_waiting_question_makes_a_live_session_waiting, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.An_open_question_makes_a_live_session_waiting, unit:dotnet:Backlog.Modules.Sessions.UnitTests.QuestionRelayTests.A_finished_idle_session_keeps_its_question_open]
```

A session that would read Running or Stalled reads Waiting while it holds a Waiting Question in InSession or Notified, and a Finished session never reads Waiting.
The relay registers every question a session asks, so the waiting state is derived from that record rather than claimed (local ADR 0094 §8).

Enforced at: `WaitingQuestions.AnOpenWaitingQuestionMakesALiveSessionWaiting` (`sessions.session-log.an-open-waiting-question-makes-a-live-session-waiting`), in `WaitingQuestions.StateWith()`; also held at `WaitingQuestions.StateWith()`, `WaitingSessionSource` (the session list reads the relay last)

### Invariant: The log never fills a gap

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_copilot_session_has_no_turn_count, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_live_session_with_no_transcript_yet_has_no_turn_count_or_branch, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Mcp.SessionToolsTests.A_recorded_repository_and_a_resolved_one_stay_apart]
```

A fact the agent did not record is absent from the log, never inferred.
A repository guessed from a folder path looks exactly like a recorded one, and is wrong.

Enforced at: structure — each reader, with no single point: `CopilotSessionReader` and `ClaudeSessionReader` leave an unrecorded turn count or branch empty, and `SessionTools` keeps a resolved repository beside the recorded one

### Invariant: The log says how complete it is

```meta
type: invariant
rule: sessions.session-log.the-log-says-how-complete-it-is
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_capped_list_stays_capped, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Mcp.SessionToolsTests.A_capped_list_carries_what_it_dropped_and_what_it_could_not_read, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.Only_the_most_recent_claude_sessions_are_read_and_the_rest_are_counted, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_list_that_fits_is_not_reported_as_capped, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_capped_subtitle_names_the_older_open_sessions_apart]
```

A reading that describes fewer sessions than exist says how many exist.
It also says how many of the sessions it lists are open ones older than the newest session the limit dropped, so "the most recent" stays true of the rest.

Enforced at: `AgentSessionCatalog.TheLogSaysHowCompleteItIs` (`sessions.session-log.the-log-says-how-complete-it-is`), in `AgentSessionCatalog.Capped`; also held at `AgentSessionCatalog` (`Discovered`, `Capped`, `OpenBeyondCap`)

### Invariant: Completeness ignores the view

```meta
type: invariant
rule: sessions.session-log.completeness-ignores-the-view
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_filtered_list_still_reports_the_catalogs_own_truncation, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Mcp.SessionToolsTests.A_filtered_list_still_reports_the_catalog_s_own_truncation, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_capped_list_names_both_numbers]
```

The log's completeness counts only what the reading dropped, never the rows the reader's `Session View` removes.
One number for both would have the log confess to a shortfall the reader asked for.

Enforced at: `SessionTools.CompletenessIgnoresTheView` (`sessions.session-log.completeness-ignores-the-view`), in `SessionTools.ListSessionsAsync()`; also held at `AgentSessionCatalog`, whose rows `AgentSessionViews.Of()` narrows only after it has answered

### Invariant: A session is identified by agent and session id together

```meta
type: invariant
rule: sessions.session-log.a-session-is-identified-by-agent-and-session-id
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.Two_agents_with_one_session_id_are_two_records, unit:dotnet:Backlog.Modules.Sync.UnitTests.InMemorySessionReplicaTests.Two_agents_reporting_one_session_id_keep_two_records, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.FileSystem.AgentSessionRecordStoreTests.Two_agents_with_one_session_id_are_two_records, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.Activity_is_matched_on_the_agent_and_the_id_together]
```

A session is identified by its agent and its session id together, never by the session id alone.
Two agents may issue the same string, and a log keyed on the id alone would silently merge two unrelated sessions.

Enforced at: `AgentSessionRecordStore.ASessionIsIdentifiedByAgentAndSessionId` (`sessions.session-log.a-session-is-identified-by-agent-and-session-id`), in `AgentSessionRecordStore`, which keys the local record; also held at `SessionRecordKey.For()` (`{machine}:{agent}:{session}`), which `InMemorySessionReplica` and `CosmosSessionReplica` key on; `AgentSessionRecordStore`, which keys the local record the same way

### Invariant: Only the gathering environment writes a session record

```meta
type: invariant
rule: sessions.session-log.only-the-gathering-environment-writes-a-session-record
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_replicated_session_is_never_listed, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Sync.SessionReplicationTests.A_replicated_session_is_never_listed, unit:dotnet:Backlog.Modules.Sync.UnitTests.InMemorySessionReplicaTests.An_appended_record_is_stamped_with_the_scopes_machine, unit:dotnet:Backlog.Modules.Sync.UnitTests.InMemorySessionReplicaTests.Two_machines_reporting_one_session_id_keep_two_records, unit:dotnet:Backlog.Modules.Sync.UnitTests.InMemorySessionReplicaTests.Re_appending_a_session_replaces_that_machines_record, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.The_pushed_body_names_no_machine_id, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.A_replicated_session_is_never_pushed]
```

A session record is written only by the environment that gathered it, and a record that arrived through sync is never pushed again.
A second push of the same session replaces that environment's own record and reaches no other. An environment that re-published another's records would attach somebody else's work to itself.

Enforced at: `SessionReplication.OnlyTheGatheringEnvironmentWritesASessionRecord` (`sessions.session-log.only-the-gathering-environment-writes-a-session-record`), in `SessionReplication.IsOwn()`, so `SessionReplication.ListChangedSinceAsync()` lists for the push only sessions of local or recorded origin; also held at `SessionRecordKey.For()`, which leads the key with the machine id; `PushSessionsCommandHandler`, which takes the machine from the sender's token because the record carries none

### Invariant: Only the published fields travel

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.The_pushed_body_carries_exactly_the_whitelisted_fields, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.The_pushed_body_carries_no_working_folder, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.A_session_with_human_turns_travels_with_their_instants_only]
```

A replicated session record carries exactly the fields in [the published list](domain.session-log.md#session-log) and nothing else, so no prompt, tool output or file content ever leaves the machine.
That is the whole reason a record may leave the machine at all (local ADR 0087).

Enforced at: structure — the `SessionRecord` wire contract, which only `SessionRecordMapping.ToRecord()` builds

### Invariant: The desktop record's facts never travel

```meta
type: invariant
rule: sessions.session-log.the-desktop-records-facts-never-travel
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.Only_a_local_answer_carries_the_desktop_record, unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.The_desktop_record_facts_never_change_the_pushed_record, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Sync.SessionRecordMappingTests.The_sidebar_title_never_reaches_the_mapped_record, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.FileSystem.AgentSessionRecordStoreTests.A_record_keeps_no_desktop_record_facts, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.CompositeAgentSessionSourceTests.Only_a_local_answer_carries_the_desktop_record]
```

A session's archived flag, scheduled task and sidebar title never leave the machine, are never kept on its session record, and are never carried by a Recorded or Replicated answer.
They describe this machine's Claude desktop app, which no other machine and no later reading can ask.

Enforced at: `CompositeAgentSessionSource.TheDesktopRecordsFactsNeverTravel` (`sessions.session-log.the-desktop-records-facts-never-travel`), in `CompositeAgentSessionSource.LocalFactsOnly()`; also held at `SessionRecordMapping.ToRecord()` (no field for any of them; the record's title is the session's own), `AgentSessionRecordStore`, `CompositeAgentSessionSource.LocalFactsOnly()`

### Invariant: A session row is called what the desktop app calls it

```meta
type: invariant
rule: sessions.session-log.a-session-row-is-called-what-the-desktop-app-calls-it
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_session_row_takes_the_sidebar_title_over_the_display_title, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_session_the_desktop_app_names_is_called_by_its_sidebar_name, unit:dotnet:Backlog.Modules.Insights.Adapters.UnitTests.FileSystem.AgentSessionAssistantSessionSourceTests.A_session_the_desktop_app_names_arrives_under_its_sidebar_name, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.ClaudeDesktopSessionReaderTests.The_sidebar_title_is_read_from_the_records_top_level, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_session_with_no_desktop_record_is_neither_archived_nor_open]
```

A session row's title is the session's sidebar title where its desktop record names one, and the session's own display title otherwise.
The session's display title is not changed by it.
Insights' longest sessions name a session the same way; every other surface, the MCP server's included, names it by its display title.

Enforced at: `SessionRow.ASessionRowIsCalledWhatTheDesktopAppCallsIt` (`sessions.session-log.a-session-row-is-called-what-the-desktop-app-calls-it`), in `SessionRow.Title`; also held at `SessionRow.Title`, `AgentSessionAssistantSessionSource` (the longest sessions), `ClaudeDesktopSessionReader` (a blank or absent `title` reads null), `ClaudeSessionReader.Stamped()`

### Invariant: A row shows its title less its prefix

```meta
type: invariant
rule: sessions.session-log.a-row-shows-its-title-less-its-prefix
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_prefixed_title_is_shown_without_its_prefix_and_kept_whole_as_raw, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionsPaneTests.A_session_the_desktop_app_names_is_called_by_its_sidebar_name, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_standing_prefix_is_the_purpose_and_leaves_the_title, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.Anything_else_is_other_and_shown_whole]
```

A row on the session list shows its title less the prefix the `Session Title Reading` recognised, and shows that prefix as a purpose badge.
The row's tooltip, its detail panel and every other surface keep the whole title, so the title the desktop app calls a session is never lost.
A title with no prefix it recognises is shown whole.

Enforced at: `SessionTitles.ARowShowsItsTitleLessItsPrefix` (`sessions.session-log.a-row-shows-its-title-less-its-prefix`), in `SessionTitles.Read()`; also held at `SessionTitles.Read()` (`Shown` and `Raw`), `SessionsPane.RowButton()` (the shown title, with `SessionRow.Title` as its tooltip)

### Invariant: A scheduled row is Scheduled whatever its title says

```meta
type: invariant
rule: sessions.session-log.a-scheduled-row-is-scheduled-whatever-its-title-says
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_scheduled_tasks_run_reads_scheduled_though_its_title_has_a_prefix, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_scheduled_task_run_is_scheduled_whatever_its_title_says, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_schedule_row_is_scheduled]
```

A row whose session is a desktop scheduled task's run, and a schedule's row, read as Scheduled before their title is read.
So a routine is never standing and never part of a plan.

Enforced at: `SessionTitles.AScheduledRowIsScheduledWhateverItsTitleSays` (`sessions.session-log.a-scheduled-row-is-scheduled-whatever-its-title-says`), in `SessionTitles.Of()`

### Invariant: Plan tags match ignoring case and the leading plus

```meta
type: invariant
rule: sessions.session-log.plan-tags-match-ignoring-case-and-the-leading-plus
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.Two_spellings_of_one_plan_tag_name_one_plan, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.Tags_compare_case_blind_with_the_plus_lifted, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionTitlesTests.A_plan_narrows_to_its_rows_case_blind_and_none_is_the_same_list]
```

Two plan tags name one plan when they match ignoring case, with one leading `+` lifted from either.
An entry's title writes the bare tag and a plan run's keeps the `+`, and both belong to one plan.

Enforced at: `SessionTitles.PlanTagsMatchIgnoringCaseAndTheLeadingPlus` (`sessions.session-log.plan-tags-match-ignoring-case-and-the-leading-plus`), in `SessionTitles.SameTag()`; also held at `SessionTitles.SameTag()`, `SessionPlans.On()`, `AgentSessionGroups.Of()` (the Plan grouping keys on `plan/` and the bare tag lower-cased)

### Invariant: A session record is added to and never taken from

```meta
type: invariant
rule: sessions.session-log.a-session-record-is-added-to-and-never-taken-from
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_reading_that_knows_less_takes_nothing_from_the_record, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.SessionRecordsTests.A_reading_that_knows_less_takes_nothing_from_the_record, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.SessionRecordsTests.Activity_is_kept_before_the_reading_and_hits_are_a_union, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.SessionRecordsTests.Human_turns_are_a_union, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.SessionRecordsTests.A_reading_without_activity_keeps_the_records, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.FileSystem.AgentSessionRecordStoreTests.A_second_reading_amends_the_record, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.FileSystem.AgentSessionRecordStoreTests.An_unreadable_record_is_never_overwritten]
```

A reading amends a session record and takes nothing from it: a value it lacks keeps the recorded one, activity before its first instant stays, and limit hits and human turns are a union.
The record has to answer once the transcript is gone. A reading that knows less than the record would otherwise erase what only the record still holds.

Enforced at: `AgentSessionRecords.ASessionRecordIsAddedToAndNeverTakenFrom` (`sessions.session-log.a-session-record-is-added-to-and-never-taken-from`), in `AgentSessionRecords.Amend()`; also held at `AgentSessionRecords.Amend()`; `AgentSessionRecordStore`, which never overwrites a record it cannot read

### Invariant: A resolved repository sits beside the recorded one

```meta
type: invariant
rule: sessions.session-log.a-resolved-repository-sits-beside-the-recorded-one
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_session_under_a_registered_clone_carries_the_resolved_repository, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_session_under_a_registered_clone_carries_the_resolved_repository_beside_the_recorded_one, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_session_outside_every_registered_clone_is_placed_nowhere, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Mcp.SessionToolsTests.A_recorded_repository_and_a_resolved_one_stay_apart]
```

The repository this product places a session in is held beside the repository the agent recorded, never written in its place, and is absent where no registered clone contains the session's folder.
"The agent said" and "this product placed" fail differently, and a surface has to be able to tell them apart.

Enforced at: `LocalAgentSessionSource.AResolvedRepositorySitsBesideTheRecordedOne` (`sessions.session-log.a-resolved-repository-sits-beside-the-recorded-one`), in `LocalAgentSessionSource`, which stamps the separate property after the reader has built the session; also held at `AgentSession.ResolvedRepository`, a separate property the source stamps after the reader has built the session

### Invariant: A session always has a last activity

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionLogInvariantTests.A_session_always_carries_its_last_activity_while_its_start_may_be_unknown
```

Every session carries the instant of its last activity, while its start may be unknown.
Some evidence is only a file with a timestamp on it, and that timestamp is what `Liveness Assessment` reads.

Enforced at: structure — `AgentSession` (`LastActivityAt` is required, `StartedAt` is optional)

### Invariant: A reading since a horizon is never capped by the session limit

```meta
type: invariant
rule: sessions.session-log.a-reading-since-a-horizon-is-never-capped
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_reading_since_a_horizon_is_every_claude_session_inside_it, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_reading_since_a_horizon_is_every_claude_session_inside_it_and_not_the_newest_hundred, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_reading_since_a_horizon_is_every_copilot_session_inside_it_and_not_the_newest_hundred]
```

A reading since a horizon describes every session active at or after it, however many there are.
A count taken over the newest sessions per agent would read the limit back as a total.

Enforced at: `AgentSessionQuery.AReadingSinceAHorizonIsNeverCapped` (`sessions.session-log.a-reading-since-a-horizon-is-never-capped`), in `AgentSessionQuery.CapOf()`, which the readers ask for their cap; also held at `AgentSessionQuery.Since()`, which the readers answer uncapped

### Invariant: An open session is never dropped by the session limit

```meta
type: invariant
rule: sessions.session-log.an-open-session-is-never-dropped-by-the-session-limit
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.An_open_session_beyond_the_cap_is_still_listed, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.An_open_session_beyond_the_cap_is_still_listed_and_an_archived_one_is_not, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_timestamps_reading_lists_the_same_sessions_open_ones_included, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.The_catalog_counts_the_open_sessions_listed_only_because_they_are_open, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.CompositeAgentSessionSourceTests.The_open_sessions_past_the_cap_are_still_counted_after_the_merge]
```

A list reading describes every Claude session the desktop app holds open, however far down the newest sessions it sits.
Open sessions are read beside the limit rather than inside it, so the newest sessions the limit keeps are the same with or without them.

Enforced at: `ClaudeSessionReader.AnOpenSessionIsNeverDroppedByTheSessionLimit` (`sessions.session-log.an-open-session-is-never-dropped-by-the-session-limit`), in `ClaudeSessionReader.ReadAsync()`

### Invariant: Unknown is never open

```meta
type: invariant
rule: sessions.session-log.unknown-is-never-open
tests: [unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.Rules.SessionsRuleProofs.A_record_without_the_flag_reads_null_not_false, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.ClaudeDesktopSessionReaderTests.A_record_without_the_flag_reads_null_not_false, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.AgentSessionSourceTests.A_session_with_no_desktop_record_is_neither_archived_nor_open, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.CompositeAgentSessionSourceTests.Only_a_local_answer_carries_the_desktop_record, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.The_open_view_never_keeps_an_archived_unknown_or_run_only_row]
```

A session's archived flag is read from its desktop record and never derived from its state, and a session with no desktop record, or a record that states no flag, has none.
A session with no flag is never open.

Enforced at: `ClaudeDesktopSessionReader.UnknownIsNeverOpen` (`sessions.session-log.unknown-is-never-open`), in `ClaudeDesktopSessionReader` (an absent `isArchived` reads null); also held at `ClaudeDesktopSessionReader` (an absent `isArchived` reads null), `ClaudeSessionReader.Stamped()`, `CompositeAgentSessionSource.LocalFactsOnly()`

### Invariant: A human turn is kept as its instant alone

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Sync.Adapters.UnitTests.SessionSyncSessionTests.A_session_with_human_turns_travels_with_their_instants_only
```

A session keeps only the instant of each human turn, never what the person typed.

Enforced at: structure — `AgentSessionActivity.HumanTurns`, a list of instants that the session record and the wire carry as they are; `ActivityEvent`, which carries whether a line was a human turn and nothing of its text

### Invariant: A run's status is the word its file wrote

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.DeliveryRunReaderTests.A_run_s_status_is_read_verbatim_however_unusual_the_word
```

A delivery run's status is the status word its file states, kept verbatim and never mapped onto a smaller set.
The dashboards wrote seven spellings across two generations, and a mapping would decide what a writer meant rather than report what it wrote.

Enforced at: structure — `DeliveryRun.Status`, a string the `DeliveryRunReader` fills from the file

### Invariant: A run that names no trigger was attended

```meta
type: invariant
rule: sessions.session-log.a-run-that-names-no-trigger-was-attended
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_run_that_names_no_trigger_is_not_scheduled, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.DeliverySurfaceLifecycleTests.A_run_that_says_nothing_about_its_start_reads_as_attended_and_writes_no_field]
```

A delivery run counts as fired by a schedule only when its trigger says `scheduled`; a run that names no trigger reads as attended.

Enforced at: `DeliveryRun.ARunThatNamesNoTriggerWasAttended` (`sessions.session-log.a-run-that-names-no-trigger-was-attended`), in `DeliveryRun.Scheduled`

### Invariant: Two surfaces' reports of one run are one run

```meta
type: invariant
rule: sessions.session-log.two-surfaces-reports-of-one-run-are-one-run
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.Two_dashboards_files_of_one_run_merge_into_one, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.Two_surfaces_reports_of_one_run_are_one_run, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.Two_files_from_one_surface_are_two_runs, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.A_different_skill_is_a_different_run, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.A_different_worktree_is_a_different_run_and_letter_case_is_not_a_difference, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.Different_folders_pair_only_on_a_shared_session, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.Starts_further_apart_than_the_window_are_two_runs, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.An_undated_start_never_pairs, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.Session_ids_must_agree_and_none_on_either_side_is_agreement, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.A_partner_that_never_arrived_does_not_take_the_next_runs_file, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.DeliveryRunReaderTests.One_run_reported_to_two_surfaces_is_read_as_one]
```

Two dashboards' files are one delivery run when they name one skill, start within five minutes, and agree on the session: one worktree key with compatible session ids, or two folders naming one session id.
A pair that names different sessions stays two runs.

Enforced at: `DeliveryRunMerging.TwoSurfacesReportsOfOneRunAreOneRun` (`sessions.session-log.two-surfaces-reports-of-one-run-are-one-run`), in `DeliveryRunMerging.Merge()`

### Invariant: The preferred surface's file is a merged run's record

```meta
type: invariant
rule: sessions.session-log.the-preferred-surfaces-file-is-a-merged-runs-record
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.The_dashboards_file_is_the_record_though_backlog_sorts_first_by_name, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.The_dashboard_is_the_record_and_the_backlog_fills_only_its_gaps, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.The_orch_dashboard_outranks_the_backlog_and_a_dashboard_nobody_listed_ranks_last]
```

A merged run's id, status word, stages and measured figures come from the first reporter among `delivery-surface-dashboard`, `orch-dashboard` and `backlog`; the others only fill its blanks and add references it did not name.
One measurement is shown rather than the sum of two that overlap.

Enforced at: `DeliveryRunMerging.ThePreferredSurfacesFileIsAMergedRunsRecord` (`sessions.session-log.the-preferred-surfaces-file-is-a-merged-runs-record`), in `DeliveryRunMerging.Merge()`

### Invariant: A merged run stays in the worktree the flow named

```meta
type: invariant
rule: sessions.session-log.a-merged-run-stays-in-the-worktree-the-flow-named
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_merged_run_keeps_the_backlog_files_folder, unit:dotnet:Backlog.Modules.Sessions.UnitTests.DeliveryRunMergingTests.A_dashboard_copy_filed_under_the_main_checkout_folds_into_the_worktrees_run, unit:dotnet:Backlog.Modules.Sessions.Adapters.UnitTests.DeliverySurfaceLifecycleTests.A_run_the_dashboard_filed_under_the_main_checkout_is_still_this_worktrees_and_answers_to_its_own_id]
```

A merged run keeps the folder of its `backlog` file, whichever file is its record.
The dashboard server files under the main checkout, and only the `backlog` surface files under the worktree the flow named.

Enforced at: `DeliveryRunMerging.AMergedRunStaysInTheWorktreeTheFlowNamed` (`sessions.session-log.a-merged-run-stays-in-the-worktree-the-flow-named`), in `DeliveryRunMerging.Merge()`

### Invariant: A run-only row speaks with its run's facts

```meta
type: invariant
rule: sessions.session-log.a-run-only-row-speaks-with-its-runs-facts
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_run_only_row_is_titled_by_its_worktree, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_run_only_row_speaks_with_the_runs_own_facts, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.Scheduled_runs_with_no_session_are_one_row_per_schedule_and_repository]
```

A row with no session is titled by the schedule that fired its runs or else its run's worktree, dated by the run, and placed on the environment that read the run file.

Enforced at: `SessionRow.ARunOnlyRowSpeaksWithItsRunsFacts` (`sessions.session-log.a-run-only-row-speaks-with-its-runs-facts`), in `SessionRow.Title`; also held at `SessionRow` (`Title`, `StartedAt`, `LastActivityAt`, `EnvironmentId`)

### Invariant: A run-only row is Finished

```meta
type: invariant
rule: sessions.session-log.a-run-only-row-is-finished
tests: [unit:dotnet:Backlog.Modules.Sessions.UnitTests.Rules.SessionLogRuleProofs.A_run_only_row_reads_finished, unit:dotnet:Backlog.Modules.Sessions.UnitTests.SessionRowsTests.A_run_only_row_speaks_with_the_runs_own_facts, unit:dotnet:Backlog.Modules.Sessions.UnitTests.AgentSessionViewTests.The_live_view_never_keeps_a_finished_session]
```

A row with no session reads Finished, so the live view never keeps one.
There is no liveness evidence for it: a session still running would be in the reading, and the run would have joined it.

Enforced at: `SessionRow.ARunOnlyRowIsFinished` (`sessions.session-log.a-run-only-row-is-finished`), in `SessionRow.State`
