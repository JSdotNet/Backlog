using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.UnitTests.FileSystem;
using Backlog.Modules.Sessions.UnitTests.Mcp;
using Backlog.Modules.Sessions.UnitTests.Storage;
using Backlog.Modules.Sessions.UnitTests.Sync;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

/// <summary>
/// One proving test per Sessions invariant a rule in the Sessions adapters, or a Sessions
/// Abstractions type these suites cover, enforces
/// (<c>.devbook/domain/sessions/domain.invariants.md</c>, local ADR 0079). Each runs with its
/// rule on and again knocked out, and passes only when the knockout turns it red.
/// <para>
/// Each proof is a test the chapter already names, run on a fresh instance of its own class:
/// those tests build the fixture folders, clocks and stubs a rule needs, so the proof is that
/// the very test the chapter lists goes red without the rule, rather than a second copy of it
/// that could drift. None of these types is an aggregate; each rule sits on the type its
/// <c>Enforced at:</c> line names.
/// </para>
/// </summary>
public sealed class SessionsAdapterRuleProofs
{
    // --- Session Log: the reading ---------------------------------------------

    [ProofFact("sessions.session-log.a-session-appears-once")]
    public Task A_local_reading_wins_over_the_record_of_the_same_session() =>
        Run<CompositeAgentSessionSourceTests>(test => test.A_local_reading_wins_over_the_record_of_the_same_session());

    [ProofFact("sessions.session-log.duplicates-collapse-before-counting")]
    public Task The_dropped_record_leaves_the_count() =>
        Run<CompositeAgentSessionSourceTests>(test => test.A_local_reading_wins_over_the_record_of_the_same_session());

    [ProofFact("sessions.session-log.the-desktop-records-facts-never-travel")]
    public Task Only_a_local_answer_carries_the_desktop_record() =>
        Run<CompositeAgentSessionSourceTests>(test => test.Only_a_local_answer_carries_the_desktop_record());

    [ProofFact("sessions.session-log.the-latest-record-describes-the-session")]
    public Task Two_live_files_claiming_one_session_are_one_row() =>
        Run<AgentSessionSourceTests>(test => test.Two_live_files_claiming_one_session_are_one_row());

    [ProofFact("sessions.session-log.an-open-session-is-never-dropped-by-the-session-limit")]
    public Task An_open_session_beyond_the_cap_is_still_listed() =>
        Run<AgentSessionSourceTests>(test => test.An_open_session_beyond_the_cap_is_still_listed_and_an_archived_one_is_not());

    [ProofFact("sessions.session-log.live-states-need-evidence-of-life")]
    public Task An_old_copilot_descriptor_is_finished() =>
        Run<AgentSessionSourceTests>(test => test.A_copilot_descriptor_becomes_a_session_with_its_repository_and_branch());

    [ProofFact("sessions.session-log.a-resolved-repository-sits-beside-the-recorded-one")]
    public Task A_session_under_a_registered_clone_carries_the_resolved_repository() =>
        Run<AgentSessionSourceTests>(test => test.A_session_under_a_registered_clone_carries_the_resolved_repository_beside_the_recorded_one());

    [ProofFact("sessions.session-log.a-reading-since-a-horizon-is-never-capped")]
    public Task A_reading_since_a_horizon_is_every_claude_session_inside_it() =>
        Run<AgentSessionSourceTests>(test => test.A_reading_since_a_horizon_is_every_claude_session_inside_it_and_not_the_newest_hundred());

    [ProofFact("sessions.session-log.unknown-is-never-open")]
    public Task A_record_without_the_flag_reads_null_not_false() =>
        Run<ClaudeDesktopSessionReaderTests>(test => test.A_record_without_the_flag_reads_null_not_false());

    [ProofFact("sessions.session-log.the-log-says-how-complete-it-is")]
    public Task A_capped_list_stays_capped() =>
        Run<CompositeAgentSessionSourceTests>(test => test.Discovered_is_the_sum_so_a_capped_list_stays_capped());

    [ProofFact("sessions.session-log.completeness-ignores-the-view")]
    public Task A_filtered_list_still_reports_the_catalogs_own_truncation() =>
        Run<SessionToolsTests>(test => test.A_filtered_list_still_reports_the_catalog_s_own_truncation());

    // --- Session Log: the record ----------------------------------------------

    [ProofFact("sessions.session-log.state-is-derived-never-carried")]
    public Task A_record_answers_as_a_finished_session() =>
        Run<SessionRecordsTests>(test => test.A_record_answers_as_a_finished_session_and_clipped_activity());

    [ProofFact("sessions.session-log.a-session-record-is-added-to-and-never-taken-from")]
    public void A_reading_that_knows_less_takes_nothing_from_the_record() =>
        Run<SessionRecordsTests>(test => test.A_reading_that_knows_less_takes_nothing_from_the_record());

    [ProofFact("sessions.session-log.a-session-is-identified-by-agent-and-session-id")]
    public void Two_agents_with_one_session_id_are_two_records() =>
        Run<AgentSessionRecordStoreTests>(test => test.Two_agents_with_one_session_id_are_two_records());

    // --- Delivery Run Recording -----------------------------------------------

