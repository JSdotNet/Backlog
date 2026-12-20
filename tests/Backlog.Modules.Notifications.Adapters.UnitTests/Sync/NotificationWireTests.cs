using System.Text.Json;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;
using Backlog.Tests;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Sync;

/// <summary>
/// The notification exchange's document (local ADR 0039), recorded before
/// <see cref="NotificationPayload{TNotification}"/>, <see cref="PublishedRepository"/> and their
/// helpers moved to Sync's published language (local ADR 0085 §11), now written by the Notifications
/// mapping (<see cref="NotificationPayloads"/>): an answered question about a repository, with a
/// rejected reply and a screenshot, and a private alert about the Brain. Each goes out as
/// recorded — envelope, push preview and payload — and a recorded one reads back and goes out
/// unchanged. The scheme, the body bound, the alt text and the feature key Sync publishes are
/// pinned equal to the Notifications context's own.
/// </summary>
public sealed class NotificationWireTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 6, 9, 30, 15, TimeSpan.FromHours(1));

    private static readonly Guid QuestionId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c01");

    private static readonly Guid AlertId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c02");

    private static readonly Guid OwnerId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c03");

    private static readonly Guid PhoneId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c04");

    private static readonly Guid AcceptedReplyId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c05");

    private static readonly Guid RejectedReplyId = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c06");

    private const string Sha256 = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    private static readonly NotificationSource Source = new("sessions", "validation");

    private static NotificationChange Question() => NotificationPayloads.ToChange(
        new NotificationSnapshot(
            QuestionId,
            OwnerId,
            Source,
            new NotificationSubject("sessions", "session", "s-42"),
            NotificationKind.Question,
            NotificationSeverity.Warning,
            "Merge the pairing fix?",
            "Two checks are green.",
            "The branch is ready.",
            new AnswerSpec(
                [new AnswerChoice("yes", "Merge", AnswerChoiceStyle.Primary), new AnswerChoice("no", "Hold", TakesText: true, Placeholder: "Why?")],
                AllowMultiple: false,
                Open: new OpenAnswer("Anything else?", 500),
                AnswerOn: AnswerOn.Owner,
                Note: new OpenAnswer()),
            "backlog://sessions/s-42",
            IsPrivate: false,
            Stamp.AddMinutes(-10),
            NotificationState.Answered,
            Stamp,
            CloseReason: null,
            new NotificationAnswer(QuestionId, Source, AcceptedReplyId, PhoneId, ["yes"], null, Stamp, Note: "From the train"),
            new NotificationOrigin("Claude Code", "Backlog · pairing fix", "Jo", "Agent session", "https://example.test/s/42")),
        [new NotificationReplyRejection(RejectedReplyId, PhoneId, NotificationReplyReasons.AlreadyAnswered, "reply.already_answered", "Someone answered first.", Stamp.AddSeconds(5))],
        Stamp,
        ownerName: "WORKSTATION",
        repository: NotificationPayloads.RepositoryOf("backlog"),
        attachments: [new AttachmentMetadata(NotificationAttachments.IdFor(QuestionId, Sha256), "checks.png", "image/png", 48213, Sha256)]);

    private static NotificationChange Alert() => NotificationPayloads.ToChange(
        new NotificationSnapshot(
            AlertId,
            OwnerId,
            Source,
            Subject: null,
            NotificationKind.Alert,
            NotificationSeverity.Critical,
            "Build failed",
            "The private summary.",
            "Details stay here.",
            AnswerSpec: null,
            DeepLink: null,
            IsPrivate: true,
            Stamp.AddMinutes(-1),
            NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null),
        [],
        Stamp,
        ownerName: "WORKSTATION",
        repository: PublishedRepository.Brain);

    private static readonly Dictionary<string, Func<NotificationChange>> Documents = new()
    {
        ["notification-question"] = Question,
        ["notification-private-alert"] = Alert,
    };

    public static TheoryData<string> Recorded => [.. Documents.Keys];

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_notification_goes_out_as_recorded(string fixture) =>
        WireFixture.AssertRecorded(fixture, WireFixture.Write(Documents[fixture]()));

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_recorded_notification_reads_back_and_goes_out_unchanged(string fixture)
    {
        var recorded = WireFixture.Read<NotificationChange>(WireFixture.Recorded(fixture));

        var payload = NotificationPayloads.Read(recorded);

        Assert.NotNull(payload);
        var again = recorded with { Notification = JsonSerializer.SerializeToElement(payload, NotificationPayloads.Options) };
        Assert.Equal(WireFixture.Recorded(fixture), WireFixture.Write(again));
    }

    [Fact]
    public void The_brain_and_a_repository_read_back_apart()
    {
        var question = NotificationPayloads.Read(WireFixture.Read<NotificationChange>(WireFixture.Recorded("notification-question")))!;
        var alert = NotificationPayloads.Read(WireFixture.Read<NotificationChange>(WireFixture.Recorded("notification-private-alert")))!;

        Assert.Equal(new PublishedRepository("backlog"), question.Repository);
        Assert.True(alert.Repository!.IsBrain);
    }

    [Fact]
    public void The_scheme_body_bound_alt_text_and_feature_key_are_the_notifications_own()
    {
        var id = Guid.Parse("0a1e2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c07");

        Assert.Equal(NotificationImage.AttachmentScheme, NotificationAttachments.Scheme);
        Assert.Equal(NotificationText.MaxBodyBytes, NotificationAttachments.BodyBytes);
        Assert.Equal(NotificationsFeatures.Notifications, NotificationExchange.FeatureKey);
        foreach (var name in new[] { "board.png", "a]b.png", "line\nbreak.png", "cr\rlf.png", null })
        {
            Assert.Equal(NotificationImage.AltText(name), NotificationAttachments.AltText(name));
            Assert.Equal(NotificationImage.ReferenceLine(name, id), NotificationAttachments.ReferenceLine(name, id));
        }
    }
}
