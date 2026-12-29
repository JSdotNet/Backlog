using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using ModelContextProtocol.Server;

using static Backlog.Modules.Sessions.Mcp.LoopTools;

namespace Backlog.Modules.Sessions;

/// <summary>
/// <c>check_in</c>, the two-way check-in of local ADR 0094 §12: a loop session (the Manager
/// under <c>dispatch-sessions</c>, the Brain tender under <c>tend-brain</c>) says on every
/// tick what it is doing and its limits, and the answer carries the pause, resume or stop
/// the person last set on it and the work waiting for it.
/// <para>
/// A dispatcher's answer also carries the room the app measured (local ADR 0094 §13). The
/// tool never stops a session: it says what the person asked, and the loop obeys.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#loop-check-in</remarks>
public static partial class CheckIn
{
    /// <summary>The tool's arguments as a model sent them.</summary>
    [OutsideUnitOfWork(SessionsMcpTools.ThroughTheStores)]
    public sealed record Command(
        string Kind,
        string SessionId,
        string State,
        int HeartbeatMinutes,
        int Requests = 0,
        int Deliveries = 0,
        int Sessions = 0,
        int Notes = 0,
        int? MaxSessions = null,
        double? MaxUsagePercent = null,
        double? MaxCpuPercent = null,
        double? MinFreeMemoryGb = null,
        string? Repository = null,
        string? AccountFolder = null,
        bool? AnswersQuestions = null,
        bool? DecidesGates = null);

    /// <summary>Records the check-in, with the room and the limits measured for a dispatcher.</summary>
    /// <param name="register">This machine's Loop Register.</param>
    /// <param name="clock">What "now" is; optional so a test can pin it.</param>
    /// <param name="requests">The session request queue, counted for a dispatcher's waiting
    /// work; null where the host composed none, and then none is counted.</param>
    /// <param name="questions">The waiting questions, whose pending answer deliveries are a
    /// dispatcher's waiting work; null where the host composed no relay.</param>
    /// <param name="capacity">Measures a dispatcher's room; null where the host measures none,
    /// and then the answer carries no capacity and the loop's own word decides Holding.</param>
    /// <param name="limits">Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20),
    /// carried on a dispatcher's answer; null where the host reads none, and then nothing is
    /// held.</param>
    /// <param name="holds">What each context holds for a project manager, released for the work its
    /// check-in says it does not take; null where the host holds nothing.</param>
    /// <param name="logger">Where a release that failed is logged.</param>
    public sealed partial class Handler(
        ILoopRegister register,
        TimeProvider? clock = null,
        ISessionRequestStore? requests = null,
        IWaitingQuestionStore? questions = null,
        ICapacityReader? capacity = null,
        IAgentLimitsReader? limits = null,
        IEnumerable<IProjectManagerHolds>? holds = null,
        ILogger<Handler>? logger = null) : ICommandHandler<Command, LoopCheckInPayload>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;
        private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;

        public async Task<LoopCheckInPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            var (kind, sessionId, state, heartbeatMinutes, _, _, _, _, maxSessions, maxUsagePercent, maxCpuPercent, minFreeMemoryGb, repository, accountFolder, answersQuestions, decidesGates) = command;

            var now = _clock.GetUtcNow();
            var loopKind = KindOf(kind);
            var activity = ActivityOf(state);
            var held = new LoopHeldWork(command.Requests, command.Deliveries, command.Sessions, command.Notes);

            if (LoopSessions.Refusal(sessionId, heartbeatMinutes, held) is { } refusal)
            {
                throw McpFailure.From(Error.Validation("loop.check_in", refusal));
            }

            if (LoopSessions.RepositoryRefusal(loopKind, repository) is { } repositoryRefusal)
            {
                throw McpFailure.From(Error.Validation("loop.repository", repositoryRefusal));
            }

            if (LoopSessions.DutyRefusal(loopKind, answersQuestions, decidesGates) is { } dutyRefusal)
            {
                throw McpFailure.From(Error.Validation("loop.project_manager_only", dutyRefusal));
            }

            var limits = CapacityLimits.OrDefault(maxSessions, maxUsagePercent, maxCpuPercent, minFreeMemoryGb);

            if (LoopSessions.Refusal(limits) is { } limitRefusal)
            {
                throw McpFailure.From(Error.Validation("loop.limits", limitRefusal));
            }

            // A dispatcher's room is measured before the check-in is recorded, so the register
            // keeps what the app read with it; the Brain tender has no queue to hold back. None
            // of these reads may cost the loop its check-in: one that fails reads unknown, and
            // the check-in is recorded all the same, so the loop never drifts to Stalled over it.
            var account = loopKind == LoopKind.Dispatcher && !string.IsNullOrWhiteSpace(accountFolder) ? accountFolder.Trim() : null;
            LoopWaitingPayload? waiting = null;
            int? workWaiting = null;
            CapacityReading? reading = null;
            AgentLimitsPayload? heldBack = null;

