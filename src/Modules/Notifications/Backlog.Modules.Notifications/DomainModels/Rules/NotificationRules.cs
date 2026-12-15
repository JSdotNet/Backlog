using Backlog.Modules.Notifications.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="Notification"/> enforces, one per invariant of
/// <c>.devbook/domain/notifications/domain.invariants.md#notification</c> the aggregate holds
/// (local ADR 0079). Each id is the chapter's <c>rule:</c>, kept in <see cref="NotificationRuleIds"/>,
/// and the <c>[ProofFact]</c> that proves it. The aggregate asks each rule through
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

    /// <summary>A question carries an answer spec and a subject; an alert carries no answer spec.</summary>
    public static readonly Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)> QuestionHasAnswerSpecAndSubject =
        Rule.Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)>(
            NotificationRuleIds.QuestionHasAnswerSpecAndSubject,
            draft => draft.Kind == NotificationKind.Question
                ? draft.HasAnswerSpec && draft.HasSubject
                : !draft.HasAnswerSpec,
            draft => draft.Kind == NotificationKind.Question
                ? "A question needs an answer spec and a subject."
                : "An alert carries no answer spec.");

    /// <summary>The kind is Alert or Question, and the severity info, warning or critical.</summary>
    public static readonly Guard<(NotificationKind Kind, NotificationSeverity Severity)> KindAndSeverityAreKnown =
        Rule.Guard<(NotificationKind Kind, NotificationSeverity Severity)>(
            NotificationRuleIds.KindAndSeverityAreKnown,
            draft => Enum.IsDefined(draft.Kind) && Enum.IsDefined(draft.Severity),
            "A notification is an alert or a question, of severity info, warning or critical.");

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

    /// <summary>The title holds at most 80 characters, the summary 180 and the body 32 KB of Markdown.</summary>
    public static readonly Guard<(int TitleLength, int SummaryLength, int BodyBytes)> ContentStaysWithinBounds =
        Rule.Guard<(int TitleLength, int SummaryLength, int BodyBytes)>(
            NotificationRuleIds.ContentStaysWithinBounds,
            content => content.TitleLength <= Notification.MaxTitleLength
                && content.SummaryLength <= Notification.MaxSummaryLength
                && content.BodyBytes <= Notification.MaxBodyBytes,
            "The title, summary or body runs past its bound.");

    /// <summary>
    /// An origin names its system; its system, place, asked-by and via are one line each within
    /// their bounds, and its link is an absolute <c>http</c> or <c>https</c> address.
    /// </summary>
    public static readonly Guard<NotificationOrigin> OriginStaysWithinBounds = Rule.Guard<NotificationOrigin>(
        NotificationRuleIds.OriginStaysWithinBounds,
        origin => NotificationContent.OriginProblem(origin) is null,
        origin => NotificationContent.OriginProblem(origin)?.Message ?? "The origin is out of bounds.");

    /// <summary>
    /// Only an alert carries actions, at most three, each with a one-line label of at most 40
    /// characters and a <c>backlog://window/…</c> link.
    /// </summary>
    public static readonly Guard<(IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)> OnlyAnAlertCarriesActions =
        Rule.Guard<(IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)>(
            NotificationRuleIds.OnlyAnAlertCarriesActions,
            offered => NotificationContent.ActionsProblem(offered.Actions, offered.Kind) is null,
            offered => NotificationContent.ActionsProblem(offered.Actions, offered.Kind)?.Message ?? "The actions are out of bounds.");

    /// <summary>
    /// A notification names at most six screenshots, each a png, jpeg or webp of at most 5 MB
    /// with a one-line name and the full path of the file.
    /// </summary>
    public static readonly Guard<IReadOnlyList<NotificationImage>> AtMostSixScreenshots = Rule.Guard<IReadOnlyList<NotificationImage>>(
        NotificationRuleIds.AtMostSixScreenshots,
        images => NotificationContent.ImagesProblem(images) is null,
        images => NotificationContent.ImagesProblem(images)?.Message ?? "The screenshots are out of bounds.");

    private static bool SettlesThisWay(NotificationKind kind, NotificationState to) => to switch
    {
        NotificationState.Acknowledged => kind == NotificationKind.Alert,
        NotificationState.Answered => kind == NotificationKind.Question,
        NotificationState.Closed => true,
        _ => false,
    };
}
