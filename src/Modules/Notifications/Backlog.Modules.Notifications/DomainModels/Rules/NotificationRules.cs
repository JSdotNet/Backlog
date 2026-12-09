using Backlog.Modules.Notifications.Abstractions;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="Notification"/> enforces, one per invariant of
/// <c>.devbook/domain/notifications/domain.invariants.md#notification</c> the aggregate holds
/// (local ADR 0079). Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves
/// it. The aggregate asks each rule through <see cref="Guard{T}.Check"/> and refuses with the
/// code the chapter publishes (<c>notification.not_owner</c> and the rest): sources, the MCP
/// tools and the viewers' replicas match on those codes, so the rule id travels in the rule, the
/// chapter and the proof rather than on the wire.
/// </summary>
public static class NotificationRules
{
    /// <summary>Only the owner instance that published a notification changes it.</summary>
    public static readonly Guard<(Guid Acting, Guid Owner)> OnlyTheOwnerChangesIt =
        Rule.Guard<(Guid Acting, Guid Owner)>(
            "notifications.notification.only-the-owner-changes-it",
            change => change.Acting == change.Owner,
            "Only the instance that published a notification changes it.");

    /// <summary>A question carries an answer spec and a subject; an alert carries no answer spec.</summary>
    public static readonly Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)> QuestionHasAnswerSpecAndSubject =
        Rule.Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)>(
            "notifications.notification.question-has-answer-spec-and-subject",
            draft => draft.Kind == NotificationKind.Question
                ? draft.HasAnswerSpec && draft.HasSubject
                : !draft.HasAnswerSpec,
            draft => draft.Kind == NotificationKind.Question
                ? "A question needs an answer spec and a subject."
                : "An alert carries no answer spec.");

    /// <summary>The kind is Alert or Question, and the severity info, warning or critical.</summary>
    public static readonly Guard<(NotificationKind Kind, NotificationSeverity Severity)> KindAndSeverityAreKnown =
        Rule.Guard<(NotificationKind Kind, NotificationSeverity Severity)>(
            "notifications.notification.kind-and-severity-are-known",
            draft => Enum.IsDefined(draft.Kind) && Enum.IsDefined(draft.Severity),
            "A notification is an alert or a question, of severity info, warning or critical.");

    /// <summary>
    /// A notification moves once, from Open, to Acknowledged, Answered or Closed: only an alert
    /// is acknowledged and only a question is answered.
    /// </summary>
    public static readonly Guard<(NotificationKind Kind, NotificationState From, NotificationState To)> StateMovesOnceFromOpen =
        Rule.Guard<(NotificationKind Kind, NotificationState From, NotificationState To)>(
            "notifications.notification.state-moves-once-from-open",
            move => move.From == NotificationState.Open && SettlesThisWay(move.Kind, move.To),
            move => $"A {move.Kind.ToString().ToLowerInvariant()} that is {move.From.ToString().ToLowerInvariant()} does not move to {move.To.ToString().ToLowerInvariant()}.");

    /// <summary>
    /// Only an open alert is acknowledged: a question is answered instead, and an alert already
    /// settled stays as it is. <see cref="Notification.Acknowledge"/> asks this rule alone, so its
    /// knockout is not masked by <see cref="StateMovesOnceFromOpen"/>.
    /// </summary>
    public static readonly Guard<(NotificationKind Kind, NotificationState State)> AcknowledgementSettlesOnlyAnOpenAlert =
        Rule.Guard<(NotificationKind Kind, NotificationState State)>(
            "notifications.notification.acknowledgement-settles-only-an-open-alert",
            target => target.Kind == NotificationKind.Alert && target.State == NotificationState.Open,
            target => target.Kind == NotificationKind.Alert
                ? $"The alert is already {target.State.ToString().ToLowerInvariant()}."
                : "Only an alert is acknowledged.");

    /// <summary>The first valid reply becomes the answer; a question already answered takes no other.</summary>
    public static readonly Guard<NotificationState> QuestionHasAtMostOneAnswer = Rule.Guard<NotificationState>(
        "notifications.notification.question-has-at-most-one-answer",
        state => state != NotificationState.Answered,
        "The question is already answered.");

    /// <summary>The title holds at most 80 characters, the summary 180 and the body 32 KB of Markdown.</summary>
    public static readonly Guard<(int TitleLength, int SummaryLength, int BodyBytes)> ContentStaysWithinBounds =
        Rule.Guard<(int TitleLength, int SummaryLength, int BodyBytes)>(
            "notifications.notification.content-stays-within-bounds",
            content => content.TitleLength <= Notification.MaxTitleLength
                && content.SummaryLength <= Notification.MaxSummaryLength
                && content.BodyBytes <= Notification.MaxBodyBytes,
            "The title, summary or body runs past its bound.");

    /// <summary>
    /// An origin names its system; its system, place, asked-by and via are one line each within
    /// their bounds, and its link is an absolute <c>http</c> or <c>https</c> address.
    /// </summary>
    public static readonly Guard<NotificationOrigin> OriginStaysWithinBounds = Rule.Guard<NotificationOrigin>(
        "notifications.notification.origin-stays-within-bounds",
        origin => NotificationContent.OriginProblem(origin) is null,
        origin => NotificationContent.OriginProblem(origin)?.Message ?? "The origin is out of bounds.");

    /// <summary>
    /// Only an alert carries actions, at most three, each with a one-line label of at most 40
    /// characters and a <c>backlog://window/…</c> link.
    /// </summary>
    public static readonly Guard<(IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)> OnlyAnAlertCarriesActions =
        Rule.Guard<(IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)>(
            "notifications.notification.only-an-alert-carries-actions",
            offered => NotificationContent.ActionsProblem(offered.Actions, offered.Kind) is null,
            offered => NotificationContent.ActionsProblem(offered.Actions, offered.Kind)?.Message ?? "The actions are out of bounds.");

    /// <summary>
    /// A notification names at most six screenshots, each a png, jpeg or webp of at most 5 MB
    /// with a one-line name and the full path of the file.
    /// </summary>
    public static readonly Guard<IReadOnlyList<NotificationImage>> AtMostSixScreenshots = Rule.Guard<IReadOnlyList<NotificationImage>>(
        "notifications.notification.at-most-six-screenshots",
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