            if (loopKind == LoopKind.Dispatcher)
            {
                var limitsReading = await LimitsAsync(cancellationToken).ConfigureAwait(false);
                var queued = await WaitingRequestsAsync(now, limitsReading, cancellationToken).ConfigureAwait(false);

                workWaiting = queued?.Count;
                heldBack = limitsReading is null ? null : AgentLimitsPayload.From(limitsReading, queued?.Entries);
                waiting = new LoopWaitingPayload(
                    workWaiting ?? 0,
                    await PendingDeliveriesAsync(now, cancellationToken).ConfigureAwait(false) ?? 0);
                reading = await ReadingAsync(limits, new PlanUsageAccount(account, sessionId.Trim()), cancellationToken).ConfigureAwait(false);
            }
            else if (loopKind == LoopKind.ProjectManager)
            {
                // A project manager starts nothing, so it has no queue to count and no room to
                // measure; it obeys the kill switch and its own repository's pause (local ADR
                // 0094 §16, §19 and §20), and reads the budget it approves a gate within (§17).
                var limitsReading = await LimitsAsync(cancellationToken).ConfigureAwait(false);

                heldBack = limitsReading is null ? null : AgentLimitsPayload.ForRepository(limitsReading, repository!.Trim());
            }

            var checkIn = LoopSessions.CheckIn(sessionId, loopKind, activity, heartbeatMinutes, held, now) with
            {
                Limits = limits,
                Reading = reading,
                WorkWaiting = workWaiting,
                Repository = loopKind == LoopKind.ProjectManager ? repository!.Trim() : null,
                AccountFolder = account,
                AnswersQuestions = answersQuestions ?? true,
                DecidesGates = decidesGates ?? true
            };
            var loop = await register.CheckInAsync(checkIn, cancellationToken).ConfigureAwait(false);

            // Only once it is recorded: work asked for while a release runs is then not held again.
            await ReleaseAsync(checkIn, cancellationToken).ConfigureAwait(false);

