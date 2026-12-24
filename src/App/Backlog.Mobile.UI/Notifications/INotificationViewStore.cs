using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// The phone's <c>notification_view</c>: the notifications the feed brought, as the feed
/// carried them, the cursor the next pull resumes from, and the replies this phone made — the
/// one thing the phone writes about a notification, kept so it can tell its own answer from one
/// made elsewhere after the reply has left the outbox.
/// </summary>
public interface INotificationViewStore
{
    /// <summary>Every notification kept, one record per id. Synchronous, for the reason the
    /// task view's read is: a first render cannot await.</summary>
    IReadOnlyList<NotificationChangeRecord> ReadRows();

    /// <summary>Where the next pull starts, or null for the beginning.</summary>
    string? ReadCursor();

    /// <summary>Writes <paramref name="rows"/> over whatever is kept for their ids and, when
    /// <paramref name="cursor"/> is given, moves the cursor, in one transaction.</summary>
    Task SaveAsync(IReadOnlyList<NotificationChangeRecord> rows, string? cursor = null, CancellationToken cancellationToken = default);

    /// <summary>Forgets the cursor, so the next pull starts from the beginning.</summary>
    Task ResetCursorAsync(CancellationToken cancellationToken = default);

    /// <summary>Every reply this phone made, oldest first.</summary>
    IReadOnlyList<NotificationReplyPost> ReadSentReplies();

    /// <summary>Keeps a reply this phone is about to send.</summary>
    Task AddSentReplyAsync(NotificationReplyPost reply, CancellationToken cancellationToken = default);

    /// <summary>Forgets a reply that never left, so a later start does not take it for one on its
    /// way; an id this phone did not keep changes nothing.</summary>
    Task RemoveSentReplyAsync(Guid replyId, CancellationToken cancellationToken = default);

    /// <summary>Every stale notification the person dismissed on this phone, by id, with the
    /// owner's stamp it was dismissed at: a later stamp shows it again.</summary>
    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-stale-card-is-dismissed-on-the-phone-alone</remarks>
    IReadOnlyDictionary<Guid, DateTimeOffset> ReadDismissed();

    /// <summary>Keeps that the person dismissed <paramref name="notificationId"/> at the owner's
    /// stamp <paramref name="updatedAt"/>, over any earlier dismissal of it.</summary>
    Task AddDismissedAsync(Guid notificationId, DateTimeOffset updatedAt, CancellationToken cancellationToken = default);

    /// <summary>The ids of every question the person hid on this phone. By id alone, unlike a
    /// dismissal: a later stamp does not show it again.</summary>
    /// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone</remarks>
    IReadOnlySet<Guid> ReadHidden();

    /// <summary>Keeps that the person hid <paramref name="notificationIds"/> at
    /// <paramref name="hiddenAt"/>, all of them or none.</summary>
    Task AddHiddenAsync(IReadOnlyCollection<Guid> notificationIds, DateTimeOffset hiddenAt, CancellationToken cancellationToken = default);

    /// <summary>Forgets that <paramref name="notificationIds"/> were hidden, all of them or none.</summary>
    Task RemoveHiddenAsync(IReadOnlyCollection<Guid> notificationIds, CancellationToken cancellationToken = default);
}
