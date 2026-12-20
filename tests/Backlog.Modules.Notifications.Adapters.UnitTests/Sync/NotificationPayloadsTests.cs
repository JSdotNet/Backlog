using System.Text.Json;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Sync;

/// <summary>
/// The owner's notification as the exchange pushes it and a viewer reads it back
/// (<see cref="NotificationPayloads"/>, local ADR 0039, local ADR 0085 §11): which refusal is which
/// reason, the snapshot and its rejections round-tripping through Sync's envelope, a payload an
/// older owner wrote, and the repository it is about. Moved with the mapping from the exchange's
/// suite, names kept.
/// </summary>
public sealed class NotificationPayloadsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Instance = Guid.Parse("7f3a0000-0000-0000-0000-0000000000aa");

    private static readonly Guid Phone = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Theory]
    [InlineData("notification.already_answered", NotificationReplyReasons.AlreadyAnswered)]
    [InlineData("reply.closed", NotificationReplyReasons.Closed)]
    [InlineData("reply.invalid", NotificationReplyReasons.Invalid)]
    [InlineData("reply.owner_only", NotificationReplyReasons.Invalid)]
    [InlineData("reply.wrong_instance", NotificationReplyReasons.Invalid)]
    [InlineData("reply.unpaired_device", NotificationReplyReasons.Invalid)]
    public void Every_refusal_maps_to_one_of_the_three_reasons(string code, string reason) =>
        Assert.Equal(reason, NotificationPayloads.ReasonFor(code));

    [Fact]
    public void A_payload_round_trips_through_the_wire()
    {
        var question = Question(Guid.CreateVersion7());
        var rejection = new NotificationReplyRejection(Guid.CreateVersion7(), Phone, NotificationReplyReasons.Closed, "reply.closed", "Closed.", Noon);

        var change = NotificationPayloads.ToChange(question, [rejection], Noon);
        var read = NotificationPayloads.Read(change);

        Assert.Equal(NotificationStates.Open, change.State);
        Assert.Equal(Instance, change.OwnerInstanceId);
        Assert.NotNull(read);
        Assert.Equal(question.Title, read.Notification.Title);
        Assert.Equal(question.AnswerSpec!.Choices.Select(choice => choice.Id), read.Notification.AnswerSpec!.Choices.Select(choice => choice.Id));
        Assert.Equal(rejection, Assert.Single(read.RejectedReplies));
        Assert.Null(NotificationRecordLimits.WhyRefused(change));
    }

    [Fact]
    public void A_choice_that_takes_text_round_trips_through_the_wire()
    {
        var question = Question(Guid.CreateVersion7()) with
        {
            AnswerSpec = new AnswerSpec(
            [
                new AnswerChoice("approve", "Approve", AnswerChoiceStyle.Primary),
                new AnswerChoice("revise", "Revise", TakesText: true, Placeholder: "What should change?")
            ])
        };

        var read = NotificationPayloads.Read(NotificationPayloads.ToChange(question, [], Noon));

        Assert.Equal(
            [("approve", false, (string?)null), ("revise", true, "What should change?")],
            read!.Notification.AnswerSpec!.Choices.Select(choice => (choice.Id, choice.TakesText, choice.Placeholder)));
    }

    [Fact]
    public void A_payload_written_before_choices_took_text_reads_as_taking_none()
    {
        var change = NotificationPayloads.ToChange(Question(Guid.CreateVersion7()), [], Noon);

        // An older desktop writes no takesText or placeholder on a choice.
        var older = System.Text.Json.Nodes.JsonNode.Parse(change.Notification.GetRawText())!;
        foreach (var choice in older["notification"]!["answerSpec"]!["choices"]!.AsArray())
        {
            Assert.True(choice!.AsObject().Remove("takesText"));
            choice.AsObject().Remove("placeholder");
        }

        var read = NotificationPayloads.Read(change with { Notification = JsonSerializer.SerializeToElement(older) });

        Assert.NotNull(read);
        Assert.All(read.Notification.AnswerSpec!.Choices, choice => Assert.False(choice.TakesText));
    }

    [Fact]
    public void A_quiet_choice_round_trips_through_the_wire()
    {
        var question = Question(Guid.CreateVersion7()) with
        {
            AnswerSpec = new AnswerSpec(
            [
                new AnswerChoice("approve", "Approve", AnswerChoiceStyle.Primary),
                new AnswerChoice("dismiss", "Dismiss", Quiet: true)
            ])
        };

        var read = NotificationPayloads.Read(NotificationPayloads.ToChange(question, [], Noon));

        Assert.Equal(
            [("approve", false), ("dismiss", true)],
            read!.Notification.AnswerSpec!.Choices.Select(choice => (choice.Id, choice.Quiet)));
    }

    [Fact]
    public void A_payload_written_before_choices_could_be_quiet_reads_as_none_quiet()
    {
        var question = Question(Guid.CreateVersion7()) with
        {
            AnswerSpec = new AnswerSpec([new AnswerChoice("approve", "Approve"), new AnswerChoice("dismiss", "Dismiss", Quiet: true)])
        };
        var change = NotificationPayloads.ToChange(question, [], Noon);

        // An older desktop writes no quiet on a choice.
        var older = System.Text.Json.Nodes.JsonNode.Parse(change.Notification.GetRawText())!;
        foreach (var choice in older["notification"]!["answerSpec"]!["choices"]!.AsArray())
        {
            Assert.True(choice!.AsObject().Remove("quiet"));
        }

        var read = NotificationPayloads.Read(change with { Notification = JsonSerializer.SerializeToElement(older) });

        Assert.NotNull(read);
        Assert.All(read.Notification.AnswerSpec!.Choices, choice => Assert.False(choice.Quiet));
    }

    // --- The repository a notification is about (local ADR 0039 §6) -----------------

    [Fact]
    public void A_payload_carries_a_repository_alias_and_the_brain_apart_from_not_known()
    {
        var question = Question(Guid.CreateVersion7());

        var aboutBacklog = NotificationPayloads.Read(NotificationPayloads.ToChange(question, [], Noon, repository: new PublishedRepository("Backlog")));
        var theBrains = NotificationPayloads.Read(NotificationPayloads.ToChange(question, [], Noon, repository: PublishedRepository.Brain));
        var notKnown = NotificationPayloads.Read(NotificationPayloads.ToChange(question, [], Noon));

        Assert.Equal("Backlog", aboutBacklog!.Repository!.Alias);
        Assert.False(aboutBacklog.Repository.IsBrain);
        Assert.True(theBrains!.Repository!.IsBrain);
        Assert.Null(notKnown!.Repository);
    }

    [Fact]
    public void A_repository_not_known_is_left_out_of_the_wire()
    {
        var change = NotificationPayloads.ToChange(Question(Guid.CreateVersion7()), [], Noon);

        Assert.False(change.Notification.TryGetProperty("repository", out _));
    }

    [Fact]
    public void A_payload_from_an_owner_before_the_repository_was_published_reads_as_not_known()
    {
        var change = NotificationPayloads.ToChange(Question(Guid.CreateVersion7()), [], Noon, repository: new PublishedRepository("Backlog"));

        var older = System.Text.Json.Nodes.JsonNode.Parse(change.Notification.GetRawText())!;
        Assert.True(older.AsObject().Remove("repository"));

        var read = NotificationPayloads.Read(change with { Notification = JsonSerializer.SerializeToElement(older) });

        Assert.NotNull(read);
        Assert.Null(read.Repository);
    }

    private static NotificationSnapshot Question(Guid id) =>
        new(
            id,
            Instance,
            new NotificationSource("mcp", "ask-17"),
            new NotificationSubject("sessions", "session", "sess-91"),
            NotificationKind.Question,
            NotificationSeverity.Warning,
            "Run the migration against staging?",
            "0042_add_device_kind",
            "3 tables changed",
            new AnswerSpec([new AnswerChoice("yes", "Yes"), new AnswerChoice("no", "No")]),
            DeepLink: null,
            IsPrivate: false,
            CreatedAt: Noon,
            State: NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);
}