            return LoopCheckInPayload.From(loop, waiting, heldBack);
        }

        /// <summary>Releases what is held for the work <paramref name="checkIn"/> says no to. One that
        /// fails, a timeout included, costs neither the check-in nor the other release: the next
        /// check-in that says no tries again, and the hold ends at its tick anyway.</summary>
        /// <remarks>Rule: local ADR 0094 §17</remarks>
        private async Task ReleaseAsync(LoopCheckIn checkIn, CancellationToken cancellationToken)
        {
            if (checkIn.Repository is not { } repository) return;

            foreach (var held in holds ?? [])
            {
                if (checkIn.Takes(held.Duty)) continue;

                try
                {
                    await held.ReleaseAsync(repository, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    ReleaseFailed(_logger, exception, held.Duty, repository);
                }
            }
        }

        /// <summary>Backlog's limits, or null where no reader is composed or it fails: a limit
        /// that cannot be read holds nothing back, and costs the loop no check-in.</summary>
        private async Task<AgentLimitsReading?> LimitsAsync(CancellationToken cancellationToken)
        {
            if (limits is null) return null;

            try
            {
                return await limits.ReadAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>The session requests waiting for a dispatcher — those reading Requested, none
        /// while the queue is paused (<see cref="SessionRequests.WaitingWork"/>), none the limits
        /// hold (<see cref="AgentLimitsReading.HoldOf"/>) — with the entries the Requested ones
        /// run, or null where no queue is composed or it cannot be read.</summary>
        private async Task<(int Count, IReadOnlyList<Guid> Entries)?> WaitingRequestsAsync(
            DateTimeOffset now,
            AgentLimitsReading? limitsReading,
            CancellationToken cancellationToken)
        {
            if (requests is null) return null;

            try
            {
                var held = await requests.ListAsync(null, cancellationToken).ConfigureAwait(false);
                var paused = await requests.IsPausedAsync(cancellationToken).ConfigureAwait(false);
                var waiting = SessionRequests.Waiting(held, now);
                IReadOnlyList<Guid> entries = [.. waiting.Select(request => request.EntryId).OfType<Guid>()];

                if (limitsReading is null) return (SessionRequests.WaitingWork(held, paused, now), entries);

                return (paused ? 0 : waiting.Count(request => limitsReading.HoldOf(request) is null), entries);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>The answer deliveries reading Pending, or null where no relay is composed or
        /// it cannot be read.</summary>
        private async Task<int?> PendingDeliveriesAsync(DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (questions is null) return null;

            try
            {
                return (await questions.ListUndeliveredAsync(cancellationToken).ConfigureAwait(false))
                    .Count(question => question.DeliveryAt(now) == AnswerDeliveryState.Pending);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        /// <summary>The room against <paramref name="limits"/>, or null where no reader is
        /// composed or it fails. One Manager per machine, and <c>check_in</c> names no
        /// dispatcher: every dispatched session counts against the limit.</summary>
        private async Task<CapacityReading?> ReadingAsync(CapacityLimits limits, PlanUsageAccount account, CancellationToken cancellationToken)
        {
            if (capacity is null) return null;

            try
            {
                return await capacity.ReadAsync(limits, dispatcher: null, account, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return null;
            }
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "What was held of {Duty} for the project manager of {Repository} could not be released; its next check-in tries again.")]
        private static partial void ReleaseFailed(ILogger logger, Exception exception, ProjectManagerDuty duty, string repository);
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, LoopCheckInPayload> handler)
    {
        public const string Name = "check_in";

        [McpServerTool(Name = Name, Title = "Check in a loop session", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Call at the start of every tick of a /loop session - dispatch-sessions and the orchestrator as kind "
            + "'dispatcher', tend-brain as 'brain-tender', a project-manager as 'project-manager' with its repository - with this session's id, what it is doing, how often it checks in, what it holds and its "
            + "limits (maxSessions, maxUsagePercent, maxCpuPercent, minFreeMemoryGb; each one left out is Backlog's default: "
            + "3 sessions, 80% usage, 80% CPU, 4 GB free). Records the check-in, so Backlog reads the loop as Listening, "
            + "Holding, Stalled or Not running. The answer carries command: 'pause' (do no work, keep checking in at the "
            + "heartbeat), 'resume' (carry on), 'stop' (end the loop and say so) or null when the person set none; and for "
            + "a dispatcher the session requests and answer deliveries waiting, and capacity: the room Backlog measured "
            + "against the limits - hasRoom, heldBy (the limits reached: sessions, usage, cpu, memory), workingSessions, "
            + "planUsagePercent (the weekly percentage Claude reports for accountFolder), cpuPercent, freeMemoryGb (null "
            + "where Backlog could not measure it, which holds nothing back) and the limits - or "
            + "null where this host measures none. A dispatcher's answer also carries limits: Backlog's daily token budget "
            + "beside today's spend (budget.reached: start nothing), the per-item cap with entriesAtCap among the waiting "
            + "requests (start none of them), pausedRepositories (start none of their requests) and killSwitch - while it "
            + "is on the command is 'stop'. A request the limits hold is not counted as waiting. A project manager's answer "
            + "carries the same limits - the kill switch, the budget, and pausedRepositories holding only its own "
            + "repository while that is paused - and no queue, capacity or entries at cap: it starts nothing. A project manager "
            + "alone may send answersQuestions and decidesGates, each true when left out: at false Backlog holds none of its "
            + "repository's questions, or Personal Validation gates, for it, and what it already held goes to the person. Repeating a "
            + "check-in records the same thing again.")]
        public Task<LoopCheckInPayload> CheckInAsync(
            [Description("'dispatcher' for dispatch-sessions and the orchestrator, 'brain-tender' for tend-brain, 'project-manager' for a repository's project manager.")]
            string kind,
            [Description("This session's own id, the one its transcript is named after.")]
            string sessionId,
            [Description("What the loop is doing: 'listening' (waiting for work), 'holding' (work waits, a limit holds it back) or 'working' (doing this tick's work).")]
            string state,
            [Description("How often this loop checks in, in minutes, from 1 to 1440. A loop quiet for this plus 10 minutes reads Stalled.")]
            int heartbeatMinutes,
            [Description("Optional. Session requests this loop claimed and has not marked yet.")]
            int requests = 0,
            [Description("Optional. Answer deliveries this loop claimed and has not marked yet.")]
            int deliveries = 0,
            [Description("Optional. Sessions this loop started that are still working.")]
            int sessions = 0,
            [Description("Optional. Brain notes this loop has in hand this tick.")]
            int notes = 0,
            [Description("Optional. The most dispatched sessions this loop runs at once, at least 1; 3 when left out.")]
            int? maxSessions = null,
            [Description("Optional. The plan usage, in percent of the weekly limit, it starts no more sessions at; above 0, at most 100; 80 when left out.")]
            double? maxUsagePercent = null,
            [Description("Optional. The CPU busy, in percent, it starts no more sessions at; above 0, at most 100; 80 when left out.")]
            double? maxCpuPercent = null,
            [Description("Optional. The free memory, in GB, the machine keeps; it starts no more sessions below it; 0 or more; 4 when left out.")]
            double? minFreeMemoryGb = null,
            [Description("A project manager's repository, in owner/name form, e.g. JSdotNet/Backlog; required for 'project-manager', refused for the other kinds.")]
            string? repository = null,
            [Description("Optional, a dispatcher's only: the Claude config folder (CLAUDE_CONFIG_DIR) of the account it starts sessions on, whose plan usage counts; this session's own account when left out.")]
            string? accountFolder = null,
            [Description("Optional, a project manager's only: whether it answers its repository's questions; true when left out. At false Backlog holds no question for it, and the ones it held go to the person.")]
            bool? answersQuestions = null,
            [Description("Optional, a project manager's only: whether it decides its repository's Personal Validation gates; true when left out. At false Backlog holds no gate for it, and the ones it held go to the person.")]
            bool? decidesGates = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(
                new Command(kind, sessionId, state, heartbeatMinutes, requests, deliveries, sessions, notes, maxSessions, maxUsagePercent, maxCpuPercent, minFreeMemoryGb, repository, accountFolder, answersQuestions, decidesGates),
                cancellationToken);
    }
}
