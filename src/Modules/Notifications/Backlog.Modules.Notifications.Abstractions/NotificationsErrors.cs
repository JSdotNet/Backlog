
namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// Every way publishing, closing or answering a notification can be refused, named once.
/// <para>
/// A refusal a named rule makes is coded with that rule's id — the <c>rule:</c> of its invariant
/// in <c>.devbook/domain/notifications/domain.invariants.md</c>, kept in
/// <see cref="NotificationRuleIds"/> (local ADR 0079 §3) — and keeps the error type and the
/// message it always had. Where several rules make the same refusal the factory takes the rule
/// that made it. The codes the sources, the MCP tools and the viewers' replicas match on
/// (<c>notification.not_owner</c> and the rest) are each edge's to publish, through the one
/// mapping <see cref="NotificationsPublishedCodes"/>, which tells them apart by these messages.
/// </para>
/// <para>
/// A refusal no rule makes — a missing title, source or id, a notification not found, a reply
/// to another owner instance, a check an edge makes before the aggregate does — keeps the code
/// it has always published.
/// </para>
/// </summary>
public static class NotificationsErrors
{
    /// <summary>The message <see cref="AlertWithAnswerSpec"/> refuses with, which the mapping
    /// tells apart from <see cref="QuestionIncomplete"/>'s.</summary>
    internal const string AlertWithAnswerSpecMessage = "An alert carries no answer spec.";

    /// <summary>The message <see cref="UnknownKind"/> refuses with, which the mapping tells
    /// apart from <see cref="UnknownSeverity"/>'s.</summary>
    internal const string UnknownKindMessage = "A notification is an alert or a question.";

    /// <summary>The message <see cref="ReplyClosed(NotificationKind)"/> refuses an alert's
    /// acknowledgement with, which the mapping publishes as <c>reply.closed</c>.</summary>
    internal const string AlertClosedMessage = "The alert was closed, so it takes no acknowledgement.";

    /// <summary>The messages <see cref="WrongKind"/> refuses with, which the mapping tells apart
    /// from <see cref="AlreadySettled"/>'s.</summary>
    internal const string AlertIsAcknowledgedMessage = "An alert is acknowledged, not answered.";

    /// <inheritdoc cref="AlertIsAcknowledgedMessage"/>
    internal const string QuestionIsAnsweredMessage = "A question is answered, not acknowledged.";

    /// <summary>What every <see cref="ContentTooLong(string, int, string, string)"/> message
    /// holds and no origin or action reason does, which the mapping tells them apart by.</summary>
    internal const string ContentTooLongInfix = " holds at most ";

    // --- Notification (.devbook/domain/notifications/domain.invariants.md#notification) ---

    public static Error NotOwner() =>
        Error.Conflict(NotificationRuleIds.OnlyTheOwnerChangesIt, "Only the instance that published a notification changes it.");

    public static Error QuestionIncomplete() =>
        Error.Validation(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, "A question needs an answer spec and a subject.");

    public static Error AlertWithAnswerSpec() =>
        Error.Validation(NotificationRuleIds.QuestionHasAnswerSpecAndSubject, AlertWithAnswerSpecMessage);

    public static Error UnknownKind() =>
        Error.Validation(NotificationRuleIds.KindAndSeverityAreKnown, UnknownKindMessage);

    public static Error UnknownSeverity() =>
        Error.Validation(NotificationRuleIds.KindAndSeverityAreKnown, "A notification's severity is info, warning or critical.");

    /// <summary>A notification already settled, refused by <paramref name="rule"/>:
    /// <see cref="NotificationRuleIds.StateMovesOnceFromOpen"/> or
    /// <see cref="NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert"/>.</summary>
    public static Error AlreadySettled(NotificationState state, string rule) =>
        Error.Conflict(rule, $"The notification is already {state.ToString().ToLowerInvariant()}.");

    /// <summary>A question acknowledged or an alert answered, refused by <paramref name="rule"/>:
    /// <see cref="NotificationRuleIds.StateMovesOnceFromOpen"/> or
    /// <see cref="NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert"/>.</summary>
    public static Error WrongKind(NotificationKind kind, string rule) =>
        Error.Conflict(rule, kind == NotificationKind.Alert ? AlertIsAcknowledgedMessage : QuestionIsAnsweredMessage);

    public static Error AlreadyAnswered() =>
        Error.Conflict(NotificationRuleIds.QuestionHasAtMostOneAnswer, "The question is already answered.");

    /// <summary>Content past its bound, refused by <paramref name="rule"/>:
    /// <see cref="NotificationRuleIds.ContentStaysWithinBounds"/>,
    /// <see cref="NotificationRuleIds.OriginStaysWithinBounds"/> or
    /// <see cref="NotificationRuleIds.OnlyAnAlertCarriesActions"/>.</summary>
    public static Error ContentTooLong(string field, int limit, string unit, string rule) =>
        Error.Validation(rule, ContentTooLongMessage(field, limit, unit));

    /// <summary>Content past its bound that an edge finds before the aggregate does, under the
    /// code it publishes, <c>notification.content_too_long</c>.</summary>
    public static Error ContentTooLong(string field, int limit, string unit) =>
        Error.Validation(NotificationsPublishedCodes.ContentTooLong, ContentTooLongMessage(field, limit, unit));

