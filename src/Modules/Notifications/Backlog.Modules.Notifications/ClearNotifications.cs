using System.ComponentModel;
using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Mcp;
using Backlog.Modules.Notifications.Services;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Results;
using ModelContextProtocol.Server;
using static Backlog.Modules.Notifications.Mcp.ClearTools;

namespace Backlog.Modules.Notifications;

/// <summary><c>clear_notifications</c>: the person's request, through an agent, to settle the open
/// notifications this owner holds older than a cutoff, through the app's own settle paths.
/// <c>work:admin</c>, so Windows Hello asks every call (local ADR 0093 §11 and §17).</summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-person-clears-older-notifications-through-an-agent
/// Rule: .devbook/domain/notifications/requirements.md#requirement-clearing-closes-a-question-only-when-asked-and-nobody-waits-on-it</remarks>
public static class ClearNotifications
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork(NotificationsMcpTools.ThroughTheUseCases)]
    public sealed record Command(
        int OlderThanDays = DefaultOlderThanDays,
        bool IncludeQuestions = false,
        string? Reason = null,
        string? SessionId = null);

    /// <summary>Settles each open notification older than the cutoff through the app's own settle paths: an alert
    /// acknowledged, a question closed only when asked and nobody waits on it.</summary>
    public sealed class Handler(
        IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>> listOpen,
        ICommandHandler<AcknowledgeNotification.Command, Result> acknowledge,
        ICommandHandler<CloseNotification.Command, Result> close,
        NotificationsInstance instance,
        IQuestionRelay? relay = null,
        TimeProvider? clock = null) : ICommandHandler<Command, ClearNotificationsPayload>
    {
        public async Task<ClearNotificationsPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (olderThanDays, includeQuestions, reason, _) = command;


            if (instance.IsViewer) throw McpFailure.From(NotificationsErrors.NotAvailable());

            if (olderThanDays is < MinOlderThanDays or > MaxOlderThanDays)
            {
                throw McpFailure.From(Error.Validation(
                    "notifications.cutoff_invalid",
                    $"olderThanDays is {MinOlderThanDays} to {MaxOlderThanDays}."));
            }

            var cutoff = (clock ?? TimeProvider.System).GetUtcNow().AddDays(-olderThanDays);
            var closeReason = string.IsNullOrWhiteSpace(reason) ? DefaultReason : reason.Trim();

            var open = await listOpen.Handle(new ListOpenNotifications.Query(), cancellationToken).ConfigureAwait(false);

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
                var acknowledged = await acknowledge.Handle(new AcknowledgeNotification.Command(notification.Id), cancellationToken).ConfigureAwait(false);
                return acknowledged switch { Failure { Error: var refused } => Settlement.Skipped(SkipOf(refused)), _ => Settlement.Settled(AcknowledgedOutcome) };
            }

            if (!includeQuestions) return Settlement.Skipped(QuestionNotIncluded);

            if (IsGateQuestion(notification)) return Settlement.Skipped(GateQuestion);

            if (await IsWaitingInSessionAsync(notification, cancellationToken).ConfigureAwait(false)) return Settlement.Skipped(WaitingInSession);

            var closed = await close.Handle(new CloseNotification.Command(notification.Id, closeReason), cancellationToken).ConfigureAwait(false);
            return closed switch { Failure { Error: var error } => Settlement.Skipped(SkipOf(error)), _ => Settlement.Settled(ClosedOutcome) };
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

        private static string SkipOf(Error error) => NotificationsPublishedCodes.For(error) switch
        {
            NotificationsPublishedCodes.AlreadySettled => AlreadySettled,
            var published => published,
        };

        private static string KindOf(NotificationSnapshot notification) => notification.Kind == NotificationKind.Alert ? "alert" : "question";

        /// <summary>What settling one notification came to: settled with its outcome token, or
        /// skipped with its reason token.</summary>
        private readonly record struct Settlement(bool IsSettled, string Token)
        {
            public static Settlement Settled(string outcome) => new(true, outcome);

            public static Settlement Skipped(string reason) => new(false, reason);
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ClearNotificationsPayload> handler)
    {
        public const string Name = ClearTools.ClearNotifications;

        [McpServerTool(Name = Name, Title = "Clear older notifications", ReadOnly = false, Idempotent = true, Destructive = true, OpenWorld = false)]
        [Description(
            "Clears the open Backlog notifications older than olderThanDays (default 7, at least 1), on the person's "
            + "request, on every device: an alert is dismissed as the person's own Dismiss is; a question is closed with "
            + "reason only when includeQuestions is true, and never one a live session or a run's gate still waits on. The person "
            + "confirms the call with Windows Hello. Answers what it settled and what it skipped, with why. Calling it "
            + "again settles nothing new.")]
        public Task<ClearNotificationsPayload> ClearNotificationsAsync(
            [Description("Clear only notifications published more than this many days ago: 1 to 3650, default 7.")]
            int olderThanDays = DefaultOlderThanDays,
            [Description("Close open questions too, not only alerts. A question a live session or a run's gate still waits on is skipped. Default false.")]
            bool includeQuestions = false,
            [Description("The reason a closed question shows. Optional; default \"Cleared on the person's request\".")]
            string? reason = null,
            [Description("Your session id, so this write joins your change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(olderThanDays, includeQuestions, reason, sessionId), cancellationToken);
    }
}
