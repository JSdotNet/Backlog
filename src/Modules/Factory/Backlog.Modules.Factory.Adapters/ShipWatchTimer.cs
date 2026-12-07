using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Shipping;
using Backlog.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters;

/// <summary>
/// Drives the ship flow (local ADR 0081 §6) and the merge queue (§7): every <see cref="Interval"/>,
/// while the <c>factory</c> flag is on, one <see cref="ShipFlow.TickAsync"/> over the sequenced
/// runs, then one <see cref="MergeQueue.TickAsync"/>.
/// <para>
/// A plain singleton the head resolves once at startup, as <c>RunSubjectWatch</c> is: neither
/// desktop head has a generic host to start an <c>IHostedService</c>. A tick that finds the
/// previous one still running is skipped, one that outlasts <see cref="ReadBound"/> is abandoned,
/// and one that fails is logged and never stops the timer.
/// </para>
/// </summary>
public sealed partial class ShipWatchTimer : IDisposable
{
    /// <summary>How often it looks: a failing check waits a few minutes for its session, not
    /// seconds; the reads go through Repositories' cache.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(3);

    /// <summary>How long one tick may take, every run together.</summary>
    public static readonly TimeSpan ReadBound = TimeSpan.FromMinutes(2);

    private readonly ShipFlow _flow;
    private readonly MergeQueue? _queue;
    private readonly IAppFeatureSettings? _features;
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly Lock _gate = new();
    private Task _running = Task.CompletedTask;

    /// <param name="flow">The ship flow.</param>
    /// <param name="features">The feature switches; null reads the flag as off.</param>
    /// <param name="queue">The merge queue, or null on a host that merges nothing.</param>
    public ShipWatchTimer(ShipFlow flow, IAppFeatureSettings? features, TimeProvider? clock = null, ILogger<ShipWatchTimer>? logger = null, MergeQueue? queue = null)
    {
        ArgumentNullException.ThrowIfNull(flow);

        _flow = flow;
        _queue = queue;
        _features = features;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _clock = clock ?? TimeProvider.System;
        _flow.Failed += (runId, exception) => RunFailed(_logger, exception, runId);
        if (_queue is not null) _queue.Failed += (what, exception) => MergeFailed(_logger, exception, what);
        _timer = _clock.CreateTimer(_ => Tick(), null, Interval, Interval);
    }

    /// <summary>The tick under way, or the last one — for a test to await.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate) return _running;
        }
    }

    public void Dispose() => _timer.Dispose();

    private void Tick()
    {
        lock (_gate)
        {
            if (!_running.IsCompleted) return;

            _running = Task.Run(RunAsync);
        }
    }

    private async Task RunAsync()
    {
        if (_features?.IsEnabled(FactoryFeatures.Factory) != true) return;

        await LookAsync(_flow.TickAsync).ConfigureAwait(false);
        if (_queue is not null) await LookAsync(_queue.TickAsync).ConfigureAwait(false);
    }

    /// <summary>One look, in its own <see cref="ReadBound"/>: a slow ship flow never cancels the
    /// merge queue's look.</summary>
    private async Task LookAsync(Func<CancellationToken, Task> look)
    {
        using var bound = new CancellationTokenSource(ReadBound, _clock);

        try
        {
            await look(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (bound.IsCancellationRequested)
        {
            TickTimedOut(_logger, exception, ReadBound);
        }
        catch (Exception exception)
        {
            TickFailed(_logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ship flow's look over the runs took longer than {Bound} and was abandoned")]
    private static partial void TickTimedOut(ILogger logger, Exception exception, TimeSpan bound);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ship flow's look over the runs failed")]
    private static partial void TickFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The ship flow could not look at run {RunId}; it looks again next time")]
    private static partial void RunFailed(ILogger logger, Exception exception, string runId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The merge queue could not act on {What}; it looks again next time")]
    private static partial void MergeFailed(ILogger logger, Exception exception, string what);
}