    public static Error TitleRequired() =>
        Error.Validation("notification.title_required", "A notification needs a one-line title.");

    public static Error IdRequired() =>
        Error.Validation("notification.id_required", "A notification a source names by its own id needs an id that is not empty.");

    public static Error SourceRequired() =>
        Error.Validation("notification.source_required", "A notification names its source context and key.");

    public static Error SubjectIncomplete() =>
        Error.Validation("notification.subject_incomplete", "A subject is named by its context, its type and its id.");

    public static Error OriginInvalid(string reason) =>
        Error.Validation(NotificationRuleIds.OriginStaysWithinBounds, reason);

    public static Error ActionInvalid(string reason) =>
        Error.Validation(NotificationRuleIds.OnlyAnAlertCarriesActions, reason);

    /// <summary>Screenshots out of bounds, refused by
    /// <see cref="NotificationRuleIds.AtMostSixScreenshots"/>.</summary>
    public static Error ImageInvalid(string reason, string rule) =>
        Error.Validation(rule, reason);

    /// <summary>An image an edge refuses before the aggregate sees it, under the code it
    /// publishes, <c>notification.image_invalid</c>.</summary>
    public static Error ImageInvalid(string reason) =>
        Error.Validation(NotificationsPublishedCodes.ImageInvalid, reason);

    /// <summary>An image an agent named by a path the app will not read (local ADR 0039 §8): not
    /// a plain path on a local fixed drive, outside every registered checkout, under a
    /// <c>.git</c> folder, reached through a link, or really somewhere else. One message for
    /// every reason and never the path, so the answer says nothing of whether a file outside
    /// exists.</summary>
    public static Error ImageNotAllowed(int place) =>
        Error.Validation(
            "notification.image_not_allowed",
            $"Image {place}: an image is a file on a local drive inside a registered clone or one of its worktrees, reached through no link and outside .git.");

    /// <summary>An image an agent named inside a registered checkout that is absent or cannot be
    /// read (local ADR 0039 §8).</summary>
    public static Error ImageNotFound(int place) =>
        Error.NotFound("notification.image_not_found", $"Image {place}: there is no file there this app can read.");

    public static Error OtherSubject() =>
        Error.Validation("notification.other_subject", "The notification is about another subject.");

    public static Error InvalidAnswerSpec(string reason) =>
        Error.Validation("notification.invalid_answer_spec", reason);

    public static Error NotFound(Guid notificationId) =>
        Error.NotFound("notification.not_found", $"There is no notification {notificationId}.");

    // --- Reply (.devbook/domain/notifications/domain.invariants.md#reply) -----------------

    /// <summary>A reply that does not fit the question, refused by <paramref name="rule"/>:
    /// <see cref="NotificationRuleIds.FitsTheAnswerSpec"/> or
    /// <see cref="NotificationRuleIds.ChoiceThatTakesTextComesWithText"/>.</summary>
    public static Error ReplyInvalid(string reason, string rule) =>
        Error.Validation(rule, reason);

    /// <summary>A reply refused for a reason no rule names — one that answers another
    /// notification — under the code it publishes, <c>reply.invalid</c>.</summary>
    public static Error ReplyInvalid(string reason) =>
        Error.Validation(NotificationsPublishedCodes.ReplyInvalid, reason);

    public static Error ReplyClosed() =>
        Error.Conflict(NotificationRuleIds.ClosedQuestionTakesNoReply, "The question was closed, so it takes no answer.");

    /// <summary>A reply that reached a closed notification, worded for the kind it reached: a
    /// question's refused by <see cref="NotificationRuleIds.ClosedQuestionTakesNoReply"/>, an
    /// alert's acknowledgement by <see cref="NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert"/>.
    /// Both are published as <c>reply.closed</c>.</summary>
    public static Error ReplyClosed(NotificationKind kind) =>
        kind == NotificationKind.Alert
            ? Error.Conflict(NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert, AlertClosedMessage)
            : ReplyClosed();

    public static Error ReplyOwnerOnly() =>
        Error.Conflict(NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply, "This question is answered only on the desktop that asked it.");

    /// <summary>A reply from a device under another account. Checked by the sync service and
    /// again by the owner once the replica carries the account (ADR 0039 §2).</summary>
    public static Error ReplyForeignOwner() =>
        Error.Conflict("reply.foreign_owner", "The reply comes from a device under another owner.");

    /// <summary>A reply from a device that is not one of the owner's paired devices now —
    /// revoked, or never one of them. Rejected before the reply is accepted, so the
    /// notification stays open and a paired device can still answer it (ADR 0058, Phase 2).</summary>
    public static Error ReplyUnpairedDevice() =>
        Error.Conflict("reply.unpaired_device", "The reply comes from a device that is not paired now.");

    public static Error ReplyWrongInstance() =>
        Error.Conflict("reply.wrong_instance", "The reply is addressed to another owner instance.");

    // --- The module ----------------------------------------------------------------------

    public static Error ViewerOnly() =>
        Error.Conflict("notifications.viewer_only", "This device shows notifications and never publishes or changes one.");

    public static Error NotAvailable() =>
        Error.Conflict("notifications.not_available", "Notifications are switched off on this device.");

    private static string ContentTooLongMessage(string field, int limit, string unit) =>
        $"The {field}{ContentTooLongInfix}{limit} {unit}.";
}
