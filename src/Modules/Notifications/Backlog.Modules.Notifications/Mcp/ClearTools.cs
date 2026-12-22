
using Backlog.Modules.Notifications.Contracts;


namespace Backlog.Modules.Notifications.Mcp;

/// <summary><c>clear_notifications</c>: the person's request, through an agent, to settle the open
/// notifications this owner holds older than a cutoff, through the app's own settle paths.
/// <c>work:admin</c>, so Windows Hello asks every call (local ADR 0093 §11 and §17).</summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-person-clears-older-notifications-through-an-agent
/// Rule: .devbook/domain/notifications/requirements.md#requirement-clearing-closes-a-question-only-when-asked-and-nobody-waits-on-it</remarks>
/// <remarks>The constants <see cref="Backlog.Modules.Notifications.ClearNotifications"/> answers with.</remarks>
public static class ClearTools
{
    internal const string ClearNotifications = global::Backlog.Modules.Notifications.ClearNotifications.Tool.Name;

    /// <summary>The cutoff a call that names none takes: the week a settled notification stays in
    /// the centre (<see cref="NotificationView.SettledWindow"/>).</summary>
    internal const int DefaultOlderThanDays = 7;

    /// <summary>The shortest cutoff: something published minutes ago is never swept.</summary>
    internal const int MinOlderThanDays = 1;

    /// <summary>The longest cutoff, ten years, which keeps the date arithmetic in range.</summary>
    internal const int MaxOlderThanDays = 3650;

    /// <summary>The reason a question closes with when the call gives none.</summary>
    internal const string DefaultReason = "Cleared on the person's request";

    /// <summary>The outcome tokens of a settled notification.</summary>
    internal const string AcknowledgedOutcome = "acknowledged";

    internal const string ClosedOutcome = "closed";

    /// <summary>The reason tokens of a skipped notification; any other is the refusal's code.</summary>
    internal const string QuestionNotIncluded = "question_not_included";

    internal const string WaitingInSession = "waiting_in_session";

    internal const string AlreadySettled = "already_settled";

    internal const string GateQuestion = "gate_question";

    /// <summary>The subject a Factory gate's question is about, as
    /// <c>NotificationGateNotices</c> publishes it. Spelled out here because Notifications
    /// references no Factory code; public so the composition's tests, which see both modules,
    /// hold the two spellings together (<c>ClearToolsGateSubjectTests</c>).</summary>
    public const string FactoryGateContext = "factory";

    /// <summary>The subject type of a Factory gate's question; see <see cref="FactoryGateContext"/>.</summary>
    public const string FactoryGateSubjectType = "run-gate";

}

/// <summary>What <c>clear_notifications</c> answers.</summary>
/// <param name="Cutoff">Notifications published before this moment were considered.</param>
/// <param name="Settled">What it settled, oldest first.</param>
/// <param name="Skipped">What it left open, oldest first, each with why.</param>
public sealed record ClearNotificationsPayload(
    DateTimeOffset Cutoff,
    IReadOnlyList<ClearedNotificationPayload> Settled,
    IReadOnlyList<SkippedNotificationPayload> Skipped);

/// <summary>One notification <c>clear_notifications</c> settled.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Kind"><c>alert</c> or <c>question</c>.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="CreatedAt">When it was published.</param>
/// <param name="Outcome"><c>acknowledged</c> for an alert, <c>closed</c> for a question.</param>
public sealed record ClearedNotificationPayload(Guid Id, string Kind, string Title, DateTimeOffset CreatedAt, string Outcome);

/// <summary>One notification <c>clear_notifications</c> left as it was.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Kind"><c>alert</c> or <c>question</c>.</param>
/// <param name="Title">Its one-line title.</param>
/// <param name="CreatedAt">When it was published.</param>
/// <param name="Reason"><c>question_not_included</c>, <c>gate_question</c>, <c>waiting_in_session</c>,
/// <c>already_settled</c> for one settled meanwhile, or the refusal's code.</param>
public sealed record SkippedNotificationPayload(Guid Id, string Kind, string Title, DateTimeOffset CreatedAt, string Reason);
