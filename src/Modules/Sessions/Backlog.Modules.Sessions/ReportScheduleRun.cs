using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>report_schedule_run</c>, the report tool of local ADR 0094 §11: a scheduled run tells
/// Backlog that it started, skipped itself, finished or failed. The <c>backlog-desktop</c> hook
/// pair posts the same report to <c>POST /schedule-runs</c> on the listener; both go through
/// <see cref="ScheduleRunReporting"/>, so they record and answer alike.
/// </summary>
public static class ReportScheduleRun
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string ScheduleId,
        string SessionId,
        string Event,
        string? Title = null,
        string? Repository = null,
        string? Cron = null,
        string? Verdict = null,
        IReadOnlyList<string>? NeedsYou = null,
        string? HeldBy = null);

    /// <summary>Records the report and reads its schedule back.</summary>
    /// <param name="register">This machine's Schedule Register.</param>
    /// <param name="sessions">The session list, read for whether a run's session is archived;
    /// null where the host composed none, and then no run reads Handled by archiving.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    public sealed class Handler(
        IScheduleRegister register,
        IAgentSessionSource? sessions = null,
        TimeProvider? clock = null) : ICommandHandler<Command, ScheduleRunReportPayload>
    {
        /// <summary>The zone the crons are evaluated in: this machine's. Settable by a test
        /// rather than a constructor parameter, because no container composes a zone.</summary>
        internal TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

        public async Task<ScheduleRunReportPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!ScheduleRunReporting.TryEvent(command.Event, out var kind))
            {
                throw McpFailure.From(Error.Validation(
                    "schedule_run.event",
                    $"event must be started, skipped, finished or failed, not '{command.Event}'."));
            }

            var report = new ScheduledRunReport(
                command.ScheduleId, command.Title, command.Repository, command.Cron, command.SessionId, kind, command.Verdict, command.NeedsYou, command.HeldBy);
            var outcome = await ScheduleRunReporting.RecordAsync(report, register, sessions, clock ?? TimeProvider.System, Zone, cancellationToken).ConfigureAwait(false);

            return outcome.Payload ?? throw McpFailure.From(Error.Validation("schedule_run.report", outcome.Refusal!));
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, ScheduleRunReportPayload> handler)
    {
        public const string Name = "report_schedule_run";

        [McpServerTool(Name = Name, Title = "Report a scheduled run", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Reports one event of a scheduled run to Backlog's Schedules page: 'started' when the run begins, 'skipped' "
            + "when it skips itself because an earlier run of its schedule is still unarchived, 'finished' with its "
            + "verdict and any Needs-you lines from its summary, or 'failed' with its error as the verdict. The schedule "
            + "appears with its first report; title, repository and cron replace what was held where they are sent. "
            + "Answers the schedule's state and the run's: needs-you, held, failed, missed, review-ready, handled or "
            + "no-summary-yet.")]
        public Task<ScheduleRunReportPayload> ReportScheduleRunAsync(
            [Description("The scheduled task's id, as the session's scheduler tool names it.")]
            string scheduleId,
            [Description("The run's own session id.")]
            string sessionId,
            [Description("'started', 'skipped', 'finished' or 'failed'.")]
            string @event,
            [Description("The schedule's title. Send it with 'started'.")]
            string? title = null,
            [Description("The repository the schedule runs in, as owner/name. Send it with 'started'.")]
            string? repository = null,
            [Description("The schedule's five-field cron, in this machine's local time. Send it with 'started'.")]
            string? cron = null,
            [Description("With 'finished', the run's verdict as its summary gave it, e.g. review-ready or needs-you; with 'failed', its error.")]
            string? verdict = null,
            [Description("With 'finished', the Needs-you lines of the run's summary, in order; omit or send none when it lists none.")]
            string[]? needsYou = null,
            [Description("With 'skipped', the session id of the earlier, unarchived run that held this one, where known: the id it reported under, or the Claude desktop app's local_ id the scheduler's run list gives it.")]
            string? heldBy = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(scheduleId, sessionId, @event, title, repository, cron, verdict, needsYou, heldBy), cancellationToken);
    }
}
