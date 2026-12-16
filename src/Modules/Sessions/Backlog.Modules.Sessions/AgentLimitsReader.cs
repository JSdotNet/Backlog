using Backlog.Modules.Sessions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sessions;

/// <summary>
/// Reads Backlog's limits (local ADR 0080 §4–§6) from this app's stores: the settings the
/// person set, the delivery runs' recorded usage — the figures <c>list_run_usage</c> reports —
/// and the dispatched session requests with their sessions and the session records' folded
/// activity, for the failure pause — a session refused for a usage limit is told apart there.
/// <para>
/// The settings are read on every call, so a kill switch or a Resume holds at once. The runs,
/// sessions, requests and session records are kept for <see cref="InputsFor"/>: the wait route
/// asks once a second while a request waits, and the run files are tens of megabytes.
/// </para>
/// <para>
/// Every store but the settings is optional, and one that fails leaves its part empty: no
/// spend, no pause. A missing figure holds nothing back, the rule the capacity reading follows.
/// The session records are the exception: without them no session reads as stopped on a usage
/// limit, so such a stop counts as the failure it looks like.
/// </para>
/// </summary>
internal sealed partial class AgentLimitsReader(
    IAgentLimitStore settings,
    IDeliveryRunSource? runs,
    ISessionRequestStore? requests,
    IAgentSessionSource? sessions,
    IAgentSessionRecordStore? records = null,
    TimeProvider? clock = null,
    ILogger? logger = null) : IAgentLimitsReader
{
    /// <summary>How long the runs, sessions and requests read are reused.</summary>
    internal static readonly TimeSpan InputsFor = TimeSpan.FromSeconds(15);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Inputs? _inputs;

    public async Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default)
    {
        var set = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        var inputs = await InputsAsync(now, set.ResumedAt, cancellationToken).ConfigureAwait(false);

        return AgentLimits.Read(set, inputs.Runs, inputs.Requests, inputs.Sessions, now, inputs.Activity);
    }

    private async Task<Inputs> InputsAsync(DateTimeOffset now, IReadOnlyDictionary<string, DateTimeOffset> resumedAt, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_inputs is { } kept && now - kept.ReadAt < InputsFor && now >= kept.ReadAt) return kept;

            var dispatched = await RequestsAsync(cancellationToken).ConfigureAwait(false);
            var known = await SessionsAsync(cancellationToken).ConfigureAwait(false);
            var read = new Inputs(
                now,
                await RunsAsync(cancellationToken).ConfigureAwait(false),
                dispatched,
                known,
                await ActivityAsync(AgentLimits.CountedTowardThePause(dispatched, resumedAt), known, cancellationToken).ConfigureAwait(false));

            _inputs = read;

            return read;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<DeliveryRun>> RunsAsync(CancellationToken cancellationToken)
    {
        if (runs is null) return [];

        try
        {
            return (await runs.GetRunsAsync(cancellationToken).ConfigureAwait(false)).Runs;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RunsUnreadable(_logger, exception);
            return [];
        }
    }

    private async Task<IReadOnlyList<SessionRequest>> RequestsAsync(CancellationToken cancellationToken)
    {
        if (requests is null) return [];

        try
        {
            return await requests.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RequestsUnreadable(_logger, exception);
            return [];
        }
    }

    private async Task<IReadOnlyList<AgentSession>> SessionsAsync(CancellationToken cancellationToken)
    {
        if (sessions is null) return [];

        try
        {
            return (await sessions.GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken).ConfigureAwait(false)).Sessions;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            SessionsUnreadable(_logger, exception);
            return [];
        }
    }

    /// <summary>
    /// The folded activity of the sessions the failure pause counts: those of the requests
    /// dispatched since their repository was last resumed, found by session id. Never by when
    /// their record was last written — a Linked request's session was started before it, so its
    /// record may have been written before the request was made. The kept inputs live for
    /// <see cref="InputsFor"/>; a Resume inside it only narrows what counts.
    /// </summary>
    private async Task<IReadOnlyList<AgentSessionActivity>> ActivityAsync(
        IEnumerable<SessionRequest> counted,
        IReadOnlyList<AgentSession> known,
        CancellationToken cancellationToken)
    {
        if (records is null) return [];

        var ids = counted.SelectMany(request => AgentLimits.SessionIdsOf(request, known)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0) return [];

        try
        {
            var found = await Task.Run(() => records.OfSessions(ids), cancellationToken).ConfigureAwait(false);

            return [.. found.Select(record => record.Activity).OfType<AgentSessionActivity>()];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            RecordsUnreadable(_logger, exception);
            return [];
        }
    }

    private sealed record Inputs(
        DateTimeOffset ReadAt,
        IReadOnlyList<DeliveryRun> Runs,
        IReadOnlyList<SessionRequest> Requests,
        IReadOnlyList<AgentSession> Sessions,
        IReadOnlyList<AgentSessionActivity> Activity);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The delivery runs could not be read; today's spend reads unavailable and no repository pauses.")]
    private static partial void RunsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The session requests could not be read; no repository pauses.")]
    private static partial void RequestsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The sessions could not be read; a session that ended without finishing its run counts no failure.")]
    private static partial void SessionsUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The session records could not be read; a session stopped on a usage limit counts as a failure.")]
    private static partial void RecordsUnreadable(ILogger logger, Exception exception);
}

/// <summary>The limits of a host that keeps no settings for them: nothing set, nothing spent,
/// nothing paused — so they hold nothing back.</summary>
internal sealed class NoAgentLimits(TimeProvider? clock = null) : IAgentLimitsReader
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AgentLimitsReading(AgentLimitSettings.None, null, new Dictionary<Guid, long>(), [], DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime)));
}