    [ProofFact("sessions.delivery-run-recording.starting-a-run-under-way-reattaches")]
    public Task Starting_again_for_the_same_skill_reattaches() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.Starting_again_for_the_same_skill_reattaches_rather_than_forking_the_run());

    [ProofFact("sessions.delivery-run-recording.a-picked-up-run-adds-its-session")]
    public Task A_run_records_every_session_that_drove_it() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_run_records_every_session_that_drove_it());

    [ProofFact("sessions.delivery-run-recording.a-stage-outside-the-list-is-refused")]
    public Task A_stage_index_outside_the_list_is_refused() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_stage_index_outside_the_list_is_refused_rather_than_ignored());

    [ProofFact("sessions.delivery-run-recording.an-unknown-trigger-is-refused")]
    public Task A_trigger_the_contract_does_not_name_is_refused() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_trigger_the_contract_does_not_name_is_refused());

    [ProofFact("sessions.delivery-run-recording.what-started-a-run-is-never-rewritten")]
    public Task A_reattach_never_rewrites_what_started_the_run() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_reattach_fills_in_what_started_the_run_and_never_rewrites_it());

    [ProofFact("sessions.delivery-run-recording.an-unknown-stage-status-is-refused")]
    public Task A_stage_status_the_vocabulary_does_not_have_is_refused() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_stage_status_the_vocabulary_does_not_have_is_refused());

    [ProofFact("sessions.delivery-run-recording.one-status-vocabulary")]
    public Task A_status_the_vocabulary_does_not_have_is_refused() =>
        Run<DeliverySurfaceLifecycleTests>(test => test.A_status_the_vocabulary_does_not_have_is_refused());

    // --- Stage Resolution -----------------------------------------------------

    [ProofFact("sessions.stage-resolution.a-pending-stage-and-the-gate-are-never-compared")]
    public void A_pending_stage_and_the_gate_are_never_compared() =>
        Run<DeliveryRunStageResolutionTests>(test => test.A_pending_stage_and_the_gate_are_never_compared());

    [ProofFact("sessions.stage-resolution.an-inferred-value-says-it-was-inferred")]
    public Task A_stage_the_phase_map_has_no_mode_for_says_it_was_inferred() =>
        Run<DeliveryRunStageResolutionTests>(test => test.A_stage_the_phase_map_has_no_mode_for_is_inferred_and_says_why());

    // --- Session Log: the exchange's half -----------------------------------

    [ProofFact("sessions.session-log.only-the-gathering-environment-writes-a-session-record")]
    public Task A_replicated_session_is_never_listed() =>
        Run<SessionReplicationTests>(test => test.A_replicated_session_is_never_listed());

    // --- Claude API Request Log ------------------------------------------------

    [ProofFact("sessions.claude-api-request-log.a-request-is-stored-once")]
    public Task The_same_request_twice_is_stored_once() =>
        Run<SqliteClaudeApiRequestStoreTests>(test => test.The_same_request_twice_is_stored_once_and_the_first_copy_wins());

    [ProofFact("sessions.claude-api-request-log.an-unknown-figure-stays-unknown")]
    public Task An_unknown_figure_is_kept_unknown() =>
        Run<SqliteClaudeApiRequestStoreTests>(test => test.An_unknown_figure_is_kept_unknown_rather_than_zero());

    // --- Cost Attribution -------------------------------------------------------

    [ProofFact("sessions.cost-attribution.a-stage-claims-only-its-own-requests")]
    public void A_stage_takes_the_main_loop_requests_inside_its_window() =>
        Run<DeliveryRunCostsTests>(test => test.A_stage_takes_the_owner_sessions_main_loop_requests_inside_its_window());

    [ProofFact("sessions.cost-attribution.a-cost-that-cannot-be-told-apart-is-estimated")]
    public void A_stage_holding_unnamed_sub_agent_requests_is_estimated() =>
        Run<DeliveryRunCostsTests>(test => test.A_stage_whose_window_holds_unnamed_sub_agent_requests_is_estimated_rather_than_reported_in_part());

    [ProofFact("sessions.cost-attribution.an-estimate-with-an-unpriced-part-is-no-figure")]
    public void An_empty_rate_prices_nothing() =>
        Run<DeliveryRunCostsTests>(test => test.With_neither_telemetry_nor_a_price_there_is_no_cost_rather_than_zero());

    // --- Cost Baseline ----------------------------------------------------------

    [ProofFact("sessions.cost-baseline.a-run-is-compared-with-the-latest-thirty-finished-runs-of-its-skill")]
    public void Only_finished_earlier_runs_of_the_same_flow_count() =>
        Run<DeliveryRunBaselinesTests>(test => test.Only_finished_earlier_runs_of_the_same_flow_that_started_before_count_and_only_the_latest_thirty());

    // --- Weekly Usage -----------------------------------------------------------

    [ProofFact("sessions.weekly-usage.nothing-reported-inside-the-week-is-no-share")]
    public void A_session_that_reported_nothing_has_no_share() =>
        Run<WeeklyUsageTests>(test => test.A_session_that_reported_nothing_in_a_week_that_did_has_no_share());

    // --- Machine Registry -------------------------------------------------------

    [ProofFact("sessions.machine-registry.machine-is-known-by-its-device-identity")]
    public Task A_machine_that_sent_two_records_and_this_device_echoed_back_are_one_row_each() =>
        Run<SessionMachineRegistryTests>(test => test.One_machine_is_one_entry_however_many_records_it_sent_and_this_device_is_not_listed_twice());

    // --- Session Request Queue --------------------------------------------------

    [ProofFact("sessions.session-request-queue.a-session-is-keyed-by-its-transcript-id")]
    public Task Marking_started_stores_the_transcript_id() =>
        Run<SessionRequestToolsTests>(test => test.Marking_started_stores_the_transcript_id_a_desktop_alias_resolves_to("local_1", "cli-1"));

    private static void Run<TTests>(Action<TTests> test)
        where TTests : new()
    {
        var tests = new TTests();
        try
        {
            test(tests);
        }
        finally
        {
            (tests as IDisposable)?.Dispose();
        }
    }

    private static async Task Run<TTests>(Func<TTests, Task> test)
        where TTests : new()
    {
        var tests = new TTests();
        try
        {
            await test(tests);
        }
        finally
        {
            (tests as IDisposable)?.Dispose();
        }
    }
}
