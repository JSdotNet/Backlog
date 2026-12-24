using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel.Handlers;
using System.Security.Claims;

using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;
using JSdotNet.Results;

using ModelContextProtocol;

namespace Backlog.Modules.Notifications.UnitTests.Mcp;

/// <summary>
/// <c>list_needs_you</c> and <c>answer_question</c>, the herdr mods' read of the questions waiting
/// on the person and their answer to one (local ADR 0093 §11): the list holds the open questions
/// alone, newest first, with how each may be answered; the answer goes to the notification centre
/// as given, and the centre's refusal reaches the caller with its code.
/// </summary>
public sealed class NeedsYouToolsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_list_holds_only_the_open_questions_newest_first_with_their_answer_spec()
    {
        var older = Question("Merge it?", Noon.AddHours(-2));
        var newer = Question("Which name?", Noon.AddHours(-1)) with
        {
            AnswerSpec = new AnswerSpec(
                [new AnswerChoice("a", "Alpha"), new AnswerChoice("other", "Other", TakesText: true)],
                AllowMultiple: false,
                Open: new OpenAnswer(),
                Note: new OpenAnswer()),
        };
        var answered = Question("Done already?", Noon) with { State = NotificationState.Answered };
        var alert = Question("FYI", Noon) with { Kind = NotificationKind.Alert, AnswerSpec = null };
        var centre = new FakeCentre(older, answered, newer, alert);

        var payload = await new NeedsYouUnderTest(centre).ListNeedsYouAsync(cancellationToken: Cancellation);

        Assert.Equal([newer.Id, older.Id], payload.Questions.Select(question => question.Id));

        var first = payload.Questions[0];
        Assert.Equal("Which name?", first.Title);
        Assert.Equal("summary", first.Summary);
        Assert.Equal("sessions", first.SourceContext);
        Assert.Equal(new NeedsYouSubjectPayload("sessions", "session", "sess-1"), first.Subject);
        Assert.Equal(Noon.AddHours(-1), first.CreatedAt);
        Assert.NotNull(first.Answer);
        Assert.Equal(
            [new NeedsYouChoicePayload("a", "Alpha", false), new NeedsYouChoicePayload("other", "Other", true)],
            first.Answer.Choices);
        Assert.True(first.Answer.TakesText);
        Assert.True(first.Answer.TakesNote);
        Assert.False(first.Answer.AllowMultiple);
    }

    /// <summary>Narrowed to one repository (local ADR 0094 §16), the list holds only the questions
    /// the host places in it, matched without regard to case; with no reader composed it holds none.</summary>
    [Fact]
    public async Task A_list_narrowed_to_a_repository_holds_only_its_questions()
    {
        var mine = Question("Mine?", Noon);
        var theirs = Question("Theirs?", Noon.AddMinutes(-1));
        var nowhere = Question("Nowhere?", Noon.AddMinutes(-2));
        var centre = new FakeCentre(mine, theirs, nowhere);
        var reader = new PlacedQuestions(new Dictionary<Guid, string> { [mine.Id] = "JSdotNet/Backlog", [theirs.Id] = "JSdotNet/Fincent" });

        var narrowed = await new NeedsYouUnderTest(centre, reader).ListNeedsYouAsync("jsdotnet/backlog", Cancellation);
        var all = await new NeedsYouUnderTest(centre, reader).ListNeedsYouAsync(cancellationToken: Cancellation);
        var unread = await new NeedsYouUnderTest(centre).ListNeedsYouAsync("JSdotNet/Backlog", Cancellation);

        Assert.Equal([mine.Id], narrowed.Questions.Select(question => question.Id));
        Assert.Equal(3, all.Questions.Count);
        Assert.Empty(unread.Questions);
    }

    /// <summary>A question Backlog still holds for the repository's project manager (local ADR
    /// 0094 §17) is listed first in that repository's list, marked held until it is published,
    /// and never in another repository's or the unnarrowed list.</summary>
    [Fact]
    public async Task A_list_narrowed_to_a_repository_holds_its_sessions_held_questions_marked_held()
    {
        var published = Question("Published?", Noon);
        var mine = Held("sess-mine");
        var theirs = Held("sess-theirs");
        var reader = new PlacedQuestions(new Dictionary<Guid, string> { [published.Id] = "JSdotNet/Backlog" })
        {
            Sessions = { ["sess-mine"] = "JSdotNet/Backlog", ["sess-theirs"] = "JSdotNet/Fincent" },
        };
        var tools = new NeedsYouUnderTest(new FakeCentre(published), reader, new FakeHeld(mine, theirs));

        var narrowed = await tools.ListForAsync("JSdotNet/Backlog", Manager, Cancellation);
        var all = await tools.ListForAsync(null, Manager, Cancellation);
        var anyoneElse = await tools.ListNeedsYouAsync("JSdotNet/Backlog", Cancellation);

        Assert.Equal([published.Id], anyoneElse.Questions.Select(question => question.Id));
        Assert.Equal([mine.Id, published.Id], narrowed.Questions.Select(question => question.Id));
        Assert.True(narrowed.Questions[0].Held);
        Assert.Equal(mine.HeldUntil, narrowed.Questions[0].HeldUntil);
        Assert.False(narrowed.Questions[1].Held);
        Assert.Equal([published.Id], all.Questions.Select(question => question.Id));
    }

    /// <summary>Each question says which repository it belongs to, as the host places it, so a
    /// caller can group them; one the host cannot place carries none, never a guess.</summary>
    [Fact]
    public async Task A_question_says_which_repository_it_belongs_to_when_the_host_knows()
    {
        var known = Question("Known?", Noon);
        var unknown = Question("JSdotNet/Backlog or not?", Noon.AddMinutes(-1));
        var reader = new PlacedQuestions(new Dictionary<Guid, string> { [known.Id] = "JSdotNet/Backlog" });
        var tools = new NeedsYouUnderTest(new FakeCentre(known, unknown), reader);

        var all = await tools.ListNeedsYouAsync(cancellationToken: Cancellation);
        var narrowed = await tools.ListNeedsYouAsync("JSdotNet/Backlog", Cancellation);

        Assert.Equal([known.Id, unknown.Id], all.Questions.Select(question => question.Id));
        Assert.Equal("JSdotNet/Backlog", all.Questions[0].Repository);
        Assert.Null(all.Questions[1].Repository);
        Assert.Equal("JSdotNet/Backlog", Assert.Single(narrowed.Questions).Repository);
    }

    [Fact]
    public async Task A_held_question_says_which_repository_its_session_runs_in()
    {
        var mine = Held("sess-mine");
        var reader = new PlacedQuestions(new Dictionary<Guid, string>()) { Sessions = { ["sess-mine"] = "JSdotNet/Backlog" } };
        var tools = new NeedsYouUnderTest(new FakeCentre(), reader, new FakeHeld(mine));

        var narrowed = await tools.ListForAsync("jsdotnet/backlog", Manager, Cancellation);

        var held = Assert.Single(narrowed.Questions);
        Assert.True(held.Held);
        Assert.Equal("JSdotNet/Backlog", held.Repository);
    }

    [Fact]
    public async Task Without_a_reader_no_question_names_a_repository()
    {
        var question = Question("Merge it?", Noon);

        var payload = await new NeedsYouUnderTest(new FakeCentre(question)).ListNeedsYouAsync(cancellationToken: Cancellation);

        Assert.Null(Assert.Single(payload.Questions).Repository);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(payload.Questions[0]);
        Assert.False(json.TryGetProperty(nameof(NeedsYouPayload.Repository), out _));
    }

    /// <summary>A read that fails leaves that one question without a repository; the list still
    /// answers, in its order, and a narrowed list leaves the question out as it did.</summary>
    [Fact]
    public async Task A_question_whose_repository_cannot_be_read_does_not_fail_the_list()
    {
        var known = Question("Known?", Noon);
        var broken = Question("Broken?", Noon.AddMinutes(-1));
        var reader = new PlacedQuestions(new Dictionary<Guid, string> { [known.Id] = "JSdotNet/Backlog" }) { Failing = { broken.Id } };
        var tools = new NeedsYouUnderTest(new FakeCentre(known, broken), reader);

        var all = await tools.ListNeedsYouAsync(cancellationToken: Cancellation);
        var narrowed = await tools.ListNeedsYouAsync("JSdotNet/Backlog", Cancellation);

        Assert.Equal([known.Id, broken.Id], all.Questions.Select(question => question.Id));
        Assert.Null(all.Questions[1].Repository);
        Assert.Equal([known.Id], narrowed.Questions.Select(question => question.Id));
    }

    [Fact]
    public async Task A_held_question_is_answered_where_it_is_held_and_the_centre_is_not_asked()
    {
        var held = Held("sess-mine");
        var centre = new FakeCentre();
        var holding = new FakeHeld(held);

        var payload = await new NeedsYouUnderTest(centre, held: holding).AnswerForAsync(held.Id, ["option-1"], null, "The plan says so.", Manager, Cancellation);

        Assert.Equal(held.Id, payload.Id);
        Assert.Equal(["option-1"], payload.Choices);
        Assert.Equal([(held.Id, "The plan says so.")], holding.Answered);
        Assert.Empty(centre.Answers);
    }

    /// <summary>Only a project manager's grant answers a held question: any other caller answers
    /// through the centre as before, which holds no such question.</summary>
    [Fact]
    public async Task A_caller_that_is_no_project_manager_never_answers_a_held_question()
    {
        var held = Held("sess-mine");
        var holding = new FakeHeld(held);
        var centre = new FakeCentre();

        await new NeedsYouUnderTest(centre, held: holding).AnswerQuestionAsync(held.Id, ["option-1"], cancellationToken: Cancellation);

        Assert.Empty(holding.Answered);
        Assert.Single(centre.Answers);
    }

    /// <summary>A project manager is asked first for one tick (local ADR 0094 §17): a question
    /// Backlog no longer holds for it — published to the person, its hold ended — is refused,
    /// saying to pass it on, and the centre is never asked.</summary>
    [Fact]
    public async Task A_project_manager_never_answers_a_question_that_has_gone_to_the_person()
    {
        var question = Question("Merge it?", Noon);
        var centre = new FakeCentre(question);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            new NeedsYouUnderTest(centre, held: new FakeHeld()).AnswerForAsync(question.Id, ["a"], null, null, Manager, Cancellation));

        Assert.Contains("relay.hold_ended", failure.Message, StringComparison.Ordinal);
        Assert.Contains("pass it on to the person", failure.Message, StringComparison.Ordinal);
        Assert.Empty(centre.Answers);
    }

    [Fact]
    public async Task A_question_not_held_is_answered_through_the_centre()
    {
        var question = Question("Merge it?", Noon);
        var centre = new FakeCentre(question);

        await new NeedsYouUnderTest(centre, held: new FakeHeld()).AnswerQuestionAsync(question.Id, ["a"], cancellationToken: Cancellation);

        Assert.Single(centre.Answers);
    }

    [Fact]
    public async Task A_question_carries_its_evidence_severity_and_origin_for_the_answer_card()
    {
        var question = Question("Merge it?", Noon) with
        {
            Severity = NotificationSeverity.Warning,
            BodyMarkdown = "## Evidence\n\nThe build is green.",
            Origin = new NotificationOrigin("Claude Code", "maatschappelijke-pas"),
        };
        var plain = Question("Which name?", Noon.AddHours(-1));

        var payload = await new NeedsYouUnderTest(new FakeCentre(question, plain)).ListNeedsYouAsync(cancellationToken: Cancellation);

        var first = payload.Questions[0];
        Assert.Equal("## Evidence\n\nThe build is green.", first.BodyMarkdown);
        Assert.Equal("warning", first.Severity);
        Assert.Equal(new NeedsYouOriginPayload("Claude Code", "maatschappelijke-pas"), first.Origin);
        Assert.Equal("info", payload.Questions[1].Severity);
        Assert.Null(payload.Questions[1].Origin);
    }

    [Fact]
    public async Task An_answer_is_handed_to_the_centre_as_given_and_answers_what_it_accepted()
    {
        var question = Question("Which name?", Noon);
        var centre = new FakeCentre(question);

        var payload = await new NeedsYouUnderTest(centre).AnswerQuestionAsync(question.Id, ["other"], "Gamma", "because", cancellationToken: Cancellation);

        var asked = Assert.Single(centre.Answers);
        Assert.Equal(question.Id, asked.Id);
        Assert.Equal(["other"], asked.ChoiceIds);
        Assert.Equal("Gamma", asked.Text);
        Assert.Equal("because", asked.Note);
        Assert.Equal(question.Id, payload.Id);
        Assert.Equal(["other"], payload.Choices);
        Assert.Equal("Gamma", payload.Text);
        Assert.Equal("because", payload.Note);
    }

    [Fact]
    public async Task An_answer_with_no_choices_hands_the_centre_an_empty_list()
    {
        var question = Question("Why?", Noon);
        var centre = new FakeCentre(question);

        await new NeedsYouUnderTest(centre).AnswerQuestionAsync(question.Id, text: "Because", cancellationToken: Cancellation);

        Assert.Empty(Assert.Single(centre.Answers).ChoiceIds);
    }

    [Fact]
    public async Task The_centre_s_refusal_reaches_the_caller_with_its_code()
    {
        var question = Question("Merge it?", Noon);
        var centre = new FakeCentre(question) { Refusal = NotificationsErrors.AlreadyAnswered() };

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            new NeedsYouUnderTest(centre).AnswerQuestionAsync(question.Id, ["a"], cancellationToken: Cancellation));

        // Coded by its rule inside the context, published under the code the tool always answered with.
        Assert.Equal("notification.already_answered: The question is already answered.", failure.Message);
    }

    [Fact]
    public async Task Without_a_centre_both_tools_refuse_as_not_available()
    {
        var tools = new NeedsYouUnderTest(new FakeCentre(), role: NotificationsRole.Viewer);

        var list = await Assert.ThrowsAsync<McpException>(() => tools.ListNeedsYouAsync(cancellationToken: Cancellation));
        var answer = await Assert.ThrowsAsync<McpException>(() => tools.AnswerQuestionAsync(Guid.NewGuid(), ["a"], cancellationToken: Cancellation));

        Assert.Contains("notifications.not_available", list.Message, StringComparison.Ordinal);
        Assert.Contains("notifications.not_available", answer.Message, StringComparison.Ordinal);
    }

    private static NotificationView Question(string title, DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new NotificationSource("sessions", "key-" + title),
            new NotificationSubject("sessions", "session", "sess-1"),
            NotificationKind.Question,
            NotificationSeverity.Info,
            title,
            "summary",
            "body",
            new AnswerSpec([new AnswerChoice("a", "Alpha")]),
            DeepLink: null,
            IsPrivate: false,
            createdAt,
            NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);

    /// <summary>The owner's centre: lists what it was given, records every answer, and accepts
    /// each unless told to refuse.</summary>
    private sealed class PlacedQuestions(IReadOnlyDictionary<Guid, string> placed) : IQuestionRepositoryReader
    {
        public Dictionary<string, string> Sessions { get; } = new(StringComparer.Ordinal);

        public HashSet<Guid> Failing { get; } = [];

        public Task<string?> RepositoryOfAsync(NotificationView question, CancellationToken cancellationToken = default) =>
            Failing.Contains(question.Id)
                ? throw new InvalidOperationException("The source could not be read.")
                : Task.FromResult(placed.GetValueOrDefault(question.Id));

        public Task<string?> RepositoryOfSessionAsync(string? sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(sessionId is null ? null : Sessions.GetValueOrDefault(sessionId));
    }

    /// <summary>A project manager's grant, bound to its repository.</summary>
    private static readonly ClaimsPrincipal Manager =
        new(new ClaimsIdentity([new Claim(McpGrantClaims.Repository, "JSdotNet/Backlog")], "grant"));

    private static HeldQuestion Held(string session) => new(
        Guid.NewGuid(), session, "A session asks", "Which database?", "Which database?", Noon.AddMinutes(-1), Noon.AddMinutes(4),
        new AnswerSpec([new AnswerChoice("option-1", "SQLite")]),
        new NotificationSource("sessions", Guid.NewGuid().ToString("D")),
        new NotificationSubject("sessions", "session", session),
        new NotificationOrigin("Claude Code", Via: "Agent session"));

    /// <summary>Questions held for a project manager: lists what it was given and takes an
    /// answer to any of them.</summary>
    private sealed class FakeHeld(params HeldQuestion[] held) : IHeldQuestions
    {
        public List<(Guid Id, string? Note)> Answered { get; } = [];

        public Task<IReadOnlyList<HeldQuestion>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<HeldQuestion>>(held);

        public Task<Result<HeldAnswer>?> AnswerAsync(Guid id, IReadOnlyList<string> choiceIds, string? text, string? note = null, CancellationToken cancellationToken = default)
        {
            if (held.All(question => question.Id != id)) return Task.FromResult<Result<HeldAnswer>?>(null);

            Answered.Add((id, note));
            return Task.FromResult<Result<HeldAnswer>?>(new HeldAnswer(id, choiceIds, text, note, Noon));
        }
    }

    private sealed class FakeCentre(params NotificationView[] views) :
        IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>>,
        ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>>
    {
        public Task<IReadOnlyList<NotificationView>> Handle(ListNotifications.Query query, CancellationToken cancellationToken = default) =>
            ListAsync(cancellationToken);

        public Task<Result<NotificationAnswer>> Handle(AnswerNotification.Command command, CancellationToken cancellationToken = default) =>
            AnswerAsync(command.NotificationId, command.ChoiceIds, command.Text, command.Note, cancellationToken);

        public DeviceIdentity ThisDevice { get; } = new(Guid.NewGuid(), "Desk");

        public Error? Refusal { get; init; }

        public List<(Guid Id, IReadOnlyList<string> ChoiceIds, string? Text, string? Note)> Answers { get; } = [];

        public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationView>>(views);

        public Task<Result<NotificationAnswer>> AnswerAsync(
            Guid notificationId,
            IReadOnlyList<string> choiceIds,
            string? text,
            string? note = null,
            CancellationToken cancellationToken = default)
        {
            Answers.Add((notificationId, choiceIds, text, note));

            Result<NotificationAnswer> result = Refusal is { } refusal
                ? refusal
                : new NotificationAnswer(
                    notificationId,
                    new NotificationSource("sessions", "key"),
                    Guid.NewGuid(),
                    ThisDevice.Id,
                    choiceIds,
                    text,
                    Noon,
                    note);

            return Task.FromResult(result);
        }

    }

    /// <summary>The two tools over their handlers, as the tests drove the class that held both.</summary>
    private sealed class NeedsYouUnderTest(FakeCentre centre, IQuestionRepositoryReader? repositories = null, IHeldQuestions? held = null, NotificationsRole role = NotificationsRole.Owner)
    {
        private readonly ListNeedsYou.Handler _list = new(centre, new NotificationsInstance(role), repositories, held);
        private readonly AnswerQuestion.Handler _answer = new(centre, new NotificationsInstance(role), held);

        public Task<NeedsYouListPayload> ListNeedsYouAsync(string? repository = null, CancellationToken cancellationToken = default) =>
            new ListNeedsYou.Tool(_list).ListNeedsYouAsync(repository, cancellationToken);

        public Task<NeedsYouListPayload> ListForAsync(string? repository, ClaimsPrincipal? caller, CancellationToken cancellationToken) =>
            _list.Handle(new ListNeedsYou.Query(repository, caller), cancellationToken);

        public Task<NeedsYouAnswerPayload> AnswerQuestionAsync(
            Guid notificationId,
            string[]? choiceIds = null,
            string? text = null,
            string? note = null,
            CancellationToken cancellationToken = default) =>
            new AnswerQuestion.Tool(_answer).AnswerQuestionAsync(notificationId, choiceIds, text, note, cancellationToken: cancellationToken);

        public Task<NeedsYouAnswerPayload> AnswerForAsync(
            Guid notificationId,
            string[]? choiceIds,
            string? text,
            string? note,
            ClaimsPrincipal? caller,
            CancellationToken cancellationToken) =>
            _answer.Handle(new AnswerQuestion.Command(notificationId, choiceIds, text, note, Caller: caller), cancellationToken);
    }
}
