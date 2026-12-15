using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using JSdotNet.Domain.Results;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Notifications.Adapters.Mcp;

/// <summary>
/// <c>clear_notifications</c>: the person's request, made through an agent, to settle the open
/// notifications this owner desktop holds that are older than a cutoff
/// (<c>.devbook/domain/notifications/requirements.md#closing-a-notification</c>).
/// <para>
/// <b>Through the settle paths the app already has.</b> An alert is acknowledged through
/// <see cref="INotificationCentre.AcknowledgeAsync"/>, from this desktop's device, as the centre's
/// own Dismiss does; a question, which is never acknowledged, is closed through
/// <see cref="INotifications.CloseAsync"/> with a reason. Each write is the owner's own, so the
/// centre raises its change and the owner exchange pushes it to every device. Nothing here holds a
/// lock across the run: the owner gates each change itself, and one settled meanwhile is skipped.
/// </para>
/// <para>
/// <b>Questions only on request, and never one a session still waits on.</b> A question the
/// Sessions relay published is closed by the relay when its session answers or ends (local ADR
/// 0041); closing its notification here would leave the waiting question open in Sessions, so it
/// is skipped while the relay still holds it open.
/// </para>
/// <para>
/// <b>Never a question a run's gate waits on.</b> A run's Personal Validation question (Sessions,
/// about the run) and a Factory gate's question (about the run's gate) hold the run until the
/// person decides; closed here, the gate would stay pending with its question gone from every
/// device. Each is skipped as a gate question; the alert that a gate passed is acknowledged as any
/// alert is.
/// </para>
/// <para>
/// <b><c>work:admin</c>, so Windows Hello asks every time</b> (local ADR 0058 §4 and §6): a bulk
/// change on the person's behalf is confirmed at the desk, never by a held grant alone.
/// </para>
/// <para>
/// <b>An instance per call</b>, like every tool group: it holds nothing between calls.
/// </para>
/// </summary>
/// <param name="notifications">The Notifications port a question is closed through.</param>
/// <param name="centre">The owner instance's notification centre, or null where the host composed
/// none — a viewer; the tool then refuses as not available.</param>
/// <param name="snapshots">The owner's own notifications, or null where the host composed none; the
/// tool then refuses as not available.</param>
/// <param name="relay">The Sessions question relay, or null when the host composed none; no
/// question then counts as waiting in a session.</param>
/// <param name="clock">The clock the cutoff is measured from; the system's when none is given.</param>
[McpServerToolType]
public sealed class ClearTools(
    INotifications notifications,
    INotificationCentre? centre = null,
    INotificationSnapshots? snapshots = null,
    IQuestionRelay? relay = null,
    TimeProvider? clock = null)
{
    internal const string ClearNotifications = "clear_notifications";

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

    private const string AlreadySettledCode = "notification.already_settled";

    [McpServerTool(Name = ClearNotifications, Title = "Clear older notifications", ReadOnly = false, Idempotent = true, Destructive = true, OpenWorld = false)]
    [Description(
        "Clears the open Backlog notifications older than olderThanDays (default 7, at least 1), on the person's "
        + "request, on every device: an alert is dismissed as the person's own Dismiss is; a question is closed with "
        + "reason only when includeQuestions is true, and never one a live session or a run's gate still waits on. The person "
        + "confirms the call with Windows Hello. Answers what it settled and what it skipped, with why. Calling it "
        + "again settles nothing new.")]
    public async Task<ClearNotificationsPayload> ClearNotificationsAsync(
        [Description("Clear only notifications published more than this many days ago: 1 to 3650, default 7.")]
        int olderThanDays = DefaultOlderThanDays,
        [Description("Close open questions too, not only alerts. A question a live session or a run's gate still waits on is skipped. Default false.")]
        bool includeQuestions = false,
        [Description("The reason a closed question shows. Optional; default \"Cleared on the person's request\".")]
        string? reason = null,
        [Description("Your session id, so this write joins your change set. Optional.")]
        string? sessionId = null,
        CancellationToken cancellationToken = default)
    {
        if (centre is null || snapshots is null) throw McpFailure.From(NotificationsErrors.NotAvailable());

        if (olderThanDays is < MinOlderThanDays or > MaxOlderThanDays)
        {
            throw McpFailure.From(Error.Validation(
                "notifications.cutoff_invalid",
                $"olderThanDays is {MinOlderThanDays} to {MaxOlderThanDays}."));
        }

        var cutoff = (clock ?? TimeProvider.System).GetUtcNow().AddDays(-olderThanDays);
        var closeReason = string.IsNullOrWhiteSpace(reason) ? DefaultReason : reason.Trim();

        var open = await snapshots.ListOpenAsync(cancellationToken).ConfigureAwait(false);

        var settled = new List<ClearedNotificationPayload>();
        var skipped = new List<SkippedNotificationPayload>();

        foreach (var notification in open.Where(candidate => candidate.CreatedAt < cutoff))
        {
            var settlement = await SettleAsync(notification, includeQuestions, closeReason, cancellationToken).ConfigureAwait(false);

            if (settlement.IsSettled)
            {
                settled.Add(new ClearedNotificationPayload(notification.Id, KindOf(notification), notification.Title, notification.CreatedAt, settlement.Token));
            }
            else
            {
                skipped.Add(new SkippedNotificationPayload(notification.Id, KindOf(notification), notification.Title, notification.CreatedAt, settlement.Token));
            }
        }

        return new ClearNotificationsPayload(cutoff, settled, skipped);
    }

    /// <summary>Settles one notification, and answers its outcome — or why it was skipped.</summary>
    private async Task<Settlement> SettleAsync(
        NotificationSnapshot notification,
        bool includeQuestions,
        string closeReason,
        CancellationToken cancellationToken)
    {
        if (notification.Kind == NotificationKind.Alert)
        {
            var acknowledged = await centre!.AcknowledgeAsync(notification.Id, cancellationToken).ConfigureAwait(false);
            return acknowledged switch { Error refused => Settlement.Skipped(SkipOf(refused)), Failure { Error: var refused } => Settlement.Skipped(SkipOf(refused)), _ => Settlement.Settled(AcknowledgedOutcome) };
        }

        if (!includeQuestions) return Settlement.Skipped(QuestionNotIncluded);

        if (IsGateQuestion(notification)) return Settlement.Skipped(GateQuestion);

        if (await IsWaitingInSessionAsync(notification, cancellationToken).ConfigureAwait(false)) return Settlement.Skipped(WaitingInSession);

        var closed = await notifications.CloseAsync(notification.Id, closeReason, cancellationToken).ConfigureAwait(false);
        return closed switch { Error error => Settlement.Skipped(SkipOf(error)), Failure { Error: var error } => Settlement.Skipped(SkipOf(error)), _ => Settlement.Settled(ClosedOutcome) };
    }

    /// <summary>Whether <paramref name="notification"/> is a question a run's gate waits on: a
    /// Sessions question about a run — its Personal Validation — or a Factory gate's.</summary>
    private static bool IsGateQuestion(NotificationSnapshot notification) =>
        notification.Subject is { Context: SessionNotificationSubjects.Context, Type: SessionNotificationSubjects.Run }
            or { Context: FactoryGateContext, Type: FactoryGateSubjectType };

    /// <summary>Whether <paramref name="notification"/> is one the Sessions relay published for a
    /// session's question, and the relay still holds that question open.</summary>
    private async Task<bool> IsWaitingInSessionAsync(NotificationSnapshot notification, CancellationToken cancellationToken)
    {
        if (relay is null) return false;

        if (notification.Subject is not { Context: SessionNotificationSubjects.Context, Type: SessionNotificationSubjects.Session }) return false;

        if (!string.Equals(notification.Source.Context, SessionNotificationSubjects.Context, StringComparison.Ordinal)
            || !Guid.TryParse(notification.Source.Key, out var waitingId))
        {
            return false;
        }

        var waiting = await relay.FindAsync(waitingId, cancellationToken).ConfigureAwait(false);
        return waiting is { IsOpen: true };
    }

    private static string SkipOf(Error error) =>
        string.Equals(error.Code, AlreadySettledCode, StringComparison.Ordinal) ? AlreadySettled : error.Code;

    private static string KindOf(NotificationSnapshot notification) => notification.Kind == NotificationKind.Alert ? "alert" : "question";

    /// <summary>What settling one notification came to: settled with its outcome token, or
    /// skipped with its reason token.</summary>
    private readonly record struct Settlement(bool IsSettled, string Token)
    {
        public static Settlement Settled(string outcome) => new(true, outcome);

        public static Settlement Skipped(string reason) => new(false, reason);
    }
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
