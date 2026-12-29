using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The Waiting Question's states and transitions (local ADR 0094 §8,
/// <c>.devbook/domain/sessions/domain.invariants.md#question-relay</c>), as pure functions of
/// the question and the clock.
/// </summary>
public sealed class WaitingQuestionsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan NotifyAfter = TimeSpan.FromMinutes(15);

    private static readonly RelayQuestion Pick = new(
        "Which database?",
        "Database",
        [new RelayOption("SQLite", "Local file"), new RelayOption("Postgres", "Server")]);

    private static readonly RelayQuestion Tags = new(
        "Which tags?",
        "Tags",
        [new RelayOption("ui"), new RelayOption("api"), new RelayOption("docs")],
        MultiSelect: true);

    private static WaitingQuestion Dialog(bool away = false, params RelayQuestion[] questions) =>
        WaitingQuestions.Ask("session-1", "toolu_1", questions.Length == 0 ? [Pick] : questions, away, NotifyAfter, Noon);

    private static WaitingQuestion Notified(WaitingQuestion question) =>
        WaitingQuestions.Notify(question, [.. question.Questions.Select(_ => Guid.NewGuid())]).Question!;

    [Fact]
    public void Asked_at_the_keyboard_it_stays_in_the_session_until_the_notify_delay_passes()
    {
        var question = Dialog(away: false);

        Assert.Equal(WaitingQuestionRoute.Session, question.Route);
        Assert.Equal(WaitingQuestionState.InSession, question.State);
        Assert.Equal(Noon + NotifyAfter, question.EscalateAt);
        Assert.False(question.IsDueAt(Noon + NotifyAfter - TimeSpan.FromSeconds(1)));
        Assert.True(question.IsDueAt(Noon + NotifyAfter));
    }

    [Fact]
    public void Asked_while_away_it_is_routed_to_backlog_and_due_at_once()
    {
        var question = Dialog(away: true);

        Assert.Equal(WaitingQuestionRoute.Backlog, question.Route);
        Assert.True(question.IsDueAt(Noon));
    }

    [Fact]
    public void A_tool_use_id_makes_a_dialog_and_none_makes_a_prose_question()
    {
        Assert.Equal(WaitingQuestionKind.Dialog, Dialog().Kind);

        var prose = WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("Ship it?")], false, NotifyAfter, Noon);

        Assert.Equal(WaitingQuestionKind.Prose, prose.Kind);
        Assert.Null(prose.ToolUseId);
    }

    [Fact]
    public void A_prose_question_is_one_free_text_question()
    {
        Assert.Throws<ArgumentException>(() =>
            WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("A?"), RelayQuestion.Prose("B?")], false, NotifyAfter, Noon));
        Assert.Throws<ArgumentException>(() =>
            WaitingQuestions.Ask("session-1", " ", [Pick], false, NotifyAfter, Noon));
    }

    [Fact]
    public void A_dialog_holds_one_to_four_questions_of_two_to_four_options()
    {
        Assert.Null(WaitingQuestions.Problem(WaitingQuestionKind.Dialog, [Pick, Tags, Pick, Tags]));
        Assert.NotNull(WaitingQuestions.Problem(WaitingQuestionKind.Dialog, [Pick, Tags, Pick, Tags, Pick]));
        Assert.NotNull(WaitingQuestions.Problem(WaitingQuestionKind.Dialog, []));
        Assert.NotNull(WaitingQuestions.Problem(WaitingQuestionKind.Dialog, [new RelayQuestion("One?", null, [new RelayOption("only")])]));
    }

    [Fact]
    public void Registering_the_same_session_and_tool_use_finds_the_first_question()
    {
        var first = Dialog();
        var again = Dialog();

        Assert.Equal(first, WaitingQuestions.DuplicateOf(again, [first]));
        Assert.Null(WaitingQuestions.DuplicateOf(again with { ToolUseId = "toolu_2" }, [first]));
        Assert.Null(WaitingQuestions.DuplicateOf(again with { SessionId = "session-2" }, [first]));

        var prose = WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("Ship it?")], false, NotifyAfter, Noon);
        Assert.Null(WaitingQuestions.DuplicateOf(prose, [prose]));
    }

    [Fact]
    public void Publishing_takes_one_notification_per_question_and_never_goes_back()
    {
        var question = Dialog(false, Pick, Tags);

        Assert.False(WaitingQuestions.Notify(question, [Guid.NewGuid()]).Succeeded);

        var notified = Notified(question);

        Assert.Equal(WaitingQuestionState.Notified, notified.State);
        Assert.Equal(2, notified.NotificationIds.Count);
        Assert.False(WaitingQuestions.Notify(notified, [Guid.NewGuid(), Guid.NewGuid()]).Succeeded);
        Assert.False(notified.IsDueAt(Noon.AddDays(1)));
    }

    /// <summary>
    /// The publish claim: a due question is claimed by moving its escalate at to the end
    /// of the lease, so a second publisher reading it in the same breath finds it not due;
    /// a question not yet due, or no longer InSession, is refused. Once the lease runs out
    /// the question is due again, so a publisher that crashed holding it does not strand it.
    /// </summary>
    [Fact]
    public void A_due_question_is_claimed_for_publishing_until_the_lease_ends()
    {
        var question = Dialog(away: true);
        var leaseEnds = Noon + WaitingQuestions.PublishLease;

        var claimed = WaitingQuestions.ClaimPublish(question, Noon, leaseEnds);

        Assert.True(claimed.Succeeded);
        Assert.Equal(WaitingQuestionState.InSession, claimed.Question!.State);
        Assert.Equal(leaseEnds, claimed.Question.EscalateAt);
        Assert.False(claimed.Question.IsDueAt(Noon));
        Assert.False(WaitingQuestions.ClaimPublish(claimed.Question, Noon, leaseEnds).Succeeded);
        Assert.True(WaitingQuestions.ClaimPublish(claimed.Question, leaseEnds, leaseEnds + WaitingQuestions.PublishLease).Succeeded);
    }

    /// <summary>The tick, in minutes, is shorter or longer than the 15-minute notify delay.</summary>
    [Theory]
    [InlineData(true, null, null)]
    [InlineData(true, 5, 0)]
    [InlineData(false, 5, null)]
    [InlineData(false, 30, 15)]
    public void Only_a_hold_that_moves_the_escalation_out_remembers_when_it_was_due(bool away, int? tick, int? unheld)
    {
        var question = Held(away, tick);

        Assert.Equal(unheld is { } minutes ? Noon.AddMinutes(minutes) : null, question.EscalateAtUnheld);
    }

    [Theory]
    [InlineData(true, WaitingQuestionRoute.Backlog, 0)]
    [InlineData(false, WaitingQuestionRoute.Session, 15)]
    public void A_released_hold_escalates_when_its_route_would_have(bool away, WaitingQuestionRoute route, int escalates)
    {
        var released = WaitingQuestions.ReleaseHold(Held(away, tick: 30), Noon.AddMinutes(1));

        Assert.True(released.Succeeded);
        Assert.Equal(route, released.Question!.Route);
        Assert.Equal(WaitingQuestionState.InSession, released.Question.State);
        Assert.Equal(Noon.AddMinutes(escalates), released.Question.EscalateAt);
        Assert.Null(released.Question.EscalateAtUnheld);
    }

    public static TheoryData<string, WaitingQuestion> QuestionsWithNoHoldRunning()
    {
        var held = Held(away: true, tick: 5);
        var due = Noon.AddMinutes(5);

        return new()
        {
            { "never held", Dialog(away: false) },
            { "claimed for publishing", WaitingQuestions.ClaimPublish(held, due, due + WaitingQuestions.PublishLease).Question! },
            { "postponed after a refused publish", WaitingQuestions.Postpone(held, due + NotifyAfter).Question! },
            { "published", Notified(held) },
            { "answered by the project manager", WaitingQuestions.AnswerHeld(held, 0, new RelayAnswer(["SQLite"]), Noon).Question! },
            { "already released", WaitingQuestions.ReleaseHold(held, Noon).Question! with { EscalateAt = due + NotifyAfter } },
        };
    }

    [Theory]
    [MemberData(nameof(QuestionsWithNoHoldRunning), DisableDiscoveryEnumeration = true)]
    public void A_question_with_no_hold_running_is_not_released(string standing, WaitingQuestion question)
    {
        var refused = WaitingQuestions.ReleaseHold(question, Noon.AddMinutes(5));

        Assert.False(refused.Succeeded, standing);
        Assert.Equal(question, refused.Question);
    }

    [Fact]
    public void A_hold_that_reached_its_tick_is_not_released()
    {
        Assert.False(WaitingQuestions.ReleaseHold(Held(away: true, tick: 5), Noon.AddMinutes(5)).Succeeded);
    }

    private static WaitingQuestion Held(bool away, int? tick) =>
        WaitingQuestions.Ask("session-1", "toolu_1", [Pick], away, NotifyAfter, Noon, tick is { } minutes ? TimeSpan.FromMinutes(minutes) : null);

    [Fact]
    public void A_question_not_due_or_already_published_is_not_claimed()
    {
        var held = Dialog(away: false);

        Assert.False(WaitingQuestions.ClaimPublish(held, Noon, Noon + WaitingQuestions.PublishLease).Succeeded);
        Assert.False(WaitingQuestions.ClaimPublish(Notified(Dialog(away: true)), Noon, Noon + WaitingQuestions.PublishLease).Succeeded);
    }

    [Fact]
    public void A_dialog_is_answered_only_once_every_one_of_its_notifications_is()
    {
        var notified = Notified(Dialog(false, Pick, Tags));

        var first = WaitingQuestions.Answer(notified, notified.NotificationIds[1], new RelayAnswer(["ui", "api"]), Noon);
        Assert.True(first.Succeeded);
        Assert.Equal(WaitingQuestionState.Notified, first.Question!.State);

        var replayed = WaitingQuestions.Answer(first.Question, first.Question.NotificationIds[1], new RelayAnswer(["docs"]), Noon);
        Assert.False(replayed.Succeeded);

        var second = WaitingQuestions.Answer(first.Question, first.Question.NotificationIds[0], RelayAnswer.Open("MySQL"), Noon);
        Assert.Equal(WaitingQuestionState.Answered, second.Question!.State);
        Assert.Equal([RelayAnswer.Open("MySQL"), new RelayAnswer(["ui", "api"])], second.Question.Answers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_answer_accepted_in_backlog_becomes_a_pending_delivery(bool away)
    {
        var notified = Notified(Dialog(away));

        var answered = WaitingQuestions.Answer(notified, notified.NotificationIds[0], new RelayAnswer(["SQLite"]), Noon);

        Assert.Equal(WaitingQuestionState.Answered, answered.Question!.State);
        Assert.Equal(AnswerDeliveryState.Pending, answered.Question.Delivery);
    }

    [Theory]
    [InlineData(WaitingQuestionCloseReason.AnsweredInSession)]
    [InlineData(WaitingQuestionCloseReason.SessionEnded)]
    public void An_answer_in_the_session_withdraws_a_pending_delivery_and_keeps_backlogs_answers(WaitingQuestionCloseReason reason)
    {
        var answered = AnsweredInBacklog();

        var withdrawn = WaitingQuestions.Close(answered, reason, InSessionAnswers(reason), Noon.AddMinutes(5));

        Assert.True(withdrawn.Succeeded);
        Assert.Equal(WaitingQuestionState.Answered, withdrawn.Question!.State);
        Assert.Null(withdrawn.Question.Delivery);
        Assert.Equal(answered.Answers, withdrawn.Question.Answers);
        Assert.Equal(answered.CloseReason, withdrawn.Question.CloseReason);
        Assert.Equal(answered.EndedAt, withdrawn.Question.EndedAt);
    }

    /// <summary>A claimed delivery is being sent, and its own message is a prompt the hooks
    /// close with: an answer in the session leaves it to be marked delivered.</summary>
    [Fact]
    public void An_answer_in_the_session_leaves_a_claimed_delivery_to_its_dispatcher()
    {
        var claimed = WaitingQuestions.ClaimDelivery(AnsweredInBacklog(), "manager-1", Noon).Question!;

        var refused = WaitingQuestions.Close(
            claimed, WaitingQuestionCloseReason.AnsweredInSession, [RelayAnswer.Open("Postgres")], Noon.AddMinutes(1));

        Assert.False(refused.Succeeded);
        Assert.Equal(AnswerDeliveryState.Claimed, refused.Question!.Delivery);
        Assert.True(WaitingQuestions.MarkDelivered(refused.Question, "manager-1", Noon.AddMinutes(1)).Succeeded);
    }

    [Fact]
    public void An_answer_in_the_session_withdraws_a_claim_whose_lease_ran_out()
    {
        var claimed = WaitingQuestions.ClaimDelivery(AnsweredInBacklog(), "manager-1", Noon).Question!;

        var withdrawn = WaitingQuestions.Close(
            claimed, WaitingQuestionCloseReason.AnsweredInSession, [RelayAnswer.Open("Postgres")], Noon + WaitingQuestions.DeliveryLease + TimeSpan.FromSeconds(1)).Question!;

        Assert.Null(withdrawn.Delivery);
        Assert.Null(withdrawn.DeliveryClaimedBy);
    }

    [Fact]
    public void The_session_ending_withdraws_a_claimed_delivery()
    {
        var claimed = WaitingQuestions.ClaimDelivery(AnsweredInBacklog(), "manager-1", Noon).Question!;

        var withdrawn = WaitingQuestions.Close(claimed, WaitingQuestionCloseReason.SessionEnded, null, Noon.AddMinutes(1)).Question!;

        Assert.Equal(WaitingQuestionState.Answered, withdrawn.State);
        Assert.Null(withdrawn.Delivery);
        Assert.Null(withdrawn.DeliveryClaimedBy);
        Assert.Null(withdrawn.DeliveryLeaseEndsAt);
        Assert.Equal([new RelayAnswer(["SQLite"])], withdrawn.Answers);
    }

    [Fact]
    public void A_withdrawn_delivery_is_never_offered_again()
    {
        var withdrawn = WaitingQuestions.Close(AnsweredInBacklog(), WaitingQuestionCloseReason.SessionEnded, null, Noon).Question!;

        Assert.Empty(WaitingQuestions.DueDeliveries([withdrawn], Noon.AddHours(1)));
        Assert.False(WaitingQuestions.ClaimDelivery(withdrawn, "manager-1", Noon.AddHours(1)).Succeeded);
    }

    [Fact]
    public void A_delivered_answer_is_not_withdrawn()
    {
        var claimed = WaitingQuestions.ClaimDelivery(AnsweredInBacklog(), "manager-1", Noon).Question!;
        var delivered = WaitingQuestions.MarkDelivered(claimed, "manager-1", Noon).Question!;

        var refused = WaitingQuestions.Close(
            delivered, WaitingQuestionCloseReason.AnsweredInSession, [RelayAnswer.Open("Postgres")], Noon.AddMinutes(1));

        Assert.False(refused.Succeeded);
        Assert.Equal(AnswerDeliveryState.Delivered, refused.Question!.Delivery);
    }

    [Fact]
    public void A_timed_out_close_does_not_withdraw_a_delivery()
    {
        var answered = AnsweredInBacklog();

        var refused = WaitingQuestions.Close(answered, WaitingQuestionCloseReason.TimedOut, null, Noon.AddMinutes(1));

        Assert.False(refused.Succeeded);
        Assert.Equal(AnswerDeliveryState.Pending, refused.Question!.Delivery);
    }

    [Fact]
    public void A_question_answered_in_the_session_cannot_be_closed_again()
    {
        var answered = WaitingQuestions.Close(
            Notified(Dialog()), WaitingQuestionCloseReason.AnsweredInSession, [new RelayAnswer(["SQLite"])], Noon).Question!;

        Assert.False(WaitingQuestions.Close(answered, WaitingQuestionCloseReason.SessionEnded, null, Noon).Succeeded);
    }

    private static WaitingQuestion AnsweredInBacklog()
    {
        var notified = Notified(Dialog(away: true));

        return WaitingQuestions.Answer(notified, notified.NotificationIds[0], new RelayAnswer(["SQLite"]), Noon).Question!;
    }

    private static IReadOnlyList<RelayAnswer>? InSessionAnswers(WaitingQuestionCloseReason reason) =>
        reason == WaitingQuestionCloseReason.AnsweredInSession ? [RelayAnswer.Open("Postgres")] : null;

    [Fact]
    public void Answered_in_the_session_it_is_answered_with_the_answers_and_gets_no_delivery()
    {
        var notified = Notified(Dialog(false, Pick, Tags));
        IReadOnlyList<RelayAnswer> answers = [new RelayAnswer(["SQLite"]), new RelayAnswer(["docs"])];

        Assert.False(WaitingQuestions.Close(notified, WaitingQuestionCloseReason.AnsweredInSession, [answers[0]], Noon).Succeeded);

        var closed = WaitingQuestions.Close(notified, WaitingQuestionCloseReason.AnsweredInSession, answers, Noon).Question!;

        Assert.Equal(WaitingQuestionState.Answered, closed.State);
        Assert.Equal(WaitingQuestionCloseReason.AnsweredInSession, closed.CloseReason);
        Assert.Equal(answers, closed.Answers);
        Assert.Null(closed.Delivery);
        Assert.Equal(Noon, closed.EndedAt);
    }

    [Theory]
    [InlineData(WaitingQuestionCloseReason.TimedOut)]
    [InlineData(WaitingQuestionCloseReason.SessionEnded)]
    public void Timed_out_or_session_ended_it_is_closed(WaitingQuestionCloseReason reason)
    {
        foreach (var open in new[] { Dialog(), Notified(Dialog()) })
        {
            var closed = WaitingQuestions.Close(open, reason, null, Noon).Question!;

            Assert.Equal(WaitingQuestionState.Closed, closed.State);
            Assert.Equal(reason, closed.CloseReason);
        }
    }

    [Fact]
    public void Answered_and_Closed_are_final()
    {
        var closed = WaitingQuestions.Close(Dialog(), WaitingQuestionCloseReason.TimedOut, null, Noon).Question!;

        Assert.False(WaitingQuestions.Close(closed, WaitingQuestionCloseReason.SessionEnded, null, Noon).Succeeded);
        Assert.False(WaitingQuestions.Notify(closed, [Guid.NewGuid()]).Succeeded);
    }

    [Theory]
    [InlineData(WaitingQuestionCloseReason.AnsweredInSession, "answered-in-session")]
    [InlineData(WaitingQuestionCloseReason.TimedOut, "timed-out")]
    [InlineData(WaitingQuestionCloseReason.SessionEnded, "session-ended")]
    public void Every_close_reason_has_its_wire_spelling(WaitingQuestionCloseReason reason, string spelling)
    {
        Assert.Equal(spelling, WaitingQuestions.Spelling(reason));
        Assert.Equal(reason, WaitingQuestions.ParseReason(spelling));
    }

    [Theory]
    [InlineData(AgentSessionState.Running, true, AgentSessionState.Waiting)]
    [InlineData(AgentSessionState.Stalled, true, AgentSessionState.Waiting)]
    [InlineData(AgentSessionState.Finished, true, AgentSessionState.Finished)]
    [InlineData(AgentSessionState.Running, false, AgentSessionState.Running)]
    public void An_open_waiting_question_makes_a_live_session_waiting(AgentSessionState state, bool holds, AgentSessionState expected)
    {
        Assert.Equal(expected, WaitingQuestions.StateWith(state, holds));
        Assert.True(AgentSessionViews.IsLive(AgentSessionState.Waiting));
    }
}
