using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The question relay (local ADR 0094 §8): routing by presence, publishing one Question per
/// question, escalation once the notify delay passes, every answer accepted in Backlog a
/// delivery through the Sessions answer handler, every close reason, and the withdrawal of a
/// delivery not yet sent.
/// </summary>
public sealed class QuestionRelayTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan NotifyAfter = TimeSpan.FromMinutes(15);

    private static readonly RelayQuestion Pick = new(
        "Which database should the cache use?",
        "Database",
        [new RelayOption("SQLite", "A local file"), new RelayOption("Postgres", "A server")]);

    private static readonly RelayQuestion Tags = new(
        "Which tags apply?",
        "Tags",
        [new RelayOption("ui"), new RelayOption("api"), new RelayOption("docs")],
        MultiSelect: true);

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly RecordingNotifications _notifications = new();
    private readonly HeldWaitingQuestions _store = new();
    private readonly FakePresence _presence = new();
    private readonly QuestionRelay _relay;

    public QuestionRelayTests()
    {
        _relay = new QuestionRelay(_store, _presence, () => NotifyAfter, () => _notifications, _clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => GC.SuppressFinalize(this);

    [Fact]
    public async Task A_question_asked_while_away_is_routed_to_backlog_and_published_at_once()
    {
        _presence.IsAway = true;

        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionRoute.Backlog, asked.Route);
        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        Assert.Single(_notifications.Published);
        Assert.Equal(_notifications.Published[0].Id, asked.NotificationIds[0]);
    }

    [Fact]
    public async Task Asked_at_the_keyboard_it_is_routed_to_the_session_and_held()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionRoute.Session, asked.Route);
        Assert.Equal(WaitingQuestionState.InSession, asked.State);
        Assert.Equal(Noon + NotifyAfter, asked.EscalateAt);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_held_question_is_published_by_the_escalation_timer_once_the_delay_passes()
    {
        using var escalation = new QuestionRelayEscalation(_relay, _clock);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        _clock.Advance(NotifyAfter - TimeSpan.FromSeconds(30));
        await escalation.Idle;
        Assert.Empty(_notifications.Published);

        _clock.Advance(QuestionRelayEscalation.Interval);
        await escalation.Idle;

        Assert.Single(_notifications.Published);
        Assert.Equal(WaitingQuestionState.Notified, (await _relay.GetAsync(asked.Id, Ct))!.State);

        _clock.Advance(QuestionRelayEscalation.Interval);
        await escalation.Idle;
        Assert.Single(_notifications.Published);
    }

    /// <summary>
    /// Two relays over one store — the desktop app and a harness on the shared
    /// <c>backlog.db</c>, each with its own in-process gate — escalate the same due question
    /// while the first is still publishing it. The claim in the store lets only one publish.
    /// </summary>
    [Fact]
    public async Task Two_relays_over_one_store_publish_a_due_question_once()
    {
        var gated = new GatedNotifications();
        var first = new QuestionRelay(_store, _presence, () => NotifyAfter, () => gated.AsPublishing(), _clock);
        var second = new QuestionRelay(_store, _presence, () => NotifyAfter, () => gated.AsPublishing(), _clock);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await first.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        _clock.Advance(NotifyAfter);

        var publishing = first.EscalateDueAsync(Ct);
        await gated.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        var racing = second.EscalateDueAsync(Ct);
        await Task.WhenAny(racing, Task.Delay(TimeSpan.FromMilliseconds(200), Ct));
        gated.Release();

        Assert.Equal(1, await publishing + await racing);
        Assert.Equal(1, gated.Attempts);
        Assert.Equal(WaitingQuestionState.Notified, (await _store.GetAsync(asked.Id, Ct))!.State);
    }

    /// <summary>
    /// A claim left by a publisher that crashed before it published holds the question
    /// only until its lease runs out; then the next escalation publishes it.
    /// </summary>
    [Fact]
    public async Task A_claim_left_by_a_crashed_publisher_lapses_and_the_question_is_published()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        _clock.Advance(NotifyAfter);
        var now = _clock.GetUtcNow();
        await _store.ChangeAsync(asked.Id, held => WaitingQuestions.ClaimPublish(held, now, now + WaitingQuestions.PublishLease), Ct);

        Assert.Equal(0, await _relay.EscalateDueAsync(Ct));
        Assert.Empty(_notifications.Published);

        _clock.Advance(WaitingQuestions.PublishLease);

        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));
        Assert.Single(_notifications.Published);
    }

    /// <summary>
    /// A question with no header gets a title of its own — "A session asks", with its place
    /// in a dialog of several — rather than repeating its text, which is the summary; both
    /// stay within Notifications' bounds. A header stays the title.
    /// </summary>
    [Fact]
    public void A_question_without_a_header_is_titled_apart_from_its_summary()
    {
        var bare = new RelayQuestion(new string('x', 400) + "?", Options: [new RelayOption("Yes"), new RelayOption("No")]);
        var single = WaitingQuestions.Ask("session-1", "toolu_1", [bare], true, NotifyAfter, Noon);
        var dialog = WaitingQuestions.Ask("session-1", "toolu_2", [Pick, bare], true, NotifyAfter, Noon);

        var draft = QuestionRelay.Draft(single, 0);
        Assert.Equal("A session asks", draft.Title);
        Assert.NotEqual(draft.Summary, draft.Title);
        Assert.InRange(draft.Title.Length, 1, 80);
        Assert.InRange(draft.Summary.Length, 1, 180);

        Assert.Equal("A session asks (2 of 2)", QuestionRelay.Draft(dialog, 1).Title);
        Assert.Equal("Database", QuestionRelay.Draft(dialog, 0).Title);
    }

    [Fact]
    public async Task A_known_session_titles_its_question_with_repository_change_and_header()
    {
        var source = new StubSessionSource(Known("session-1"));
        _presence.IsAway = true;

        await Relay(source).AskAsync("session-1", "toolu_1", [Pick], Ct);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Equal("Backlog · Notification titles · Answer: Database", draft.Title);
        Assert.Equal(new NotificationOrigin("Claude Code", Via: "Agent session"), draft.Origin);
    }

    [Fact]
    public async Task A_known_session_titles_a_question_without_a_header_by_what_to_do()
    {
        _presence.IsAway = true;

        await Relay(new StubSessionSource(Known("session-1"))).AskAsync("session-1", null, [RelayQuestion.Prose("Shall I merge it?")], Ct);

        Assert.Equal("Backlog · Notification titles · Answer the question", Assert.Single(_notifications.Published).Draft.Title);
    }

    /// <summary>The session is looked up once for the dialog, not once per question.</summary>
    [Fact]
    public async Task A_known_session_titles_each_of_several_questions_by_its_place_in_the_dialog()
    {
        var bare = new RelayQuestion("Which tags apply?", Options: [new RelayOption("ui"), new RelayOption("api")]);
        var source = new StubSessionSource(Known("session-1"));
        _presence.IsAway = true;

        await Relay(source).AskAsync("session-1", "toolu_1", [Pick, bare], Ct);

        Assert.Equal(
            ["Backlog · Notification titles · Answer: Database", "Backlog · Notification titles · Answer 2 of 2"],
            _notifications.Published.Select(published => published.Draft.Title));
        Assert.Equal(1, source.Reads);
    }

    [Fact]
    public async Task A_session_listed_in_another_case_is_still_found()
    {
        _presence.IsAway = true;

        await Relay(new StubSessionSource(Known("SESSION-1"))).AskAsync("session-1", "toolu_1", [Pick], Ct);

        Assert.Equal("Backlog · Notification titles · Answer: Database", Assert.Single(_notifications.Published).Draft.Title);
    }

    [Fact]
    public void A_session_without_a_resolved_repository_uses_the_one_it_recorded()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], true, NotifyAfter, Noon);
        var session = Known("session-1") with { ResolvedRepository = null, Repository = "JSdotNet/Recorded" };

        Assert.Equal("Recorded · Notification titles · Answer: Database", QuestionRelay.Draft(asked, 0, session).Title);
    }

    [Fact]
    public void A_session_with_neither_repository_nor_title_keeps_todays_title()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], true, NotifyAfter, Noon);
        var session = Known("session-1") with { ResolvedRepository = null, Repository = " ", Title = " " };

        Assert.Equal("Database", QuestionRelay.Draft(asked, 0, session).Title);
    }

    [Fact]
    public void The_sidebars_name_for_a_session_comes_before_its_transcripts()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], true, NotifyAfter, Noon);
        var session = Known("session-1") with { Title = "glance-first-output-984a2b", DesktopTitle = "Glance first output" };

        Assert.Equal("Backlog · Glance first output · Answer: Database", QuestionRelay.Draft(asked, 0, session).Title);
    }

    [Fact]
    public async Task A_catalog_too_slow_to_answer_still_publishes_with_todays_title()
    {
        _presence.IsAway = true;

        var asking = Relay(new HangingSource()).AskAsync("session-1", "toolu_1", [Pick], Ct);

        while (!asking.IsCompleted)
        {
            _clock.Advance(QuestionRelay.SessionLookupLimit);
            await Task.Delay(10, Ct);
        }

        Assert.Equal(WaitingQuestionState.Notified, Assert.IsType<Ok<WaitingQuestion>>((await asking).Value).Value.State);
        Assert.Equal("Database", Assert.Single(_notifications.Published).Draft.Title);
    }

    [Fact]
    public async Task A_catalog_that_throws_still_publishes_with_todays_title()
    {
        _presence.IsAway = true;

        var asked = await Relay(new ThrowingSource()).AskAsync("session-1", "toolu_1", [Pick], Ct);

        Assert.Equal(WaitingQuestionState.Notified, Assert.IsType<Ok<WaitingQuestion>>(asked.Value).Value.State);
        Assert.Equal("Database", Assert.Single(_notifications.Published).Draft.Title);
    }

    [Fact]
    public async Task A_session_the_catalog_does_not_hold_keeps_todays_title()
    {
        _presence.IsAway = true;

        await Relay(new StubSessionSource(Known("session-2"))).AskAsync("session-1", "toolu_1", [Pick], Ct);

        Assert.Equal("Database", Assert.Single(_notifications.Published).Draft.Title);
    }

    /// <summary>Both cards draw the body under the summary, so a question the summary holds
    /// whole is not repeated: the body keeps the choices alone.</summary>
    [Fact]
    public void The_body_lists_the_choices_without_repeating_the_question()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], true, NotifyAfter, Noon);

        var draft = QuestionRelay.Draft(asked, 0);

        Assert.Equal("Which database should the cache use?", draft.Summary);
        Assert.Equal("- **SQLite** — A local file\n- **Postgres** — A server", draft.BodyMarkdown.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void In_a_dialog_the_body_says_which_question_it_is_without_repeating_it()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick, Tags], true, NotifyAfter, Noon);

        var draft = QuestionRelay.Draft(asked, 1);

        Assert.Equal(
            "Question 2 of 2 the session asked.\n\n- **ui**\n- **api**\n- **docs**",
            draft.BodyMarkdown.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_prose_question_the_summary_holds_whole_has_an_empty_body()
    {
        var asked = WaitingQuestions.Ask("session-1", null, [RelayQuestion.Prose("Shall I merge it?")], true, NotifyAfter, Noon);

        Assert.Equal(string.Empty, QuestionRelay.Draft(asked, 0).BodyMarkdown);
    }

    /// <summary>A question past the 180-character summary bound loses its tail in the
    /// summary, so the body opens with the whole question before the choices.</summary>
    [Fact]
    public void A_question_cut_short_in_the_summary_opens_the_body_whole()
    {
        var question = string.Concat(Enumerable.Repeat("Which database should the cache use for the sync journal? ", 4)).Trim();
        var asked = WaitingQuestions.Ask(
            "session-1", "toolu_1", [new RelayQuestion(question, Options: [new RelayOption("Yes"), new RelayOption("No")])], true, NotifyAfter, Noon);

        var draft = QuestionRelay.Draft(asked, 0);

        Assert.EndsWith("…", draft.Summary, StringComparison.Ordinal);
        Assert.Equal(question + "\n\n- **Yes**\n- **No**", draft.BodyMarkdown.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// A relayed question says where it came from like every other agent's question: a
    /// Claude Code session, asked by its agent — so the centre marks it an AI agent's.
    /// </summary>
    [Fact]
    public void A_relayed_question_names_a_claude_code_agent_session_as_its_origin()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], true, NotifyAfter, Noon);

        var origin = QuestionRelay.Draft(asked, 0).Origin;

        Assert.Equal(new NotificationOrigin("Claude Code", Via: "Agent session"), origin);
    }

    [Fact]
    public async Task A_question_answered_in_the_session_before_the_delay_is_never_published()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.AnsweredInSession, [new RelayAnswer(["SQLite"])], Ct);

        _clock.Advance(NotifyAfter);

        Assert.Equal(0, await _relay.EscalateDueAsync(Ct));
        Assert.Empty(_notifications.Published);
        Assert.Empty(_notifications.ClosedById);
    }

    [Fact]
    public async Task Registering_the_same_session_and_tool_use_twice_returns_the_existing_question()
    {
        _presence.IsAway = true;

        var first = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        var second = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(first.Id, second.Id);
        Assert.Single(_notifications.Published);
        Assert.Single(await _store.ListAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task Each_question_is_published_as_a_question_about_the_session_keyed_by_the_waiting_question()
    {
        _presence.IsAway = true;

        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick, Tags], Ct)).Value).Value;

        Assert.Equal(2, _notifications.Published.Count);

        foreach (var (_, draft) in _notifications.Published)
        {
            Assert.Equal(NotificationKind.Question, draft.Kind);
            Assert.Equal(new NotificationSource("sessions", asked.Id.ToString("D")), draft.Source);
            Assert.Equal(new NotificationSubject("sessions", "session", "session-1"), draft.Subject);
        }

        var single = _notifications.Published[0].Draft;
        Assert.Equal("Database", single.Title);
        Assert.Equal(["SQLite", "Postgres"], single.Answer!.Choices.Select(choice => choice.Label));
        Assert.False(single.Answer.AllowMultiple);
        Assert.NotNull(single.Answer.Open);

        var multiple = _notifications.Published[1].Draft.Answer!;
        Assert.True(multiple.AllowMultiple);
        Assert.Equal(3, multiple.Choices.Count);
    }

    [Fact]
    public async Task A_prose_question_is_an_open_answer_only()
    {
        _presence.IsAway = true;

        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", null, [RelayQuestion.Prose("Shall I merge it?")], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionKind.Prose, asked.Kind);
        var spec = Assert.Single(_notifications.Published).Draft.Answer!;
        Assert.Empty(spec.Choices);
        Assert.NotNull(spec.Open);
    }

    [Fact]
    public async Task Questions_that_are_not_a_dialog_or_one_prose_question_are_refused()
    {
        var refused = await _relay.AskAsync("session-1", null, [Pick], Ct);

        Assert.IsType<Failure>(refused.Value);
        Assert.Empty(await _store.ListAsync(cancellationToken: Ct));
    }

    [Fact]
    public async Task A_dialog_is_answered_once_every_one_of_its_notifications_is()
    {
        _presence.IsAway = true;
        var handler = new SessionValidationAnswers(new LocalDeliverySurfaceLifecycle(Path.GetTempPath(), "m", "PC"), relay: _relay);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick, Tags], Ct)).Value).Value;

        await handler.HandleAnswerAsync(Answer(asked, 1, ["option-1", "option-3"]), Ct);
        Assert.Equal(WaitingQuestionState.Notified, (await _relay.GetAsync(asked.Id, Ct))!.State);

        await handler.HandleAnswerAsync(Answer(asked, 0, [], "MySQL"), Ct);
        var answered = (await _relay.GetAsync(asked.Id, Ct))!;

        Assert.Equal(WaitingQuestionState.Answered, answered.State);
        Assert.Equal([RelayAnswer.Open("MySQL"), new RelayAnswer(["ui", "docs"])], answered.Answers);
    }

    [Fact]
    public async Task A_replayed_answer_changes_nothing()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        var answer = Answer(asked, 0, ["option-2"]);

        Assert.True(await _relay.HandleAnswerAsync(answer, Ct));
        var once = (await _relay.GetAsync(asked.Id, Ct))!;

        Assert.True(await _relay.HandleAnswerAsync(answer, Ct));
        Assert.Equal(once, await _relay.GetAsync(asked.Id, Ct));
    }

    [Fact]
    public async Task An_answer_accepted_for_a_dialog_is_a_pending_delivery_even_right_after_a_get_answer()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        await _relay.WaitAsync(asked.Id, TimeSpan.Zero, Ct);
        await _relay.HandleAnswerAsync(Answer(asked, 0, ["option-1"]), Ct);

        var answered = (await _relay.GetAsync(asked.Id, Ct))!;
        Assert.Equal(WaitingQuestionState.Answered, answered.State);
        Assert.Equal(AnswerDeliveryState.Pending, answered.Delivery);
    }

    [Fact]
    public async Task Answered_in_the_session_after_Backlog_answered()
    {
        // Given a question dialog open in the session, answered on the phone, whose delivery is still Pending
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.HandleAnswerAsync(Answer(asked, 0, ["option-1"]), Ct);
        Assert.Equal(AnswerDeliveryState.Pending, (await _relay.GetAsync(asked.Id, Ct))!.Delivery);

        // When the person answers the dialog in the session
        var closed = await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.AnsweredInSession, [new RelayAnswer(["Postgres"])], Ct);

        // Then the question stays Answered with the phone's answers
        // And no delivery is sent to the session
        var ok = Assert.IsType<Ok<WaitingQuestion>>(closed.Value);
        Assert.Equal(WaitingQuestionState.Answered, ok.Value.State);
        Assert.Null(ok.Value.Delivery);
        Assert.Equal([new RelayAnswer(["SQLite"])], ok.Value.Answers);
        Assert.Empty(_notifications.ClosedById);
        Assert.Empty(WaitingQuestions.DueDeliveries(await _store.ListAsync(cancellationToken: Ct), _clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_delivered_answer_is_not_withdrawn_by_an_answer_in_the_session()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.HandleAnswerAsync(Answer(asked, 0, ["option-1"]), Ct);
        await _store.ChangeAsync(asked.Id, held => WaitingQuestions.ClaimDelivery(held, "manager-1", Noon), Ct);
        await _store.ChangeAsync(asked.Id, held => WaitingQuestions.MarkDelivered(held, "manager-1", Noon), Ct);

        var refused = await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.AnsweredInSession, [new RelayAnswer(["Postgres"])], Ct);

        Assert.Equal("relay.already_ended", Assert.IsType<Failure>(refused.Value).Error.Code);
        Assert.Equal(AnswerDeliveryState.Delivered, (await _relay.GetAsync(asked.Id, Ct))!.Delivery);
    }

    [Fact]
    public async Task The_session_ending_withdraws_the_undelivered_answers_of_its_questions()
    {
        _presence.IsAway = true;
        var answered = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.HandleAnswerAsync(Answer(answered, 0, ["option-1"]), Ct);
        var open = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_2", [Pick], Ct)).Value).Value;
        var other = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-2", "toolu_3", [Pick], Ct)).Value).Value;
        await _relay.HandleAnswerAsync(Answer(other, 0, ["option-1"]), Ct);

        Assert.Equal(1, await _relay.CloseForSessionAsync("session-1", Ct));

        var withdrawn = (await _relay.GetAsync(answered.Id, Ct))!;
        Assert.Equal(WaitingQuestionState.Answered, withdrawn.State);
        Assert.Null(withdrawn.Delivery);
        Assert.Equal(WaitingQuestionState.Closed, (await _relay.GetAsync(open.Id, Ct))!.State);
        Assert.Equal(AnswerDeliveryState.Pending, (await _relay.GetAsync(other.Id, Ct))!.Delivery);
        Assert.Equal([(open.NotificationIds[0], "Session archived")], _notifications.ClosedById);
    }

    [Fact]
    public async Task A_held_wait_is_not_released_by_a_withdrawal_it_does_not_wait_on()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.HandleAnswerAsync(Answer(asked, 0, ["option-1"]), Ct);
        await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.SessionEnded, null, Ct);

        var held = await _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), Ct);

        Assert.Equal(WaitingQuestionState.Answered, held!.State);
        Assert.Null(held.Delivery);
    }

    [Fact]
    public async Task An_answer_to_an_escalated_dialog_becomes_a_pending_delivery()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        _clock.Advance(NotifyAfter);
        await _relay.EscalateDueAsync(Ct);

        await _relay.HandleAnswerAsync(Answer((await _relay.GetAsync(asked.Id, Ct))!, 0, ["option-1"]), Ct);

        Assert.Equal(AnswerDeliveryState.Pending, (await _relay.GetAsync(asked.Id, Ct))!.Delivery);
    }

    [Fact]
    public async Task Answered_in_the_session_closes_its_notifications_with_the_answers()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick, Tags], Ct)).Value).Value;

        var closed = await _relay.CloseAsync(
            asked.Id,
            WaitingQuestionCloseReason.AnsweredInSession,
            [new RelayAnswer(["SQLite"]), new RelayAnswer(["ui", "api"])],
            Ct);

        var ok = Assert.IsType<Ok<WaitingQuestion>>(closed.Value);
        Assert.Equal(WaitingQuestionState.Answered, ok.Value.State);
        Assert.Null(ok.Value.Delivery);
        Assert.Equal(
            [(asked.NotificationIds[0], "Answered in the session: SQLite"), (asked.NotificationIds[1], "Answered in the session: ui, api")],
            _notifications.ClosedById);
    }

    [Theory]
    [InlineData(WaitingQuestionCloseReason.TimedOut, "The question timed out in the session")]
    [InlineData(WaitingQuestionCloseReason.SessionEnded, "Session archived")]
    public async Task Timed_out_or_session_ended_closes_its_notifications(WaitingQuestionCloseReason reason, string because)
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        var closed = await _relay.CloseAsync(asked.Id, reason, null, Ct);

        var ok = Assert.IsType<Ok<WaitingQuestion>>(closed.Value);
        Assert.Equal(WaitingQuestionState.Closed, ok.Value.State);
        Assert.Equal(reason, ok.Value.CloseReason);
        Assert.Equal([(asked.NotificationIds[0], because)], _notifications.ClosedById);
        Assert.IsType<Failure>((await _relay.CloseAsync(asked.Id, reason, null, Ct)).Value);
    }

    [Fact]
    public async Task An_open_question_makes_a_live_session_waiting()
    {
        await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct);
        var running = Session("session-1", AgentSessionState.Running);
        var other = Session("session-2", AgentSessionState.Running);
        var source = new WaitingSessionSource(new StubSessionSource(running, other), () => _relay);

        var catalog = await source.GetSessionsAsync(Ct);

        Assert.Equal(AgentSessionState.Waiting, catalog.Sessions.Single(s => s.Id == "session-1").State);
        Assert.Equal(AgentSessionState.Running, catalog.Sessions.Single(s => s.Id == "session-2").State);
    }

    [Fact]
    public async Task A_finished_idle_session_keeps_its_question_open()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", null, [RelayQuestion.Prose("Merge it?")], Ct)).Value).Value;
        var idle = new WaitingSessionSource(new StubSessionSource(Session("session-1", AgentSessionState.Finished)), () => _relay);

        Assert.Equal(AgentSessionState.Finished, (await idle.GetSessionsAsync(Ct)).Sessions[0].State);
        Assert.True((await _relay.GetAsync(asked.Id, Ct))!.IsOpen);
    }

    [Fact]
    public async Task Archiving_the_session_closes_its_questions_as_session_ended()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        var open = Session("session-1", AgentSessionState.Running) with { Archived = false };
        var watching = new StubSessionSource(open);
        var source = new SessionEndWatchingSource(watching, () => _notifications, relay: () => _relay);

        await source.GetSessionsAsync(Ct);
        watching.Sessions = [open with { Archived = true }];
        await source.GetSessionsAsync(Ct);

        var closed = (await _relay.GetAsync(asked.Id, Ct))!;
        Assert.Equal(WaitingQuestionState.Closed, closed.State);
        Assert.Equal(WaitingQuestionCloseReason.SessionEnded, closed.CloseReason);
        Assert.Equal([(asked.NotificationIds[0], "Session archived")], _notifications.ClosedById);
    }

    [Fact]
    public async Task The_flag_is_off()
    {
        // Given the notifications flag is off, with the person away so a relay that was on
        // would publish at once
        _presence.IsAway = true;
        var off = new QuestionRelay(_store, _presence, () => NotifyAfter, () => _notifications, _clock, available: () => false);

        // When a session's hook calls ask with its session id, and the escalation sweeps
        var asked = await off.AskAsync("session-1", "toolu_1", [Pick], Ct);
        var escalated = await off.EscalateDueAsync(Ct);

        // Then ask answers that notifications are not available, and nothing is registered or published
        var error = Assert.IsType<Failure>(asked.Value).Error;
        Assert.Equal("notifications.not_available", error.Code);
        Assert.Empty(await _store.ListAsync(cancellationToken: Ct));
        Assert.Equal(0, escalated);
        Assert.Empty(_notifications.Published);
        // And the session asks in place: the hook's part, linked beside this test as
        // AskBacklogScriptTests.Pre_lets_the_dialog_open_when_ask_is_refused
    }

    // --- The relay requirements, case by case ----------------------------------------------

    /// <summary>A relay over the real presence rule, reading <paramref name="input"/>, with
    /// the default ten minutes "away after".</summary>
    private QuestionRelay Relay(Input input) =>
        new(_store, new Presence(input, new SessionPrompts(_clock), () => PresenceSettings.Default.AwayAfter, _clock), () => NotifyAfter, () => _notifications, _clock);

    private static readonly RelayQuestion Prose = RelayQuestion.Prose("Should the cache live beside the database?");

    [Fact]
    public async Task The_person_left_the_desk()
    {
        // Given no input on the desktop for 12 minutes
        var relay = Relay(new Input { LastInputAt = Noon - TimeSpan.FromMinutes(12) });

        // When a Claude session asks a question through ask
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", null, [Prose], Ct)).Value).Value;

        // Then the question is Notified
        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        // And a notification about the session is published
        var (_, draft) = Assert.Single(_notifications.Published);
        Assert.Equal(new NotificationSubject("sessions", "session", "session-1"), draft.Subject);
        // And ask answers the route backlog
        Assert.Equal(WaitingQuestionRoute.Backlog, asked.Route);
    }

    [Fact]
    public async Task The_screen_is_locked()
    {
        // Given the screen of the desktop is locked
        var relay = Relay(new Input { LastInputAt = Noon, IsScreenLocked = true });

        // When a session asks a question
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", null, [Prose], Ct)).Value).Value;

        // Then the question is Notified at once
        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task Answered_in_time()
    {
        // Given the person typed a minute ago and a session opens a question dialog
        var relay = Relay(new Input { LastInputAt = Noon - TimeSpan.FromMinutes(1) });
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        // When the person answers the dialog after five minutes, and the escalation's time
        // comes around after it
        _clock.Advance(TimeSpan.FromMinutes(5));
        await relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.AnsweredInSession, [new RelayAnswer(["SQLite"])], Ct);
        _clock.Advance(NotifyAfter);
        await relay.EscalateDueAsync(Ct);

        // Then the question is Answered
        Assert.Equal(WaitingQuestionState.Answered, (await relay.GetAsync(asked.Id, Ct))!.State);
        // And nothing is published
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task Left_open()
    {
        // Given the person typed a minute ago and a session asks in prose
        var relay = Relay(new Input { LastInputAt = Noon - TimeSpan.FromMinutes(1) });
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", null, [Prose], Ct)).Value).Value;
        Assert.Equal(WaitingQuestionState.InSession, asked.State);

        // When 15 minutes pass with no answer
        using var escalation = new QuestionRelayEscalation(relay, _clock);
        _clock.Advance(TimeSpan.FromMinutes(15));
        await escalation.Idle;

        // Then the question is Notified and a notification about the session is published
        Assert.Equal(WaitingQuestionState.Notified, (await relay.GetAsync(asked.Id, Ct))!.State);
        var (_, draft) = Assert.Single(_notifications.Published);
        Assert.Equal(new NotificationSubject("sessions", "session", "session-1"), draft.Subject);
    }

    [Fact]
    public async Task Back_at_the_desk()
    {
        // Given a question was Notified while the person was away
        var input = new Input { LastInputAt = Noon - TimeSpan.FromMinutes(12) };
        var relay = Relay(input);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", null, [Prose], Ct)).Value).Value;
        Assert.Equal(WaitingQuestionState.Notified, asked.State);

        // When the person moves the mouse and opens Backlog
        _clock.Advance(TimeSpan.FromMinutes(1));
        input.LastInputAt = _clock.GetUtcNow();
        await relay.EscalateDueAsync(Ct);
        var opened = await relay.GetAsync(asked.Id, Ct);

        // Then the question stays Notified and its notification stays Open
        Assert.Equal(WaitingQuestionState.Notified, opened!.State);
        Assert.Empty(_notifications.ClosedById);
        Assert.Empty(_notifications.Closed);
    }

    [Fact]
    public async Task Answered_at_the_desk_after_it_was_notified()
    {
        // Given a Notified prose question
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", null, [Prose], Ct)).Value).Value;
        Assert.Equal(WaitingQuestionState.Notified, asked.State);

        // When the person types the answer into the session
        var closed = await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.AnsweredInSession, [RelayAnswer.Open("Yes, beside it")], Ct);

        // Then the question is Answered
        var ok = Assert.IsType<Ok<WaitingQuestion>>(closed.Value);
        Assert.Equal(WaitingQuestionState.Answered, ok.Value.State);
        // And its notification closes showing it was answered in the session
        Assert.Equal([(asked.NotificationIds[0], "Answered in the session: Yes, beside it")], _notifications.ClosedById);
        // And no delivery is made
        Assert.Null(ok.Value.Delivery);
        Assert.Empty(WaitingQuestions.DueDeliveries(await _store.ListAsync(cancellationToken: Ct), _clock.GetUtcNow()));
    }

    [Fact]
    public async Task Asked_while_away()
    {
        // Given the person is away
        var relay = Relay(new Input { LastInputAt = Noon - TimeSpan.FromMinutes(12) });

        // When a session opens a question dialog with two questions and its hook registers them through ask
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await relay.AskAsync("session-1", "toolu_1", [Pick, Tags], Ct)).Value).Value;

        // Then the dialog opens in the session (the hook's part: AskBacklogScriptTests)
        // And the question is Notified with one notification per question
        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        Assert.Equal(2, asked.NotificationIds.Count);
        Assert.Equal(2, _notifications.Published.Count);
    }

    /// <summary>The platform's input reading, set by the test.</summary>
    private sealed class Input : IInputActivity
    {
        public DateTimeOffset? LastInputAt { get; set; }

        public bool IsScreenLocked { get; set; }
    }

    [Fact]
    public async Task A_publish_notifications_refuses_is_held_and_tried_again_after_the_delay()
    {
        _presence.IsAway = true;
        var refusing = new RefusingNotifications();
        var relay = new QuestionRelay(_store, _presence, () => NotifyAfter, () => refusing.AsPublishing(), _clock);

        var asked = await relay.AskAsync("session-1", "toolu_1", [Pick], Ct);

        Assert.IsType<Failure>(asked.Value);
        var held = Assert.Single(await _store.ListAsync(cancellationToken: Ct));
        Assert.Equal(WaitingQuestionState.InSession, held.State);
        Assert.Equal(Noon + NotifyAfter, held.EscalateAt);

        _clock.Advance(QuestionRelayEscalation.Interval);
        Assert.Equal(0, await relay.EscalateDueAsync(Ct));
        Assert.Equal(1, refusing.Attempts);

        _clock.Advance(NotifyAfter);
        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));
    }

    [Fact]
    public async Task An_answer_that_outruns_its_publish_is_left_for_the_replay()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        var early = new NotificationAnswer(Guid.NewGuid(), new NotificationSource("sessions", asked.Id.ToString("D")), Guid.NewGuid(), Guid.NewGuid(), ["option-1"], null, Noon);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _relay.HandleAnswerAsync(early, Ct));
    }

    [Fact]
    public async Task A_personal_validation_answer_is_not_the_relays()
    {
        var validation = new NotificationAnswer(Guid.NewGuid(), new NotificationSource("sessions", "run-1@D:\\w"), Guid.NewGuid(), Guid.NewGuid(), ["approve"], null, Noon);

        Assert.False(await _relay.HandleAnswerAsync(validation, Ct));
    }

    [Fact]
    public async Task A_held_wait_is_released_the_moment_the_last_answer_is_accepted()
    {
        _presence.IsAway = true;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick, Tags], Ct)).Value).Value;

        var held = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), Ct);
        Assert.False(held.IsCompleted, "The wait holds while the question is open.");

        await _relay.HandleAnswerAsync(Answer(asked, 1, ["option-2"]), Ct);
        Assert.False(held.IsCompleted, "One of two answers leaves the dialog open.");

        await _relay.HandleAnswerAsync(Answer(asked, 0, ["option-1"]), Ct);
        var released = await held;

        Assert.Equal(WaitingQuestionState.Answered, released!.State);
        Assert.Equal(AnswerDeliveryState.Pending, released.Delivery);
    }

    [Fact]
    public async Task A_held_wait_is_released_by_a_close()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        var held = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), Ct);
        Assert.False(held.IsCompleted);

        await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.TimedOut, cancellationToken: Ct);

        Assert.Equal(WaitingQuestionState.Closed, (await held)!.State);
    }

    [Fact]
    public async Task A_held_wait_answers_the_open_question_once_it_runs_out()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        var held = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(30), Ct);

        _clock.Advance(TimeSpan.FromSeconds(29));
        Assert.False(held.IsCompleted);

        _clock.Advance(TimeSpan.FromSeconds(1));
        var open = await held;

        Assert.True(open!.IsOpen);
        Assert.Equal(asked, open);
    }

    [Fact]
    public async Task A_wait_on_a_question_already_ended_or_unknown_answers_at_once()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.SessionEnded, cancellationToken: Ct);

        var ended = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), Ct);
        var unknown = _relay.WaitAsync(Guid.NewGuid(), TimeSpan.FromSeconds(55), Ct);

        Assert.True(ended.IsCompleted && unknown.IsCompleted, "Neither waits on a question that cannot change.");
        Assert.Equal(WaitingQuestionState.Closed, (await ended)!.State);
        Assert.Null(await unknown);
    }

    [Fact]
    public async Task A_cancelled_wait_leaves_the_next_wait_to_be_released()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;
        using var cancel = new CancellationTokenSource();

        var cancelled = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        var held = _relay.WaitAsync(asked.Id, TimeSpan.FromSeconds(55), Ct);
        await _relay.CloseAsync(asked.Id, WaitingQuestionCloseReason.TimedOut, cancellationToken: Ct);

        Assert.Equal(WaitingQuestionState.Closed, (await held)!.State);
    }

    [Fact]
    public async Task The_port_answers_a_refusal_with_its_code()
    {
        IQuestionRelay port = _relay;

        var refused = await port.AskAsync("session-1", null, [Pick], Ct);

        Assert.False(refused.Succeeded);
        Assert.Equal("relay.questions_invalid", refused.Code);
        Assert.Null(await port.FindAsync(Guid.NewGuid(), Ct));
    }

    private NotificationAnswer Answer(WaitingQuestion question, int index, IReadOnlyList<string> choices, string? text = null) =>
        new(question.NotificationIds[index], new NotificationSource("sessions", question.Id.ToString("D")), Guid.NewGuid(), Guid.NewGuid(), choices, text, _clock.GetUtcNow());

    private static AgentSession Session(string id, AgentSessionState state) =>
        new(id, AgentSessionKind.Claude, "machine", "PC", id, @"D:\work", null, null, Noon, Noon, state, null, AgentSessionOrigin.Local);

    private QuestionRelay Relay(IAgentSessionSource source) =>
        new(_store, _presence, () => NotifyAfter, () => _notifications, _clock, sessions: () => source);

    private static AgentSession Known(string id) =>
        Session(id, AgentSessionState.Running) with { Title = "Notification titles", ResolvedRepository = "JSdotNet/Backlog" };

    private sealed class FakePresence : IPresence
    {
        public bool IsAway { get; set; }

        public DateTimeOffset? LastInputAt => null;

        public DateTimeOffset? LastPromptAt(string sessionId) => null;
    }

    // Differs from StubSessionSource: never answers.
    private sealed class HangingSource : IAgentSessionSource
    {
        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            new TaskCompletionSource<AgentSessionCatalog>().Task;
    }

    // Differs from StubSessionSource: throws, the way an unreadable profile does.
    private sealed class ThrowingSource : IAgentSessionSource
    {
        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default) =>
            throw new IOException("The profile could not be read.");
    }

    /// <summary>Notifications whose publish holds until <see cref="Release"/>, so a test can
    /// race a second publisher against one still publishing.</summary>
    // Differs from RecordingNotifications: holds each publish until the test releases it.
    private sealed class GatedNotifications : IPublishingDouble
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _attempts;

        public Task Entered => _entered.Task;

        public int Attempts => Volatile.Read(ref _attempts);

        public void Release() => _gate.TrySetResult();

        public async Task<JSdotNet.Results.Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _attempts);
            _entered.TrySetResult();
            await _gate.Task.WaitAsync(cancellationToken);
            return JSdotNet.Results.Result.Success(Guid.NewGuid());
        }

        public Task<JSdotNet.Results.Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success());

        public Task<JSdotNet.Results.Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success(0));

        public Task<JSdotNet.Results.Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success<NotificationAnswer?>(null));
    }

    // Differs from RecordingNotifications: refuses every publish and counts the attempts.
    private sealed class RefusingNotifications : IPublishingDouble
    {
        public int Attempts { get; private set; }

        public Task<JSdotNet.Results.Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default)
        {
            Attempts++;
            return Task.FromResult(JSdotNet.Results.Result.Failure<Guid>(
                JSdotNet.Results.Error.Unexpected("notifications.not_available", "off")));
        }

        public Task<JSdotNet.Results.Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success());

        public Task<JSdotNet.Results.Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success(0));

        public Task<JSdotNet.Results.Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(JSdotNet.Results.Result.Success<NotificationAnswer?>(null));
    }
}
