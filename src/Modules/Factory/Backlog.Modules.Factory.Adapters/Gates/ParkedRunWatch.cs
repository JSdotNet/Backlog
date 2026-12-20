using Backlog.Modules.Factory.Sequencing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// Resumes the runs that parked on a fact gate: every <see cref="Interval"/> it asks the sequencer
/// to look again at each parked gate (local ADR 0081 §6), and to ask the person each Personal
/// Validation question held for a project manager whose hold ended (local ADR 0080 §3).
/// <para>
/// A plain singleton the head resolves once at startup: neither desktop head has a generic host
/// to start an <c>IHostedService</c>. A tick still running skips the next, one past
/// <see cref="ReadBound"/> is abandoned, and a failure is logged and never stops the timer.
/// </para>
/// </summary>
public sealed partial class ParkedRunWatch : IDisposable
{
    /// <summary>How often it looks: a parked run waits days, not seconds.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>How long one tick waits on its readings, all of them together.</summary>
    public static readonly TimeSpan ReadBound = TimeSpan.FromMinutes(2);

    private readonly Func<bool> _enabled;
    private readonly FactorySequencing _sequencing;
    private readonly ILogger _logger;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private readonly Lock _gate = new();
    private Task _running = Task.CompletedTask;

    /// <param name="sequencing">The sequencer whose parked runs it watches.</param>
    /// <param name="enabled">Whether the <c>factory</c> flag is on now; off, a tick reads nothing.</param>
    public ParkedRunWatch(FactorySequencing sequencing, Func<bool> enabled, TimeProvider? clock = null, ILogger<ParkedRunWatch>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(sequencing);
        ArgumentNullException.ThrowIfNull(enabled);

        _sequencing = sequencing;
        _enabled = enabled;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        _clock = clock ?? TimeProvider.System;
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
        if (!_enabled()) return;

        using var bound = new CancellationTokenSource(ReadBound, _clock);

        try
        {
            var queued = await _sequencing.ResumeClearedAsync(bound.Token).ConfigureAwait(false);
            if (queued > 0) ResumesQueued(_logger, queued);

            // A session that stopped waiting on its gate still reaches the person (local ADR 0080 §3).
            var asked = await _sequencing.ReleaseHeldValidationsAsync(bound.Token).ConfigureAwait(false);
            if (asked > 0) HeldValidationsAsked(_logger, asked);
        }
        catch (Exception exception)
        {
            ParkedRunSweepFailed(_logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Queued {Count} session(s) to resume runs whose parked gate cleared.")]
    private static partial void ResumesQueued(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Asked the person {Count} Personal Validation question(s) held for a project manager whose hold ended.")]
    private static partial void HeldValidationsAsked(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The parked-run watch could not look at the parked runs.")]
    private static partial void ParkedRunSweepFailed(ILogger logger, Exception exception);
}
