using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>
/// The schedule factory configuration replication needs (local ADR 0081 §1): a timer that
/// runs <see cref="FactoryConfigurationSyncSession.SyncAsync"/> on its own, so a configuration
/// saved on one desktop reaches the others without anybody opening Settings.
/// <para>
/// A sibling of <see cref="DevbookSubjects.DevbookSubjectSyncWorker"/> rather than a
/// second exchange inside it, for the reasoning <c>NotificationSyncWorker</c>
/// and <see cref="Sessions.SessionSyncWorker"/> record: one loop per feed makes
/// "one exchange failing does not stop the other" true by construction. The
/// mechanism — the two gates, the overlap guard, the resolve-per-cycle, the catch
/// that keeps a tick from ending the process — is that worker's, copied rather
/// than shared, and its comments are there rather than here.
/// </para>
/// <para>
/// A cycle against a service that predates factory configurations ends as a success that
/// says <see cref="FactoryConfigurationSyncSummary.NotYetServed"/>, so
/// <see cref="LastError"/> stays empty while the deployed service catches up.
/// </para>
/// </summary>
public sealed partial class FactoryConfigurationSyncWorker : IDisposable
{
    /// <summary>How long after the loop starts the first cycle runs — staggered
    /// behind every other loop, the knowledge event loop's 19 seconds included.</summary>
    internal static readonly TimeSpan FirstCycleDelay = TimeSpan.FromSeconds(22);

    /// <summary>How often a cycle runs after the first one — the other loops'
    /// five minutes.</summary>
    internal static readonly TimeSpan CyclePeriod = TimeSpan.FromMinutes(5);

    public const string UnexpectedFailure = TaskSyncWorker.UnexpectedFailure;

    private readonly Lock _gate = new();

    private readonly IServiceProvider _services;
    private readonly IAppFeatureSettings _features;
    private readonly IDeviceCredentialStore _credentials;
    private readonly IFactoryConfigurationSyncStateStore _state;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    private readonly CancellationTokenSource _lifetime = new();

    private int _cycleInFlight;

    private ITimer? _timer;
    private bool _disposed;

    public FactoryConfigurationSyncWorker(
        IServiceProvider services,
        IAppFeatureSettings features,
        IDeviceCredentialStore credentials,
        IFactoryConfigurationSyncStateStore state,
        TimeProvider time,
        ILogger<FactoryConfigurationSyncWorker>? log = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(time);

        _services = services;
        _features = features;
        _credentials = credentials;
        _state = state;
        _time = time;
        _log = log ?? NullLogger<FactoryConfigurationSyncWorker>.Instance;

        _features.Changed += OnGateChanged;
        _credentials.Changed += OnGateChanged;

        ApplyGates();
    }

    /// <summary>Raised at both ends of a cycle, on a thread pool thread.</summary>
    public event Action? Changed;

    /// <summary>What the last exchange that succeeded did, or null when none has.</summary>
    public FactoryConfigurationSyncSummary? LastSummary { get; private set; }

    /// <summary>Why the last cycle failed, or null when the last one worked.</summary>
    public string? LastError { get; private set; }

    /// <summary>True while a cycle is in flight.</summary>
    public bool IsSyncing => Volatile.Read(ref _cycleInFlight) == 1;

    /// <summary>Where this device's factory configuration progress is kept.</summary>
    public string StorePath => _state.StorePath;

    /// <summary>Runs a cycle now, and returns before it has done anything.</summary>
    public void RequestSync() => _ = RequestSyncAsync();

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }

        _features.Changed -= OnGateChanged;
        _credentials.Changed -= OnGateChanged;

        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    /// <summary>What <see cref="RequestSync"/> discards, so a test can wait for
    /// the dispatch.</summary>
    internal Task RequestSyncAsync()
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
        }

        // A cycle is nobody's gesture: it must not write under the caller's change set.
        using (ChangeContext.Detach())
        {
            return Task.Run(RunGuardedAsync, CancellationToken.None);
        }
    }

    /// <summary>Both gates: the one <c>sync</c> feature every loop answers to,
    /// and a paired device to replicate under.</summary>
    private bool ShouldRun => _features.IsEnabled(SyncFeatures.Sync) && _credentials.Current is not null;

    private void OnGateChanged() => ApplyGates();

    private void ApplyGates()
    {
        lock (_gate)
        {
            if (_disposed) return;

            if (!ShouldRun)
            {
                _timer?.Dispose();
                _timer = null;
                return;
            }

            // A gate can change on a writer's call — a pairing saved inside a gesture —
            // and a timer created there would hold its change set for the app's life.
            using (ChangeContext.Detach())
            {
                _timer ??= _time.CreateTimer(_ => OnTickElapsed(), state: null, FirstCycleDelay, CyclePeriod);
            }
        }
    }

    private async void OnTickElapsed()
    {
        try
        {
            await RunGuardedAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogTickFailed(_log, ex);
        }
    }

    private async Task RunGuardedAsync()
    {
        try
        {
            await RunCycleAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogCycleFailedUnexpectedly(_log, ex);
        }
    }

    private async Task RunCycleAsync()
    {
        if (!ShouldRun) return;

        if (Interlocked.CompareExchange(ref _cycleInFlight, 1, 0) != 0) return;

        Changed?.Invoke();

        try
        {
            var session = ResolveSession();

            if (session is null) return;

            var result = await RefusedTokenRerun.RunAsync(
                _services, () => session.SyncAsync(_lifetime.Token), _log, "factory configuration").ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
            LastError = result switch
            {
                Ok<FactoryConfigurationSyncSummary>(var summary) => Completed(summary),
                Error error => Failed(error),
                Failure { Error: var error } => Failed(error),
            };

            string? Completed(FactoryConfigurationSyncSummary summary)
            {
                LastSummary = summary;
                return null;
            }

            string Failed(Error error)
            {
                LogCycleIncomplete(_log, error.Code, error.Message);
                return error.Message;
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window closed mid-exchange.
        }
        catch (Exception ex)
        {
            LogCycleThrew(_log, ex);
            LastError = UnexpectedFailure;
        }
        finally
        {
            Volatile.Write(ref _cycleInFlight, 0);
            Changed?.Invoke();
        }
    }

    /// <summary>A session for this cycle, where this host composed one; a head
    /// that registered the loop without its stores has nothing to do rather than
    /// being broken.</summary>
    private FactoryConfigurationSyncSession? ResolveSession()
    {
        try
        {
            return _services.GetService<FactoryConfigurationSyncSession>();
        }
        catch (InvalidOperationException ex)
        {
            LogNotComposed(_log, ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A factory configuration sync tick failed outside the cycle it was starting.")]
    private static partial void LogTickFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A factory configuration sync cycle failed unexpectedly.")]
    private static partial void LogCycleFailedUnexpectedly(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "A factory configuration sync cycle did not complete: {Code} {Message}")]
    private static partial void LogCycleIncomplete(ILogger logger, string code, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "A factory configuration sync cycle threw.")]
    private static partial void LogCycleThrew(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Factory configuration sync is not composed in this host, so the loop has nothing to do.")]
    private static partial void LogNotComposed(ILogger logger, Exception exception);
}
