namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// The id of every rule the Notification enforces, named once: each is the <c>rule:</c> of its
/// invariant in <c>.devbook/domain/notifications/domain.invariants.md</c> and the code of the
/// <see cref="Error"/> the rule refuses with (local ADR 0079 §3). The rules declare themselves
/// with these ids, and <see cref="NotificationsErrors"/> codes their refusals with them; every
/// published edge turns them back into the codes it publishes through
/// <see cref="NotificationsPublishedCodes"/>.
/// </summary>
public static class NotificationRuleIds
{
    // --- Notification (.devbook/domain/notifications/domain.invariants.md#notification) ---

    public const string OnlyTheOwnerChangesIt = "notifications.notification.only-the-owner-changes-it";

    public const string QuestionHasAnswerSpecAndSubject = "notifications.notification.question-has-answer-spec-and-subject";

    public const string KindAndSeverityAreKnown = "notifications.notification.kind-and-severity-are-known";

    public const string StateMovesOnceFromOpen = "notifications.notification.state-moves-once-from-open";

    public const string AcknowledgementSettlesOnlyAnOpenAlert = "notifications.notification.acknowledgement-settles-only-an-open-alert";

    public const string QuestionHasAtMostOneAnswer = "notifications.notification.question-has-at-most-one-answer";

    public const string ContentStaysWithinBounds = "notifications.notification.content-stays-within-bounds";

    public const string OriginStaysWithinBounds = "notifications.notification.origin-stays-within-bounds";

    public const string OnlyAnAlertCarriesActions = "notifications.notification.only-an-alert-carries-actions";

    public const string AtMostSixScreenshots = "notifications.notification.at-most-six-screenshots";

    // --- Reply (.devbook/domain/notifications/domain.invariants.md#reply) -----------------

    public const string FitsTheAnswerSpec = "notifications.reply.fits-the-answer-spec";

    public const string ChoiceThatTakesTextComesWithText = "notifications.reply.choice-that-takes-text-comes-with-text";

    public const string ClosedQuestionTakesNoReply = "notifications.reply.closed-question-takes-no-reply";

    public const string OwnerOnlyQuestionTakesOwnersReply = "notifications.reply.owner-only-question-takes-owners-reply";
}
