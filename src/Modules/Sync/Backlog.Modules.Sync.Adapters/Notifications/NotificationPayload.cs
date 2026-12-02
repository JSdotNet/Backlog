using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.Notifications;

/// <summary>
/// One notification as it travels inside <see cref="NotificationChange.Notification"/>: the
/// owner's <see cref="NotificationSnapshot"/>, plus what the owner decided about the replies it
/// rejected. The sync service stores it whole and reads none of it; a viewer — the phone, another
/// desktop — reads it back with <see cref="NotificationPayloads.Read"/>.
/// <para>
/// The rejections ride on the notification because the notification is the one document the
/// owner writes and every viewer reads: a viewer whose reply lost the race, or did not fit,
/// finds its reply id here with the reason, and can reply again. The accepted reply needs no
/// entry — it is <see cref="NotificationSnapshot.Answer"/>.
/// </para>
/// </summary>
/// <param name="Notification">The notification as the owner holds it.</param>
/// <param name="RejectedReplies">The replies the owner rejected, oldest first.</param>
/// <param name="OwnerName">What the owner instance calls itself — the name it paired under,
/// such as its machine name — so a viewer can say which desktop holds the question. Null from
/// an owner that predates the field.</param>
/// <param name="Repository">The repository the owner worked out the notification is about, at
/// the push that wrote it (local ADR 0039 §6): its alias, or the Brain. Null — left out on the
/// wire — when the owner could not work it out, and from an owner that predates the field; a
/// viewer keeps such a notification under every repository choice.</param>
public sealed record NotificationPayload(
    NotificationSnapshot Notification,
    IReadOnlyList<NotificationReplyRejection> RejectedReplies,
    string? OwnerName = null,
    PublishedRepository? Repository = null);

/// <summary>
/// The repository a published notification is about, as its owner worked it out (local ADR 0039
/// §6): the alias the owner's header scope shows, or — <see cref="Alias"/> null — the Brain, per
/// local ADR 0027 §2. "Not known" is no value of this type: it is its absence on the payload, so
/// the Brain and "not known" can never be read for one another.
/// </summary>
/// <param name="Alias">The owner's alias for the repository; null for the Brain.</param>
public sealed record PublishedRepository(string? Alias)
{
    /// <summary>About no repository: the Brain's.</summary>
    public static PublishedRepository Brain { get; } = new((string?)null);

    /// <summary>Whether it is the Brain's rather than a repository's.</summary>
    [JsonIgnore]
    public bool IsBrain => string.IsNullOrWhiteSpace(Alias);

    /// <summary>The answer for an alias as the owner's resolution gives it — null or blank for
    /// the Brain's.</summary>
    public static PublishedRepository Of(string? alias) =>
        string.IsNullOrWhiteSpace(alias) ? Brain : new PublishedRepository(alias.Trim());
}

/// <summary>A reply the owner instance rejected, and why.</summary>
/// <param name="ReplyId">The reply.</param>
/// <param name="FromDeviceId">The sync device the person replied on.</param>
/// <param name="Reason">One of <see cref="NotificationReplyReasons"/>.</param>
/// <param name="Code">The owner's own error code — <c>reply.owner_only</c>, <c>reply.invalid</c> and so on.</param>
/// <param name="Message">What to tell the person. Never the reply's own text.</param>
/// <param name="At">When the owner rejected it.</param>
public sealed record NotificationReplyRejection(
    Guid ReplyId,
    Guid FromDeviceId,
    string Reason,
    string Code,
    string Message,
    DateTimeOffset At);

/// <summary>The three reasons a reply is rejected for, as the plan names them.</summary>
public static class NotificationReplyReasons
{
    /// <summary>Another reply was accepted first.</summary>
    public const string AlreadyAnswered = "already-answered";

    /// <summary>The question was closed, or the alert acknowledged, before the reply reached
    /// the owner.</summary>
    public const string Closed = "closed";

    /// <summary>The reply does not fit the question, comes from where it may not, or names a
    /// question the owner does not hold.</summary>
    public const string Invalid = "invalid";

    private static readonly string AlreadyAnsweredCode = NotificationsErrors.AlreadyAnswered().Code;

    private static readonly string ClosedCode = NotificationsErrors.ReplyClosed().Code;

    /// <summary>The reason for one of the owner's refusal codes, matched against the codes
    /// <see cref="NotificationsErrors"/> owns rather than retyped here.</summary>
    public static string For(string code) =>
        string.Equals(code, AlreadyAnsweredCode, StringComparison.Ordinal) ? AlreadyAnswered
        : string.Equals(code, ClosedCode, StringComparison.Ordinal) ? Closed
        : Invalid;
}

/// <summary>Between a snapshot and the wire, in both directions.</summary>
public static class NotificationPayloads
{
    /// <summary>How the payload is written: camel-cased, enums as their names, nulls left out.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The wire state for <paramref name="state"/>.</summary>
    public static string StateOf(NotificationState state) => state switch
    {
        NotificationState.Open => NotificationStates.Open,
        NotificationState.Acknowledged => NotificationStates.Acknowledged,
        NotificationState.Answered => NotificationStates.Answered,
        NotificationState.Closed => NotificationStates.Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A notification is open, acknowledged, answered or closed."),
    };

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
            JsonSerializer.SerializeToElement(new NotificationPayload(travelling, rejected, ownerName, repository), Options),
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

    /// <summary>The payload a change carries, or null for one this build cannot read.</summary>
    public static NotificationPayload? Read(NotificationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        try
        {
            var payload = change.Notification.Deserialize<NotificationPayload>(Options);

            // An origin that names no system reads as none, as the owner's own store reads it,
            // rather than as an origin every line of which is blank.
            return payload?.Notification is { Origin: { } origin } notification && string.IsNullOrWhiteSpace(origin.System)
                ? payload with { Notification = notification with { Origin = null } }
                : payload;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
