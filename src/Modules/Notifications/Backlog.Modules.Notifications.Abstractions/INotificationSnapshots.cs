namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// What the owner's adapters read off the owner instance to carry its notifications to the
/// other devices (local ADR 0039, <c>.devbook/domain/notifications/context.md</c>): the open
/// notifications, and any one notification as it stands. Read-only — a reply goes back in
/// through <see cref="INotificationReplies"/>, so the owner's gate stays the one every change
/// passes through. The adapters answer the sync exchange's own port over it (local ADR 0078).
/// <para>
/// Registered on an owner instance only. A viewer owns nothing to carry.
/// </para>
/// </summary>
public interface INotificationSnapshots
{
    /// <summary>Every Open notification this instance owns, oldest first.</summary>
    Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>One notification as it stands, or null when this instance holds none with
    /// that id.</summary>
    Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default);
}

/// <summary>
/// One notification as the owner holds it, whole: what a viewer needs to show it and to answer
/// it, and where it stands (<c>.devbook/domain/notifications/domain.md#notification</c>).
/// </summary>
/// <param name="Id">The notification's id.</param>
/// <param name="OwnerInstanceId">The installation that published it.</param>
/// <param name="Source">Who asked.</param>
/// <param name="Subject">What it is about, or null for an alert about nothing.</param>
/// <param name="Kind">Alert or question.</param>
/// <param name="Severity">Info, warning or critical.</param>
/// <param name="Title">Plain text, at most 80 characters.</param>
/// <param name="Summary">Plain text, at most 180 characters.</param>
/// <param name="BodyMarkdown">Markdown, at most 32 KB.</param>
/// <param name="AnswerSpec">What a question accepts; null on an alert.</param>
/// <param name="DeepLink">What it opens, or null.</param>
/// <param name="IsPrivate">Whether the summary is replaced outside the app.</param>
/// <param name="CreatedAt">When it was published.</param>
/// <param name="State">Where it stands.</param>
/// <param name="SettledAt">When it left Open, or null.</param>
/// <param name="CloseReason">Why it was closed, or null.</param>
/// <param name="Answer">The accepted answer, or null.</param>
/// <param name="Origin">Where it came from, in words, or null — absent from an owner that
/// predates it, and then the viewer draws it by its source as before.</param>
/// <param name="Images">The screenshots it opens with, as files on this desktop; null or empty
/// for none. The exchange uploads them and names them in the body it pushes; the paths never
/// travel.</param>
/// <param name="AcknowledgedFromDeviceId">The device an acknowledged alert was acknowledged on —
/// the owner's instance or a paired viewer's device — or null; absent from an owner that predates
/// it, which a viewer then reads as acknowledged elsewhere.</param>
public sealed record NotificationSnapshot(
    Guid Id,
    Guid OwnerInstanceId,
    NotificationSource Source,
    NotificationSubject? Subject,
    NotificationKind Kind,
    NotificationSeverity Severity,
    string Title,
    string Summary,
    string BodyMarkdown,
    AnswerSpec? AnswerSpec,
    string? DeepLink,
    bool IsPrivate,
    DateTimeOffset CreatedAt,
    NotificationState State,
    DateTimeOffset? SettledAt,
    string? CloseReason,
    NotificationAnswer? Answer,
    NotificationOrigin? Origin = null,
    IReadOnlyList<NotificationImage>? Images = null,
    Guid? AcknowledgedFromDeviceId = null)
{
    /// <summary>This snapshot as a reader takes it: an origin that names no system reads as
    /// none, as the owner's own store reads it, rather than as an origin every line of which is
    /// blank. What the owner and every viewer apply to a snapshot read back off the wire.</summary>
    public NotificationSnapshot WithOriginRead() =>
        Origin is { } origin && string.IsNullOrWhiteSpace(origin.System) ? this with { Origin = null } : this;
}
