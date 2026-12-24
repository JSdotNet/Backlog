using Backlog.Modules.Sessions.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions;

/// <summary>
/// Measures a <see cref="CapacityReading"/> from this app's stores (local ADR 0094 §13): the
/// session requests, the sessions with Waiting read in, the plan usage Claude reports, and
/// this machine's load; herdr's agents are read in (<see cref="AgentSession.Herdr"/>,
/// <see cref="CapacityReadings"/>). A store missing or failing leaves only its own figure
/// unavailable; it throws only on cancellation.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#capacity-reading</remarks>
internal sealed partial class CapacityReader(
    IAgentSessionSource sessions,
    ISessionRequestStore? requests,
    IPlanUsageReader? planUsage,
    IMachineLoad? machineLoad,
    TimeProvider? clock = null,
    ILogger? logger = null) : ICapacityReader
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    public async Task<CapacityReading> ReadAsync(CapacityLimits limits, string? dispatcher = null, PlanUsageAccount? account = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        cancellationToken.ThrowIfCancellationRequested();

        // First, because a first CPU read samples over a second while the stores answer.
        var load = ReadLoadAsync(cancellationToken);

        var held = await ReadRequestsAsync(cancellationToken).ConfigureAwait(false);
        var live = await ReadSessionsAsync(cancellationToken).ConfigureAwait(false);
        var usage = await ReadPlanUsageAsync(account, cancellationToken).ConfigureAwait(false);

        return CapacityReadings.Read(held, live, usage, await load.ConfigureAwait(false), limits, _clock.GetUtcNow(), dispatcher);
    }

    private async Task<IReadOnlyList<SessionRequest>?> ReadRequestsAsync(CancellationToken cancellationToken)
    {
        if (requests is null) return null;

        try
        {
            return await requests.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            SessionRequestsUnreadable(_logger, exception);
            return null;
        }
    }

    private async Task<IReadOnlyList<AgentSession>?> ReadSessionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var catalog = await sessions.GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken).ConfigureAwait(false);
            return catalog.Sessions;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            SessionsUnreadable(_logger, exception);
            return null;
        }
    }

    private async Task<PlanUsage?> ReadPlanUsageAsync(PlanUsageAccount? account, CancellationToken cancellationToken)
    {
        if (planUsage is null || account is null) return null;

        try
        {
            return await planUsage.ReadAsync(account, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            PlanUsageUnreadable(_logger, exception);
            return null;
        }
    }

    private async Task<MachineLoad?> ReadLoadAsync(CancellationToken cancellationToken)
    {
        if (machineLoad is null) return null;

        try
        {
            return await machineLoad.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MachineLoadUnreadable(_logger, exception);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The session requests could not be read; working sessions read unavailable.")]
    private static partial void SessionRequestsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sessions could not be read; working sessions read unavailable.")]
    private static partial void SessionsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The plan usage Claude reports could not be read; plan usage reads unavailable.")]
    private static partial void PlanUsageUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The machine load could not be read; CPU and memory read unavailable.")]
    private static partial void MachineLoadUnreadable(ILogger logger, Exception exception);
}
