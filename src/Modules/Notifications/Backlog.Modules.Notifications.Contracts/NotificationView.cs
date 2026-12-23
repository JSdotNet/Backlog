namespace Backlog.Modules.Notifications.Contracts;

/// <summary>One stored change to a notification, as <see cref="INotificationChangeNotice"/> carries it:
/// which one, where it now stands, and whether this was the command that published it.</summary>
/// <param name="Notification">The notification as it was stored.</param>
/// <param name="IsNew">True for the command that published the notification.</param>
public sealed record NotificationChanged(NotificationView Notification, bool IsNew);

/// <summary>
/// A notification as a screen reads it: the draft it was published from, where it stands, and how
/// it was settled (<c>.devbook/domain/notifications/domain.md#notification</c>).
/// </summary>
public sealed record NotificationView(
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
    IReadOnlyList<NotificationAction>? Actions = null,
    IReadOnlyList<NotificationImage>? Images = null,
    Guid? AcknowledgedFromDeviceId = null)
{
    /// <summary>How long a settled notification stays in the centre.</summary>
    public static readonly TimeSpan SettledWindow = TimeSpan.FromDays(7);

    public bool IsOpen => State == NotificationState.Open;

    /// <summary>Whether it is an open question — what the shell's badge counts.</summary>
    public bool IsOpenQuestion => IsOpen && Kind == NotificationKind.Question;
}
