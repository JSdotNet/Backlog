using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Events.Services;

/// <summary>
/// The Desktop clock: sends the <see cref="HarvestTaskPolicy"/>'s filing, <see cref="FileDueHarvestTasks"/>,
/// shortly after the app starts and each time the local day turns; files nothing while the <c>events</c> flag is off or unknown.
/// </summary>
/// <remarks>
/// A plain object, not an <c>IHostedService</c>: the MAUI head has no generic host. A one-shot timer
/// re-armed per check, since the day turns at a time of day; the use case's handler comes from a fresh scope each check.
/// Term: .devbook/domain/events/context.md#desktop-clock
/// </remarks>
public sealed partial class HarvestTaskWorker : IDisposable
{
    /// <summary>How long after the app starts the first check runs. Not zero: the first
    /// seconds of a launch belong to drawing the window.</summary>
    internal static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(30);

    /// <summary>A margin past midnight, so a timer that fires a few milliseconds early still
    /// finds the new day.</summary>
    private static readonly TimeSpan TimerMargin = TimeSpan.FromSeconds(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly IAppFeatureSettings? _features;
    private readonly ILogger _log;

    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _stopping;

    /// <summary>Guards <see cref="_timer"/> and <see cref="_disposed"/> together, so a check
    /// ending on a pool thread cannot arm a timer after the head disposed the worker.</summary>
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private bool _disposed;

    public HarvestTaskWorker(
        IServiceScopeFactory scopes,
        TimeProvider time,
        IAppFeatureSettings? features = null,
        ILogger<HarvestTaskWorker>? log = null)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(time);

        _scopes = scopes;
        _time = time;
        _features = features;
        _log = log ?? NullLogger<HarvestTaskWorker>.Instance;
        _stopping = _lifetime.Token;

        Arm(StartDelay);
    }

    /// <summary>The check the timer last set off, for a test to await.</summary>
    internal Task LastCheck { get; private set; } = Task.CompletedTask;

    /// <summary>Stops the timer and asks a check in flight to stop.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }

        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void Arm(TimeSpan dueIn)
    {
        lock (_gate)
        {
            if (_disposed) return;

            _timer?.Dispose();

            // TimeProvider.CreateTimer so a test moves the clock rather than waiting for it.
            _timer = _time.CreateTimer(_ => LastCheck = CheckAsync(), state: null, dueIn, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>One check, which never throws: it runs on a pool thread with nobody to hand a
    /// failure to. Whatever happens, the timer is re-armed for the next local day.</summary>
    private async Task CheckAsync()
    {
        try
        {
            if (_features?.IsEnabled(EventsFeatures.Events) != true) return;

            var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

            var scope = _scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var filed = (await scope.ServiceProvider
                    .GetRequiredService<ICommandHandler<FileDueHarvestTasks.Command, FileDueHarvestTasks.Response>>()
                    .Handle(new FileDueHarvestTasks.Command(today), _stopping)
                    .ConfigureAwait(false)).Filed;

                if (filed > 0) LogFiled(_log, filed, today);
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            // The app is closing. Nothing failed.
        }
        catch (Exception ex)
        {
            LogCheckThrew(_log, ex);
        }
        finally
        {
            Arm(UntilNextDay());
        }
    }

    /// <summary>From now to just past the next local midnight.</summary>
    private TimeSpan UntilNextDay()
    {
        var now = _time.GetLocalNow();
        var midnight = now.Date.AddDays(1);
        var next = new DateTimeOffset(midnight, _time.LocalTimeZone.GetUtcOffset(midnight));
        var wait = next - now;

        return (wait > TimeSpan.Zero ? wait : TimeSpan.Zero) + TimerMargin;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Filed {Count} harvest task(s) for events that ended before {Today}.")]
    private static partial void LogFiled(ILogger logger, int count, DateOnly today);

    [LoggerMessage(Level = LogLevel.Error, Message = "The harvest task check threw; it runs again when the local day turns.")]
    private static partial void LogCheckThrew(ILogger logger, Exception exception);
}
