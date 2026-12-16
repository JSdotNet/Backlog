using Backlog.Modules.Sync.Abstractions;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// The schedule session replication needs: a timer that runs
/// <see cref="SessionSyncSession.SyncAsync"/> on its own, so a machine's sessions
/// reach the other devices without anybody opening Settings.
/// <para>
/// A plain object with a timer rather than an <c>IHostedService</c>, for the reason
/// <see cref="TaskSyncWorker"/> gives: the MAUI desktop head starts no hosted service.
/// </para>
/// <para>
/// <strong>A sibling of <see cref="TaskSyncWorker"/>, not a second exchange inside it:</strong>
/// each loop has its own gate, <c>LastError</c> and summary, so one exchange failing never
/// stops the other, by construction rather than by a <c>try</c>.
/// </para>
/// <para>
/// A <see cref="SessionSyncSession"/> is resolved per cycle, never held, because it sits over a
/// typed <see cref="HttpClient"/> whose handler lifetime <c>IHttpClientFactory</c> owns.
/// </para>
/// <para>
/// Of <see cref="TaskSyncWorker"/>'s two resets only the republish is here, on the same pending
/// flag; a rehydrate added later must copy it too: a reset written straight to the store is lost
/// to a cycle already running.
/// </para>
/// </summary>
public sealed partial class SessionSyncWorker : IDisposable
{
    /// <summary>
    /// How long after the loop starts the first cycle runs: short, for the person who has just
    /// switched sync on, and three seconds after <see cref="TaskSyncWorker.FirstCycleDelay"/> so
    /// the two loops do not fire into the moment the window draws. <c>internal</c> for the tests.
    /// </summary>
    internal static readonly TimeSpan FirstCycleDelay = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How often a cycle runs after the first one: <see cref="TaskSyncWorker.CyclePeriod"/>'s five
    /// minutes, chosen against what an exchange costs a laptop's radio and battery.
    /// </summary>
    internal static readonly TimeSpan CyclePeriod = TimeSpan.FromMinutes(5);

    /// <summary>What a person is told when a cycle failed in a way nobody planned
    /// for. <see cref="TaskSyncWorker.UnexpectedFailure"/>'s sentence, referenced
    /// rather than copied: it is the same event described to the same person, and
    /// two spellings of it would read as two different problems.</summary>
    public const string UnexpectedFailure = TaskSyncWorker.UnexpectedFailure;

    /// <summary>Guards <see cref="_timer"/> and <see cref="_disposed"/> together,
    /// because the pair is what decides whether a tick may still be scheduled: a
    /// store raising <c>Changed</c> on one thread while the screen disposes the
    /// worker on another is otherwise a timer created after disposal, which
    /// nothing would ever stop.</summary>
    private readonly Lock _gate = new();

    private readonly IServiceProvider _services;
    private readonly IAppFeatureSettings _features;
    private readonly IDeviceCredentialStore _credentials;
    private readonly ISessionSyncStateStore _state;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    /// <summary>Cancelled on disposal and handed to every exchange, so a cycle that
    /// is half way through a page when the window closes is asked to stop rather
    /// than left running against a provider that is going away.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Zero or one, moved only by
    /// <see cref="Interlocked.CompareExchange(ref int, int, int)"/>. Also what
    /// <see cref="IsSyncing"/> reports.</summary>
    private int _cycleInFlight;

    /// <summary>Set by <see cref="RepublishEverything"/>, consumed by the cycle
    /// that carries it out - the same arrangement as
    /// <c>TaskSyncWorker._pendingRepublish</c>, and for the same reason: a reset
    /// written to the store while a cycle is in flight would be overwritten by
    /// that cycle's own advance of the watermark, so it is recorded here and
    /// applied by the next cycle before it reads anything.</summary>
    private int _pendingRepublish;

    private ITimer? _timer;
    private bool _disposed;

    public SessionSyncWorker(
        IServiceProvider services,
        IAppFeatureSettings features,
        IDeviceCredentialStore credentials,
        ISessionSyncStateStore state,
        TimeProvider time,
        ILogger<SessionSyncWorker>? log = null)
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
        _log = log ?? NullLogger<SessionSyncWorker>.Instance;

        // Both gates can move while the app is running, and each of them moving is
        // somebody watching to see whether it worked.
        _features.Changed += OnGateChanged;
        _credentials.Changed += OnGateChanged;

