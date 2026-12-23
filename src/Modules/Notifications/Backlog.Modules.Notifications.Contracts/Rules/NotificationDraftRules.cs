using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Notifications.Contracts.Rules;

/// <summary>
/// The rules a <see cref="NotificationDraft"/> is held to, which need no stored notification (local
/// ADR 0079): the aggregate enforces them as it publishes, and
/// <see cref="PublishNotification.Command"/> asks them before its handler runs (local ADR 0085 §12).
/// Published here because a command's rule adapter sees this assembly and never the aggregate. Each
/// refusal says one of the <see cref="NotificationsErrors"/> messages, which
/// <see cref="NotificationsPublishedCodes"/> tells the published codes apart by.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.invariants.md#notification</remarks>
public static class NotificationDraftRules
{
    /// <summary>The most characters a title holds.</summary>
    public const int MaxTitleLength = 80;

    /// <summary>The most characters a summary holds.</summary>
    public const int MaxSummaryLength = 180;

    /// <summary>The most bytes of UTF-8 Markdown a body holds: 32 KB.</summary>
    public const int MaxBodyBytes = NotificationText.MaxBodyBytes;

    /// <summary>A question carries an answer spec and a subject; an alert carries no answer spec.</summary>
    public static readonly Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)> QuestionHasAnswerSpecAndSubject =
        Rule.Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)>(
            NotificationRuleIds.QuestionHasAnswerSpecAndSubject,
            draft => draft.Kind == NotificationKind.Question
                ? draft.HasAnswerSpec && draft.HasSubject
                : !draft.HasAnswerSpec,
            draft => draft.Kind == NotificationKind.Question
                ? NotificationsErrors.QuestionIncomplete().Message
                : NotificationsErrors.AlertWithAnswerSpecMessage);

    /// <summary>The kind is Alert or Question, and the severity info, warning or critical.</summary>
    public static readonly Guard<(NotificationKind Kind, NotificationSeverity Severity)> KindAndSeverityAreKnown =
        Rule.Guard<(NotificationKind Kind, NotificationSeverity Severity)>(
            NotificationRuleIds.KindAndSeverityAreKnown,
            draft => Enum.IsDefined(draft.Kind) && Enum.IsDefined(draft.Severity),
            draft => (Enum.IsDefined(draft.Kind) ? NotificationsErrors.UnknownSeverity() : NotificationsErrors.UnknownKind()).Message);

    /// <summary>The title holds at most 80 characters, the summary 180 and the body 32 KB of Markdown.</summary>
    public static readonly Guard<(int TitleLength, int SummaryLength, int BodyBytes)> ContentStaysWithinBounds =
        Rule.Guard<(int TitleLength, int SummaryLength, int BodyBytes)>(
            NotificationRuleIds.ContentStaysWithinBounds,
            content => content.TitleLength <= MaxTitleLength
                && content.SummaryLength <= MaxSummaryLength
                && content.BodyBytes <= MaxBodyBytes,
            content => (content.TitleLength > MaxTitleLength ? TooLong("title", MaxTitleLength, "characters")
                : content.SummaryLength > MaxSummaryLength ? TooLong("summary", MaxSummaryLength, "characters")
                : TooLong("body", MaxBodyBytes, "bytes of Markdown")).Message);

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

    private static Error TooLong(string field, int limit, string unit) =>
        NotificationsErrors.ContentTooLong(field, limit, unit, NotificationRuleIds.ContentStaysWithinBounds);
}
