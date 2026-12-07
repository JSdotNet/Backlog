using System.Text.Json;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

namespace Backlog.Modules.Notifications.Adapters.Sync;

/// <summary>
/// Between the owner's <see cref="NotificationSnapshot"/> and the sync exchange's wire, in both
/// directions (local ADR 0039, local ADR 0078): the Notifications context's half of the
/// notification exchange. The envelope — <see cref="NotificationPayload{TNotification}"/>, the
/// rejections, the repository, the attachment references — is Sync's published language; what
/// goes in it, the preview, the wire state and which refusal is which reason are decided here.
/// </summary>
public static class NotificationPayloads
{
    private static readonly string AlreadyAnsweredCode = NotificationsErrors.AlreadyAnswered().Code;

    private static readonly string ClosedCode = NotificationsErrors.ReplyClosed().Code;

    /// <summary>How the payload is written: Sync's <see cref="NotificationPayloadJson.Options"/> —
    /// camel-cased, enums as their names, nulls left out.</summary>
    public static JsonSerializerOptions Options => NotificationPayloadJson.Options;

    /// <summary>The wire state for <paramref name="state"/>.</summary>
    public static string StateOf(NotificationState state) => state switch
    {
        NotificationState.Open => NotificationStates.Open,
        NotificationState.Acknowledged => NotificationStates.Acknowledged,
        NotificationState.Answered => NotificationStates.Answered,
        NotificationState.Closed => NotificationStates.Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A notification is open, acknowledged, answered or closed."),
    };

    /// <summary>The published repository for an alias as the owner's resolution gives it — null
    /// or blank for the Brain's.</summary>
    public static PublishedRepository RepositoryOf(string? alias) =>
        string.IsNullOrWhiteSpace(alias) ? PublishedRepository.Brain : new PublishedRepository(alias.Trim());

    /// <summary>The reason for one of the owner's refusal codes, matched against the codes
    /// <see cref="NotificationsErrors"/> owns rather than retyped here.</summary>
    public static string ReasonFor(string code) =>
        string.Equals(code, AlreadyAnsweredCode, StringComparison.Ordinal) ? NotificationReplyReasons.AlreadyAnswered
        : string.Equals(code, ClosedCode, StringComparison.Ordinal) ? NotificationReplyReasons.Closed
        : NotificationReplyReasons.Invalid;

    /// <summary>The change to push for <paramref name="snapshot"/>, stamped
    /// <paramref name="updatedAt"/>, naming its owner as <paramref name="ownerName"/> and the
    /// repository it is about as <paramref name="repository"/> — null when not known, which
    /// leaves it off the document — with the Android push preview on its envelope (local ADR
    /// 0039 §4) — a private notification's without its summary, which then never leaves this
    /// desktop in a push. The repository rides on the document only, never the preview (§6).
    /// <para>
    /// <paramref name="attachments"/> are the screenshots already on the attachment store (§7):
    /// the body travels opening with one image reference each, ahead of the handoff, and the
    /// envelope lists them so the service can check them and a viewer can fetch them. The local
    /// paths of <see cref="NotificationSnapshot.Images"/> never travel.
    /// </para></summary>
    public static NotificationChange ToChange(
        NotificationSnapshot snapshot,
        IReadOnlyList<NotificationReplyRejection> rejected,
        DateTimeOffset updatedAt,
        string? ownerName = null,
        PublishedRepository? repository = null,
        IReadOnlyList<AttachmentMetadata>? attachments = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(rejected);

        var named = attachments is { Count: > 0 } ? attachments : null;
        var travelling = snapshot with { BodyMarkdown = NotificationAttachments.Compose(named, snapshot.BodyMarkdown), Images = null };

        return new NotificationChange(
            snapshot.Id,
            snapshot.OwnerInstanceId,
            StateOf(snapshot.State),
            updatedAt,
            NotificationPayloadJson.Write(new NotificationPayload<NotificationSnapshot>(travelling, rejected, ownerName, repository)),
            PreviewOf(snapshot),
            named is null ? null : [.. named]);
    }

    /// <summary>What the Android push may say about <paramref name="snapshot"/>: kind and
    /// severity as the payload writes them, the title, the summary unless it is private, and the
    /// origin's "System · Place" cut to fit a tray subtitle, private or not.</summary>
    public static NotificationPushPreview PreviewOf(NotificationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new NotificationPushPreview(
            KindOf(snapshot.Kind),
            SeverityOf(snapshot.Severity),
            snapshot.Title,
            snapshot.IsPrivate ? null : snapshot.Summary,
            snapshot.IsPrivate,
            snapshot.Origin?.LineWithin(NotificationRecordLimits.PreviewOriginLength));
    }

    private static string KindOf(NotificationKind kind) => kind switch
    {
        NotificationKind.Alert => NotificationKinds.Alert,
        NotificationKind.Question => NotificationKinds.Question,
    };

    private static string SeverityOf(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Info => NotificationSeverities.Info,
        NotificationSeverity.Warning => NotificationSeverities.Warning,
        NotificationSeverity.Critical => NotificationSeverities.Critical,
    };

    /// <summary>The payload a change carries, or null for one this build cannot read — its
    /// snapshot read as a reader takes it (<see cref="NotificationSnapshot.WithOriginRead"/>).</summary>
    public static NotificationPayload<NotificationSnapshot>? Read(NotificationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var payload = NotificationPayloadJson.Read<NotificationSnapshot>(change);
        return payload?.Notification is { } notification ? payload with { Notification = notification.WithOriginRead() } : payload;
    }
}
