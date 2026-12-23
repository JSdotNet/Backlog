using System.Text;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;

namespace Backlog.Modules.Notifications.Contracts.Rules;

/// <summary>
/// Asks <see cref="NotificationDraftRules.KindAndSeverityAreKnown"/> about a draft's kind and severity.
/// </summary>
public sealed class DraftKindAndSeverityAreKnown : RuleAdapter<NotificationDraft, (NotificationKind Kind, NotificationSeverity Severity)>
{
    /// <inheritdoc />
    protected override Guard<(NotificationKind Kind, NotificationSeverity Severity)> Guard => NotificationDraftRules.KindAndSeverityAreKnown;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out (NotificationKind Kind, NotificationSeverity Severity) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Kind, model.Severity);
        return true;
    }
}

/// <summary>
/// Asks <see cref="NotificationDraftRules.ContentStaysWithinBounds"/> about a draft's title, summary and body, the first two
/// trimmed as the notification keeps them.
/// </summary>
public sealed class DraftContentStaysWithinBounds : RuleAdapter<NotificationDraft, (int TitleLength, int SummaryLength, int BodyBytes)>
{
    /// <inheritdoc />
    protected override Guard<(int TitleLength, int SummaryLength, int BodyBytes)> Guard => NotificationDraftRules.ContentStaysWithinBounds;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out (int TitleLength, int SummaryLength, int BodyBytes) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Title?.Trim().Length ?? 0, model.Summary?.Trim().Length ?? 0, Encoding.UTF8.GetByteCount(model.BodyMarkdown ?? string.Empty));
        return true;
    }
}

/// <summary>
/// Asks <see cref="NotificationDraftRules.QuestionHasAnswerSpecAndSubject"/> about a draft.
/// </summary>
public sealed class DraftQuestionHasAnswerSpecAndSubject : RuleAdapter<NotificationDraft, (NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)>
{
    /// <inheritdoc />
    protected override Guard<(NotificationKind Kind, bool HasAnswerSpec, bool HasSubject)> Guard => NotificationDraftRules.QuestionHasAnswerSpecAndSubject;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out (NotificationKind Kind, bool HasAnswerSpec, bool HasSubject) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Kind, model.Answer is not null, model.Subject is not null);
        return true;
    }
}

/// <summary>
/// Asks <see cref="NotificationDraftRules.OriginStaysWithinBounds"/> about a draft's origin, when it names one.
/// </summary>
public sealed class DraftOriginStaysWithinBounds : RuleAdapter<NotificationDraft, NotificationOrigin>
{
    /// <inheritdoc />
    protected override Guard<NotificationOrigin> Guard => NotificationDraftRules.OriginStaysWithinBounds;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out NotificationOrigin input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Origin!;
        return model.Origin is not null;
    }
}

/// <summary>
/// Asks <see cref="NotificationDraftRules.OnlyAnAlertCarriesActions"/> about a draft's actions, none counting as an
/// empty list.
/// </summary>
public sealed class DraftOnlyAnAlertCarriesActions : RuleAdapter<NotificationDraft, (IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)>
{
    /// <inheritdoc />
    protected override Guard<(IReadOnlyList<NotificationAction> Actions, NotificationKind Kind)> Guard => NotificationDraftRules.OnlyAnAlertCarriesActions;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out (IReadOnlyList<NotificationAction> Actions, NotificationKind Kind) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Actions ?? [], model.Kind);
        return true;
    }
}

/// <summary>
/// Asks <see cref="NotificationDraftRules.AtMostSixScreenshots"/> about a draft's screenshots, none counting as an
/// empty list.
/// </summary>
public sealed class DraftNamesAtMostSixScreenshots : RuleAdapter<NotificationDraft, IReadOnlyList<NotificationImage>>
{
    /// <inheritdoc />
    protected override Guard<IReadOnlyList<NotificationImage>> Guard => NotificationDraftRules.AtMostSixScreenshots;

    /// <inheritdoc />
    protected override bool TryMap(NotificationDraft model, out IReadOnlyList<NotificationImage> input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Images ?? [];
        return true;
    }
}
