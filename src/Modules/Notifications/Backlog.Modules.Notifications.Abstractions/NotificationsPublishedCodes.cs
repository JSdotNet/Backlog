namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// The one mapping from a notification refusal to the code its edges publish (local ADR 0079
/// §3). Inside the context a refusal a named rule makes is coded with the rule's id
/// (<see cref="NotificationRuleIds"/>); the MCP tools, the viewers' replicas the phone and the
/// editor extension read, and the screens that match on a code all answer with the code they
/// always published — <c>notification.not_owner</c>, <c>reply.closed</c> and the rest — so each
/// edge asks this mapping once, as it crosses. The message and the error type never change.
/// <para>
/// A rule that makes one refusal maps to its one code. Where a rule makes two, the message
/// <see cref="NotificationsErrors"/> wrote tells them apart, since an <see cref="Error"/> carries
/// nothing else: <see cref="NotificationRuleIds.KindAndSeverityAreKnown"/> is
/// <c>notification.unknown_kind</c> for the kind's message, else <c>notification.unknown_severity</c>;
/// <see cref="NotificationRuleIds.QuestionHasAnswerSpecAndSubject"/> is
/// <c>notification.alert_with_answer_spec</c> for the alert's message, else
/// <c>notification.question_incomplete</c>; <see cref="NotificationRuleIds.StateMovesOnceFromOpen"/>
/// and <see cref="NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert"/> are
/// <c>notification.wrong_kind</c> for one of the two wrong-kind messages, else
/// <c>notification.already_settled</c>; and <see cref="NotificationRuleIds.OriginStaysWithinBounds"/>
/// and <see cref="NotificationRuleIds.OnlyAnAlertCarriesActions"/> are
/// <c>notification.content_too_long</c> for a message that says a part "holds at most" its bound,
/// else <c>notification.origin_invalid</c> or <c>notification.action_invalid</c>. Every message
/// is the factory's own, so the test that walks every rule pins each pair.
/// </para>
/// <para>
/// A code that is no rule id — a refusal no rule makes, or one already published — is answered
/// as it is.
/// </para>
/// </summary>
public static class NotificationsPublishedCodes
{
    public const string NotOwner = "notification.not_owner";

    public const string QuestionIncomplete = "notification.question_incomplete";

    public const string AlertWithAnswerSpec = "notification.alert_with_answer_spec";

    public const string UnknownKind = "notification.unknown_kind";

    public const string UnknownSeverity = "notification.unknown_severity";

    public const string AlreadySettled = "notification.already_settled";

    public const string WrongKind = "notification.wrong_kind";

    public const string AlreadyAnswered = "notification.already_answered";

    public const string ContentTooLong = "notification.content_too_long";

    public const string OriginInvalid = "notification.origin_invalid";

    public const string ActionInvalid = "notification.action_invalid";

    public const string ImageInvalid = "notification.image_invalid";

    public const string ReplyInvalid = "reply.invalid";

    public const string ReplyClosed = "reply.closed";

    public const string ReplyOwnerOnly = "reply.owner_only";

    /// <summary>The code <paramref name="error"/> is published under.</summary>
    public static string For(Error error) => For(error.Code, error.Message);

    /// <summary>The code a refusal coded <paramref name="code"/> with <paramref name="message"/>
    /// is published under: the rule's published code for a rule id, else
    /// <paramref name="code"/> as it is.</summary>
    public static string For(string code, string message)
    {
        ArgumentNullException.ThrowIfNull(code);
        message ??= string.Empty;

        return code switch
        {
            NotificationRuleIds.OnlyTheOwnerChangesIt => NotOwner,
            NotificationRuleIds.QuestionHasAnswerSpecAndSubject =>
                Says(message, NotificationsErrors.AlertWithAnswerSpecMessage) ? AlertWithAnswerSpec : QuestionIncomplete,
            NotificationRuleIds.KindAndSeverityAreKnown =>
                Says(message, NotificationsErrors.UnknownKindMessage) ? UnknownKind : UnknownSeverity,
            NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert when Says(message, NotificationsErrors.AlertClosedMessage) => ReplyClosed,
            NotificationRuleIds.StateMovesOnceFromOpen or NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert =>
                Says(message, NotificationsErrors.AlertIsAcknowledgedMessage) || Says(message, NotificationsErrors.QuestionIsAnsweredMessage)
                    ? WrongKind
                    : AlreadySettled,
            NotificationRuleIds.QuestionHasAtMostOneAnswer => AlreadyAnswered,
            NotificationRuleIds.ContentStaysWithinBounds => ContentTooLong,
            NotificationRuleIds.OriginStaysWithinBounds => IsContentTooLong(message) ? ContentTooLong : OriginInvalid,
            NotificationRuleIds.OnlyAnAlertCarriesActions => IsContentTooLong(message) ? ContentTooLong : ActionInvalid,
            NotificationRuleIds.AtMostSixScreenshots => ImageInvalid,
            NotificationRuleIds.FitsTheAnswerSpec or NotificationRuleIds.ChoiceThatTakesTextComesWithText => ReplyInvalid,
            NotificationRuleIds.ClosedQuestionTakesNoReply => ReplyClosed,
            NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply => ReplyOwnerOnly,
            _ => code,
        };
    }

    /// <summary><paramref name="error"/> under its published code, its message and type unchanged.</summary>
    public static Error Published(Error error) => error with { Code = For(error) };

    /// <summary>The result as it is, or its refusal under its published code.</summary>
    public static Result Published(this Result result) => result switch
    {
        Ok => result,
        Failure { Error: var error } => Result.Failure(Published(error)),
    };

    /// <summary>The value as it is, or the refusal under its published code.</summary>
    public static Result<T> Published<T>(this Result<T> result) => result switch
    {
        Ok<T> => result,
        Failure { Error: var error } => Result.Failure<T>(Published(error)),
    };

    private static bool Says(string message, string expected) => string.Equals(message, expected, StringComparison.Ordinal);

    private static bool IsContentTooLong(string message) =>
        message.Contains(NotificationsErrors.ContentTooLongInfix, StringComparison.Ordinal);
}
