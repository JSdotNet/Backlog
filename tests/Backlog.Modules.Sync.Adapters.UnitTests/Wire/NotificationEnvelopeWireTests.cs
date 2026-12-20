using System.Text.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;
using Backlog.Tests;

namespace Backlog.Modules.Sync.Adapters.UnitTests.Wire;

/// <summary>
/// The notification exchange's envelope as Sync publishes it (local ADR 0085 §11): the recorded
/// documents read through <see cref="NotificationPayloadJson"/> with the notification left as
/// the owner wrote it, and go out unchanged — the rejections, the owner's name, the repository
/// and the Brain kept apart from "not known". The owner's mapping proves its half against the same
/// recordings (<c>Notifications.Adapters.UnitTests</c>, <c>NotificationWireTests</c>). The reasons,
/// the attachment scheme and the body bound are pinned as literals.
/// </summary>
public sealed class NotificationEnvelopeWireTests
{
    public static TheoryData<string> Recorded => ["notification-question", "notification-private-alert"];

    [Theory]
    [MemberData(nameof(Recorded))]
    public void A_recorded_envelope_reads_back_and_goes_out_unchanged(string fixture)
    {
        var recorded = WireFixture.Read<NotificationChange>(WireFixture.Recorded(fixture));

        var payload = NotificationPayloadJson.Read<JsonElement>(recorded);

        Assert.NotNull(payload);
        var again = recorded with { Notification = NotificationPayloadJson.Write(payload) };
        Assert.Equal(WireFixture.Recorded(fixture), WireFixture.Write(again));
    }

    [Fact]
    public void The_brain_and_a_repository_read_back_apart()
    {
        var question = NotificationPayloadJson.Read<JsonElement>(WireFixture.Read<NotificationChange>(WireFixture.Recorded("notification-question")))!;
        var alert = NotificationPayloadJson.Read<JsonElement>(WireFixture.Read<NotificationChange>(WireFixture.Recorded("notification-private-alert")))!;

        Assert.Equal(new PublishedRepository("backlog"), question.Repository);
        Assert.True(alert.Repository!.IsBrain);
    }

    [Fact]
    public void The_reply_reasons_scheme_and_body_bound_stay_as_published()
    {
        Assert.Equal("already-answered", NotificationReplyReasons.AlreadyAnswered);
        Assert.Equal("closed", NotificationReplyReasons.Closed);
        Assert.Equal("invalid", NotificationReplyReasons.Invalid);
        Assert.Equal("backlog-attachment:", NotificationAttachments.Scheme);
        Assert.Equal(32 * 1024, NotificationAttachments.BodyBytes);
        Assert.Equal("notifications", NotificationExchange.FeatureKey);
    }
}
