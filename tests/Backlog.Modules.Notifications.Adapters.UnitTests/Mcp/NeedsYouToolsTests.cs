using Backlog.Modules.Notifications.Abstractions;
using Backlog.SharedKernel;
using JSdotNet.Domain.Results;

using ModelContextProtocol;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Mcp;

/// <summary>
/// <c>list_needs_you</c> and <c>answer_question</c>, the herdr mods' read of the questions waiting
/// on the person and their answer to one (local ADR 0058 §4): the list holds the open questions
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

        var payload = await new NeedsYouTools(centre).ListNeedsYouAsync(cancellationToken: Cancellation);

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

    /// <summary>Narrowed to one repository (local ADR 0080 §2), the list holds only the questions
    /// the host places in it, matched without regard to case; with no reader composed it holds none.</summary>
    [Fact]
    public async Task A_list_narrowed_to_a_repository_holds_only_its_questions()
    {
        var mine = Question("Mine?", Noon);
        var theirs = Question("Theirs?", Noon.AddMinutes(-1));
        var nowhere = Question("Nowhere?", Noon.AddMinutes(-2));
        var centre = new FakeCentre(mine, theirs, nowhere);
        var reader = new PlacedQuestions(new Dictionary<Guid, string> { [mine.Id] = "JSdotNet/Backlog", [theirs.Id] = "JSdotNet/Fincent" });

        var narrowed = await new NeedsYouTools(centre, reader).ListNeedsYouAsync("jsdotnet/backlog", Cancellation);
        var all = await new NeedsYouTools(centre, reader).ListNeedsYouAsync(cancellationToken: Cancellation);
        var unread = await new NeedsYouTools(centre).ListNeedsYouAsync("JSdotNet/Backlog", Cancellation);

        Assert.Equal([mine.Id], narrowed.Questions.Select(question => question.Id));
        Assert.Equal(3, all.Questions.Count);
        Assert.Empty(unread.Questions);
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

        var payload = await new NeedsYouTools(new FakeCentre(question, plain)).ListNeedsYouAsync(cancellationToken: Cancellation);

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

        var payload = await new NeedsYouTools(centre).AnswerQuestionAsync(question.Id, ["other"], "Gamma", "because", cancellationToken: Cancellation);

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

        await new NeedsYouTools(centre).AnswerQuestionAsync(question.Id, text: "Because", cancellationToken: Cancellation);

        Assert.Empty(Assert.Single(centre.Answers).ChoiceIds);
    }

    [Fact]
    public async Task The_centre_s_refusal_reaches_the_caller_with_its_code()
    {
        var question = Question("Merge it?", Noon);
        var centre = new FakeCentre(question) { Refusal = NotificationsErrors.AlreadyAnswered() };

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            new NeedsYouTools(centre).AnswerQuestionAsync(question.Id, ["a"], cancellationToken: Cancellation));

        Assert.Contains("notification.already_answered", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_centre_both_tools_refuse_as_not_available()
    {
        var tools = new NeedsYouTools();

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
        public Task<string?> RepositoryOfAsync(NotificationView question, CancellationToken cancellationToken = default) =>
            Task.FromResult(placed.GetValueOrDefault(question.Id));
    }

    private sealed class FakeCentre(params NotificationView[] views) : INotificationCentre
    {
        public event EventHandler<NotificationChanged>? Changed { add { } remove { } }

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

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
