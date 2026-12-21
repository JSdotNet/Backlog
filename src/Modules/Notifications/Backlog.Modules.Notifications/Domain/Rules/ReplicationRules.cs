using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.Domain.Rules;

/// <summary>
/// The rule the notification exchange holds a reply to before the owner's gate takes it (local
/// ADR 0079), asked by <c>Sync/NotificationReplication</c>. It is refused with the published
/// <c>reply.foreign_owner</c> rather than its rule id, so it stays apart from <see cref="ReplyRules"/>,
/// whose refusals are mapped through <c>NotificationsPublishedCodes</c>.
/// </summary>
public static class ReplicationRules
{
    /// <summary>
    /// A reply, an acknowledgement included, is accepted only from a device under the same owner
    /// as the notification (<c>.devbook/domain/notifications/domain.invariants.md#reply</c>, local
    /// ADR 0079). Asked of every reply before the owner's gate takes it, as the owner's second
    /// check after the service's partition (ADR 0039 §2); a refusal is answered with
    /// <c>reply.foreign_owner</c>, the code the phone and the extension already read.
    /// </summary>
    public static readonly Guard<(Guid ReplyOwner, Guid Owner)> ReplyComesFromTheSameOwner =
        Rule.Guard<(Guid ReplyOwner, Guid Owner)>(
            "notifications.reply.comes-from-the-same-owner",
            pair => pair.ReplyOwner == pair.Owner,
            "The reply comes from a device under another owner.");
}
