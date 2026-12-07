using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Sessions.UnitTests.Rules;

/// <summary>
/// One proving test per Run Attachment, Session View, Session Grouping, Session Request
/// Queue and Question Relay invariant whose rule this project's suites cover
/// (<c>.devbook/domain/sessions/domain.invariants.md</c>, local ADR 0079). Each runs with its
/// rule on and again knocked out, and passes only when the knockout turns it red.
/// <para>
/// Each proof but one is a test the chapter already names, run on a fresh instance of its
/// own class, so the proof is that the very test the chapter lists goes red without the
/// rule rather than a second copy of it that could drift. None of these types is an
/// aggregate; each rule sits on the type its <c>Enforced at:</c> line names.
/// </para>
/// </summary>
public sealed class SessionsRuleProofs
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    // --- Run Attachment ---------------------------------------------------------

    [ProofFact("sessions.run-attachment.a-run-that-names-its-sessions-joins-by-identity")]
    public void A_run_naming_its_session_joins_that_session() =>
        Run<SessionRowsTests>(test => test.A_run_naming_its_session_joins_that_session());

    [ProofFact("sessions.run-attachment.a-run-that-names-no-session-joins-by-place-and-time")]
    public void A_session_that_ended_before_the_run_began_does_not_claim_it() =>
        Run<SessionRowsTests>(test => test.A_session_in_the_worktree_that_ended_before_the_run_began_does_not_claim_it());

    [ProofFact("sessions.run-attachment.a-run-that-matches-nothing-is-never-dropped")]
    public void Stray_runs_follow_the_sessions() =>
        Run<SessionRowsTests>(test => test.Sessions_keep_their_order_and_stray_runs_follow_most_recent_first());

    // --- Session View (the pane's two rules are proved in SessionsPaneTests) ------

    [ProofFact("sessions.session-view.a-plans-state-is-read-off-the-whole-reading")]
    public void A_plan_state_reads_the_plans_off_the_whole_list() =>
        Run<SessionTitlesTests>(test => test.A_plan_state_reads_the_plans_off_the_whole_list_not_the_narrowed_one());

    [ProofFact("sessions.session-view.open-admits-on-the-desktop-record-never-on-state")]
    public void The_open_view_keeps_exactly_the_unarchived_rows() =>
        Run<AgentSessionViewTests>(test => test.The_open_view_keeps_exactly_the_unarchived_rows_whatever_their_state());

    // --- Session Grouping -------------------------------------------------------

    [ProofFact("sessions.session-grouping.grouping-never-removes-a-row")]
    public void Grouping_by_repository_carries_every_session() =>
        Run<AgentSessionGroupTests>(test => test.Every_grouping_carries_every_session(AgentSessionGrouping.Repository));

    [ProofFact("sessions.session-grouping.a-standing-session-leaves-standing-only-while-it-runs")]
    public void A_live_standing_session_sits_in_live_now() =>
        Run<SessionTitlesTests>(test => test.Under_when_the_standing_sessions_open_the_list_above_live_now());

    [ProofFact("sessions.session-grouping.an-environment-is-told-apart-by-its-id")]
    public void Narrowing_is_on_the_id() =>
        Run<AgentSessionEnvironmentTests>(test => test.Narrowing_is_on_the_id_and_not_the_name());

    [ProofFact("sessions.session-grouping.a-rows-day-is-read-against-the-moment-the-list-was-read")]
    public void Days_are_counted_on_the_readers_clock() =>
        Run<SessionListTests>(test => test.By_when_days_are_counted_on_the_readers_clock());

    // --- Session Request Queue --------------------------------------------------

    [ProofFact("sessions.session-request-queue.one-open-request-per-entry-or-plan")]
    public void An_open_request_blocks_a_duplicate() =>
        Run<SessionRequestsTests>(test => test.A_Claimed_or_Started_request_also_blocks_a_duplicate());

    [ProofFact("sessions.session-request-queue.only-a-requested-request-can-be-claimed")]
    public void A_second_claim_on_a_held_request_is_refused() =>
        Run<SessionRequestsTests>(test => test.A_second_claim_on_a_held_request_is_refused());

    [ProofFact("sessions.session-request-queue.only-a-requested-request-moves")]
    public void Only_a_Requested_request_moves() =>
        Run<SessionRequestsTests>(test => test.Only_a_Requested_request_moves_and_a_refused_move_changes_nothing());

    [ProofFact("sessions.session-request-queue.a-paused-queue-hands-out-no-request")]
    public void A_paused_queue_refuses_a_claim() =>
        Run<SessionRequestsTests>(test => test.A_Requested_request_cannot_be_claimed_while_the_queue_is_paused());

    [ProofFact("sessions.session-request-queue.a-lapsed-claim-returns-the-request-to-requested")]
    public void A_lapsed_claim_can_be_claimed_again() =>
        Run<SessionRequestsTests>(test => test.A_lapsed_claim_can_be_claimed_by_the_next_dispatcher());

    [ProofFact("sessions.session-request-queue.linked-and-cancelled-are-final")]
    public void A_Linked_or_Cancelled_request_cannot_be_cancelled() =>
        Run<SessionRequestsTests>(test => test.A_Linked_or_Cancelled_request_cannot_be_cancelled());

    // --- Question Relay ---------------------------------------------------------

    [ProofFact("sessions.question-relay.presence-picks-the-route-once")]
    public void Asked_while_away_it_is_routed_to_backlog() =>
        Run<WaitingQuestionsTests>(test => test.Asked_while_away_it_is_routed_to_backlog_and_due_at_once());

    [ProofFact("sessions.question-relay.presence-never-takes-a-question-back")]
    public void A_published_question_is_never_published_again() =>
        Run<WaitingQuestionsTests>(test => test.Publishing_takes_one_notification_per_question_and_never_goes_back());

    [ProofFact("sessions.question-relay.one-waiting-question-per-tool-use")]
    public void The_same_tool_use_finds_the_first_question() =>
        Run<WaitingQuestionsTests>(test => test.Registering_the_same_session_and_tool_use_finds_the_first_question());

    [ProofFact("sessions.question-relay.answered-and-closed-are-final")]
    public void Answered_and_Closed_are_final() =>
        Run<WaitingQuestionsTests>(test => test.Answered_and_Closed_are_final());

    [ProofFact("sessions.question-relay.an-answer-in-the-session-closes-the-question-everywhere")]
    public void Answered_in_the_session_it_is_answered() =>
        Run<WaitingQuestionsTests>(test => test.Answered_in_the_session_it_is_answered_with_the_answers_and_gets_no_delivery());

    [ProofFact("sessions.question-relay.an-answer-in-the-session-withdraws-an-undelivered-delivery")]
    public void An_answer_in_the_session_withdraws_a_pending_delivery() =>
        Run<WaitingQuestionsTests>(test => test.An_answer_in_the_session_withdraws_a_pending_delivery_and_keeps_backlogs_answers(WaitingQuestionCloseReason.AnsweredInSession));

    [ProofFact("sessions.question-relay.only-a-paired-devices-answer-reaches-the-session")]
    public Task An_answer_from_a_revoked_device_is_dropped() =>
        Run<QuestionRelayDeviceTests>(test => test.An_answer_from_a_device_not_paired_now_is_dropped_and_audited(DeviceStanding.Revoked, "revoked device"));

    [ProofFact("sessions.question-relay.a-delivery-carries-only-the-stored-question-and-the-accepted-answer")]
    public void A_delivery_carries_the_stored_question_and_the_accepted_answer() =>
        Run<AnswerDeliveriesTests>(test => test.A_delivery_carries_the_stored_question_and_the_accepted_answer());

    [ProofFact("sessions.question-relay.only-one-manager-holds-a-delivery")]
    public void A_second_dispatcher_cannot_claim_a_held_delivery() =>
        Run<AnswerDeliveriesTests>(test => test.A_second_dispatcher_cannot_claim_a_held_delivery());

    [ProofFact("sessions.question-relay.deliveries-go-only-to-a-session-the-desktop-app-holds-open")]
    public void A_delivery_whose_session_the_desktop_app_does_not_hold_open_is_passed_over()
    {
        var cli = Answered("cli-session");
        var open = Answered("open-session");
        var targets = new Dictionary<string, SessionTarget>(StringComparer.Ordinal)
        {
            ["cli-session"] = new("cli-session", null),
            ["open-session"] = new("open-session", "local_open")
        };

        Assert.Same(open, WaitingQuestions.FirstDeliverable([cli, open], targets));
        Assert.Null(WaitingQuestions.FirstDeliverable([cli], targets));
    }

    private static WaitingQuestion Answered(string sessionId) =>
        WaitingQuestions.Ask(sessionId, null, [RelayQuestion.Prose("Ship it?")], isAway: true, TimeSpan.Zero, Noon);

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
