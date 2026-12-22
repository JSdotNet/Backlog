using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;

namespace Backlog.Modules.Sync.Adapters.Notifications;

/// <summary>
/// How far this owner instance has got in carrying its notifications, and what it decided about
/// the replies it rejected.
/// <para>
/// No watermark: the exchange compares the open notifications with <see cref="Tracked"/>, so one
/// not yet pushed is new and one pushed open that is closed now has settled and goes again.
/// </para>
/// </summary>
/// <param name="Tracked">Every notification this instance has pushed or still has to.</param>
/// <param name="LastReplyPoll">When the replies were last listed, or null.</param>
/// <param name="OwnerId">The owner the progress was recorded under.</param>
/// <param name="DeviceId">The sync device the progress was recorded under.</param>
/// <param name="SettledSwept">Whether this state has looked once for the recently settled
/// notifications it does not track. False for a state that is new, was unreadable, or predates
/// the flag, so the next exchange pushes their settled state to a replica that may still hold
/// them open.</param>
public sealed record NotificationSyncState(
    IReadOnlyDictionary<Guid, TrackedNotification> Tracked,
    DateTimeOffset? LastReplyPoll = null,
    Guid? OwnerId = null,
    Guid? DeviceId = null,
    bool SettledSwept = false)
{
    /// <summary>A state that has got nowhere.</summary>
    public static NotificationSyncState Nowhere { get; } = new(new Dictionary<Guid, TrackedNotification>());
}

/// <summary>One notification as this exchange last pushed it.</summary>
/// <param name="PushedState">The wire state it was last pushed in, or null when it never was.</param>
/// <param name="Dirty">Whether it changed since that push and has to go again.</param>
/// <param name="RejectedReplies">The replies the owner rejected, carried on every push.</param>
/// <param name="SettledAt">When it left Open, once a push has said so — what lets a settled
/// entry be forgotten after the replica has expired it.</param>
/// <param name="PushedAt">The stamp the last push carried; the next is always later, so a clock
/// that stepped back cannot make the replica drop a change as stale.</param>
/// <param name="Withheld">Whether the last push left it out (refused, or its id held under
/// another owner instance), so the presence refresh does not offer it again.</param>
/// <param name="Attachments">The screenshots on the attachment store as the pushes name them,
/// once every image is uploaded or left out; null while that is still to do, and cleared when the
/// service answers one is missing (local ADR 0039 §7).</param>
public sealed record TrackedNotification(
    string? PushedState,
    bool Dirty,
    IReadOnlyList<NotificationReplyRejection> RejectedReplies,
    DateTimeOffset? SettledAt = null,
    DateTimeOffset? PushedAt = null,
    bool Withheld = false,
    IReadOnlyList<AttachmentMetadata>? Attachments = null);

/// <summary>
/// Where this device keeps its notification-exchange progress between runs — its own store,
/// for the reason every other feed keeps one: the exchanges fail separately.
/// </summary>
public interface INotificationSyncStateStore
{
    /// <summary>Where this device has got to.</summary>
    NotificationSyncState Current { get; }

    /// <summary>Records the state, replacing what was there. Throws and leaves
    /// <see cref="Current"/> alone when it cannot.</summary>
    void Save(NotificationSyncState state);

    /// <summary>Where the progress is kept.</summary>
    string StorePath { get; }
}
