using Backlog.Modules.Notifications.Contracts;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.Domain.Rules;

/// <summary>
/// The rules the <see cref="Notification"/> enforces, one per invariant of
/// <c>.devbook/domain/notifications/domain.invariants.md#notification</c> the aggregate holds
/// (local ADR 0079). Each id is the chapter's <c>rule:</c>, kept in <see cref="NotificationRuleIds"/>,
/// and the <c>[ProofFact]</c> that proves it; the rules a draft alone answers are
/// <see cref="Contracts.Rules.NotificationDraftRules"/>. The aggregate asks each rule through
/// <see cref="Guard{T}.Check"/> and refuses with the <see cref="NotificationsErrors"/> factory that
/// keeps the refusal's type and message, coded with the rule's id (§3). The codes sources, the
/// MCP tools and the viewers' replicas match on (<c>notification.not_owner</c> and the rest) are
/// published at each edge through <see cref="NotificationsPublishedCodes"/>.
/// </summary>
public static class NotificationRules
{
    /// <summary>Only the owner instance that published a notification changes it.</summary>
    public static readonly Guard<(Guid Acting, Guid Owner)> OnlyTheOwnerChangesIt =
        Rule.Guard<(Guid Acting, Guid Owner)>(
            NotificationRuleIds.OnlyTheOwnerChangesIt,
            change => change.Acting == change.Owner,
            "Only the instance that published a notification changes it.");

    /// <summary>
    /// A notification moves once, from Open, to Acknowledged, Answered or Closed: only an alert
    /// is acknowledged and only a question is answered.
    /// </summary>
    public static readonly Guard<(NotificationKind Kind, NotificationState From, NotificationState To)> StateMovesOnceFromOpen =
        Rule.Guard<(NotificationKind Kind, NotificationState From, NotificationState To)>(
            NotificationRuleIds.StateMovesOnceFromOpen,
            move => move.From == NotificationState.Open && SettlesThisWay(move.Kind, move.To),
            move => $"A {move.Kind.ToString().ToLowerInvariant()} that is {move.From.ToString().ToLowerInvariant()} does not move to {move.To.ToString().ToLowerInvariant()}.");

    /// <summary>
    /// Only an open alert is acknowledged: a question is answered instead, and an alert already
    /// settled stays as it is. <see cref="Notification.Acknowledge"/> asks this rule alone, so its
    /// knockout is not masked by <see cref="StateMovesOnceFromOpen"/>.
    /// </summary>
    public static readonly Guard<(NotificationKind Kind, NotificationState State)> AcknowledgementSettlesOnlyAnOpenAlert =
        Rule.Guard<(NotificationKind Kind, NotificationState State)>(
            NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert,
            target => target.Kind == NotificationKind.Alert && target.State == NotificationState.Open,
            target => target.Kind == NotificationKind.Alert
                ? $"The alert is already {target.State.ToString().ToLowerInvariant()}."
                : "Only an alert is acknowledged.");

    /// <summary>The first valid reply becomes the answer; a question already answered takes no other.</summary>
    public static readonly Guard<NotificationState> QuestionHasAtMostOneAnswer = Rule.Guard<NotificationState>(
        NotificationRuleIds.QuestionHasAtMostOneAnswer,
        state => state != NotificationState.Answered,
        "The question is already answered.");

    private static bool SettlesThisWay(NotificationKind kind, NotificationState to) => to switch
    {
        NotificationState.Acknowledged => kind == NotificationKind.Alert,
        NotificationState.Answered => kind == NotificationKind.Question,
        NotificationState.Closed => true,
        _ => false,
    };
}