        ApplyGates();
    }

    /// <summary>Raised at both ends of a cycle, whether it succeeded or failed, so
    /// a screen showing <see cref="LastSummary"/> or <see cref="LastError"/> can
    /// redraw. Both ends rather than only the finish, because
    /// <see cref="IsSyncing"/> is otherwise unreadable — see
    /// <see cref="TaskSyncWorker.Changed"/> for the whole of that argument. It
    /// arrives on a thread pool thread: a renderer subscribing to it has to
    /// marshal.</summary>
    public event Action? Changed;

    /// <summary>What the last exchange that succeeded did, or null when none has
    /// yet. Left alone by a failure, so a device that has been offline since lunch
    /// still shows what it did at lunch.</summary>
    public SessionSyncSummary? LastSummary { get; private set; }

    /// <summary>Why the last cycle failed, or null when the last one worked.
    /// Cleared by a success, so the sentence on screen is never older than the
    /// summary beside it.</summary>
    public string? LastError { get; private set; }

    /// <summary>True while a cycle is in flight, for a button to show busy.</summary>
    public bool IsSyncing => Volatile.Read(ref _cycleInFlight) == 1;

    /// <summary>Where this device's session progress is kept, for a settings screen
    /// to show.</summary>
    public string StorePath => _state.StorePath;

    /// <summary>
    /// Runs a cycle now, and returns before it has done anything: what a button calls, so it never
    /// blocks, awaits or throws, since a cycle starts by reading hundreds of agent files. What
    /// happened arrives through <see cref="Changed"/>. A request during a running cycle does nothing.
    /// </summary>
    public void RequestSync() => _ = RequestSyncAsync();

    /// <summary>
    /// Forgets how far this device has pushed, so the next cycle offers every
    /// local session record again; the counterpart of <c>TaskSyncWorker.RepublishEverything</c>.
    /// <para>
    /// Safe: a record sent a second time lands where it already is, at the cost of one long
    /// cycle. Recorded rather than written, and applied by the cycle (see <see cref="_pendingRepublish"/>).
    /// </para>
    /// </summary>
    public void RepublishEverything()
    {
        Volatile.Write(ref _pendingRepublish, 1);
        RequestSync();
    }

    /// <summary>Stops the loop, cancels whatever cycle is in flight, and lets go of
    /// both stores. Unsubscribing matters more than stopping the timer does: a
    /// worker that stayed on a singleton store's event would be kept alive by it and
    /// would go on starting cycles through a provider that has been disposed
    /// underneath it.</summary>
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

    /// <summary>What <see cref="RequestSync"/> discards. Internal so a test can wait
    /// for the dispatch the button deliberately does not wait for — otherwise "a
    /// request that arrives during a cycle starts no second one" can only be written
    /// as a sleep, and a sleep asserts the machine's speed rather than the
    /// guard.</summary>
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

    /// <summary>Both gates, read together. A device with session sync on and no
    /// credential has no owner to replicate under, and a paired device with the
    /// feature off has asked for its session records to stay on the machine; either
    /// one is reason enough for the loop not to exist. This is what makes the
    /// feature inert rather than merely quiet — with it off no timer is created, so
    /// nothing reaches the wire at all.</summary>
    private bool ShouldRun => _features.IsEnabled(SyncFeatures.Sync) && _credentials.Current is not null;

    private void OnGateChanged() => ApplyGates();

    /// <summary>
    /// Brings the timer into line with the two gates: started when both are
    /// satisfied, gone when either is not, and neither of those needing a restart.
    /// <para>
    /// An already-running loop is left running rather than rescheduled, so a store
    /// that raises <c>Changed</c> for an unrelated reason does not keep pushing the
    /// next cycle eight more seconds into the future.
    /// </para>
    /// </summary>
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

            // TimeProvider.CreateTimer rather than a System.Threading.Timer,
            // because a real timer is driven by the machine's clock and nothing in
            // a test can move it. Through the provider, FakeTimeProvider fires the
            // same callback on demand. Detached because a gate can change on a
            // writer's call — a pairing saved inside a gesture — and a timer created
            // there would hold its change set for the app's life.
            using (ChangeContext.Detach())
            {
                _timer ??= _time.CreateTimer(_ => OnTickElapsed(), state: null, FirstCycleDelay, CyclePeriod);
            }
        }
    }

    /// <summary>
    /// A tick, which must not throw.
    /// <para>
    /// <c>async void</c> because a timer callback returns void and there is nobody
    /// to hand the task to. A tick runs on a thread pool thread with nobody to hand
    /// a failure to either, and an escaping exception there ends the process — so
    /// the catch is not tidiness, it is the difference between a missed exchange and
    /// a closed window.
    /// </para>
    /// </summary>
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

    /// <summary>The cycle with its own catch around it, so both the timer and the
    /// button call something that cannot fail.</summary>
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

    /// <summary>
    /// One exchange. The gates are read again here, since a button's request never passes
    /// <see cref="ApplyGates"/> and a tick can be in the air when they close.
    /// <para>
    /// <b>A failed result is not an alarm:</b> it is usually a machine with no network, so only an
    /// exception is logged as unexpected.
    /// </para>
    /// </summary>
    private async Task RunCycleAsync()
    {
        if (!ShouldRun) return;

        // The one guard that covers both ways two cycles could overlap: a slow
        // cycle still running when the next tick arrives, and a tick arriving while
        // somebody presses the button. Two exchanges at once would each advance the
        // watermark from what they read before the other saved, and the lower of
        // the two writes last - so the device would skip whatever fell between
        // them, permanently and with nothing failing to say so.
        if (Interlocked.CompareExchange(ref _cycleInFlight, 1, 0) != 0) return;

        // After the guard, never before it: a raise from a cycle that turned out
        // not to be starting would put a screen into a busy state nothing was going
        // to bring it out of.
        Changed?.Invoke();

        try
        {
            // Inside the guard and before anything is read, so a reset asked for
            // while another cycle held the guard is applied by this one rather
            // than trampled by it.
            ApplyPendingResets();

            var session = ResolveSession();

            // A head that composed no session has no sessions to replicate, which
            // is an arrangement rather than a fault. Nothing to do, and no noise.
            if (session is null) return;

            // Once more at once when a token was refused during it - the footer's
            // "Sync now" runs this loop too, so the first press after the service
            // restarted would otherwise read "Unauthorized". See RefusedTokenRerun.
            var result = await RefusedTokenRerun.RunAsync(
                _services, () => session.SyncAsync(_lifetime.Token), _log, "session").ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0005).
            LastError = result switch
            {
                Ok<SessionSyncSummary>(var summary) => Completed(summary),
                Failure { Error: var error } => Failed(error),
            };

            string? Completed(SessionSyncSummary summary)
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
            // The window closed mid-exchange. Nothing failed, and there is nobody
            // left to tell about it.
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

            // A reset that arrived while this cycle held the guard is still
            // pending: the RequestSync it came with was turned away. Now the guard
            // is free, so it runs. It cannot spin: the cycle it starts consumes the
            // flag before it reads anything.
            if (Volatile.Read(ref _pendingRepublish) == 1) RequestSync();
        }
    }

    private void ApplyPendingResets()
    {
        if (Interlocked.Exchange(ref _pendingRepublish, 0) != 1) return;

        _state.Save(_state.Current with { PushWatermark = DateTimeOffset.MinValue });
    }

    /// <summary>
    /// A session for this cycle, where this host composed one. Not a plain <c>GetService</c>, as
    /// <c>TaskSyncWorker.ResolveSession</c> is not: a head with no <see cref="ISessionSyncStateStore"/>
    /// leaves the session registered but unconstructable, and asking for it would throw.
    /// </summary>
    private SessionSyncSession? ResolveSession()
    {
        try
        {
            return _services.GetService<SessionSyncSession>();
        }
        catch (InvalidOperationException ex)
        {
            LogNotComposed(_log, ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A session sync tick failed outside the cycle it was starting.")]
    private static partial void LogTickFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A session sync cycle failed unexpectedly.")]
    private static partial void LogCycleFailedUnexpectedly(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "A session sync cycle did not complete: {Code} {Message}")]
    private static partial void LogCycleIncomplete(ILogger logger, string code, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "A session sync cycle threw.")]
    private static partial void LogCycleThrew(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Session sync is not composed in this host, so the loop has nothing to do.")]
    private static partial void LogNotComposed(ILogger logger, Exception exception);
}
