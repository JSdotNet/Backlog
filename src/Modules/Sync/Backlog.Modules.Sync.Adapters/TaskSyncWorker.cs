using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// A timer that runs <see cref="TaskSyncSession.SyncAsync"/> on its own while sync
/// is on and the device paired. A session is resolved per cycle, never held; a host
/// that composed none has nothing to do.
/// </summary>
/// <remarks>
/// Not an <c>IHostedService</c>: the MAUI desktop head never starts one, so this is
/// constructed, not started. Holding a session would pin one <see cref="HttpClient"/>
/// handler chain for the process.
/// </remarks>
public sealed partial class TaskSyncWorker : ITaskFeedTrigger, ITaskSyncCycles, IDisposable
{
    /// <summary>
    /// How long after the loop starts the first cycle runs.
    /// </summary>
    /// <remarks>Short, for a person who just switched sync on or paired; not zero, so a
    /// launch draws its window first. Internal so tests drive the loop by this number.</remarks>
    internal static readonly TimeSpan FirstCycleDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often a cycle runs after the first one; sooner is <see cref="RequestSync"/>'s job.
    /// </summary>
    /// <remarks>Set by cost, not freshness: a cycle is two requests even when nothing
    /// changed, on a laptop whose radio and battery are the budget.</remarks>
    internal static readonly TimeSpan CyclePeriod = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long after a local write a cycle runs, when the host wired Work's
    /// <see cref="ITaskReplication"/>, whose <c>Changed</c> carries every task changed here. A
    /// debounce: it restarts on every write, so a burst of saves costs one exchange.
    /// </summary>
    /// <remarks>Short because it bounds the window in which two machines can edit one
    /// task unseen, and last-write-wins keeps only one of them.</remarks>
    internal static readonly TimeSpan ChangeSettleDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// What a person is told when a cycle failed in a way nobody planned for; the
    /// exception's detail goes to the log, which a head composing these workers must keep.
    /// </summary>
    /// <remarks>The Devices panel's sentence, repeated rather than shared: that constant
    /// lives in <c>Backlog.Desktop.UI</c>, which this project may not reference.</remarks>
    public const string UnexpectedFailure = "The sync service could not be reached. Try again in a moment.";

    /// <summary>Guards <see cref="_timer"/> and <see cref="_disposed"/> together,
    /// because the pair is what decides whether a tick may still be scheduled: a
    /// store raising <c>Changed</c> on one thread while the screen disposes the
    /// worker on another is otherwise a timer created after disposal, which
    /// nothing would ever stop.</summary>
    private readonly Lock _gate = new();

    private readonly IServiceProvider _services;
    private readonly IAppFeatureSettings _features;
    private readonly IDeviceCredentialStore _credentials;
    private readonly ITaskSyncStateStore _state;
    private readonly TimeProvider _time;
    private readonly ITaskReplication? _tasks;
    private readonly IGitHubSettingsReplication? _github;
    private readonly ILogger _log;

    /// <summary>Completed when the first cycle this worker runs has finished,
    /// whether it succeeded or failed — what <see cref="CatchUpAsync"/> waits
    /// for.</summary>
    private readonly TaskCompletionSource _firstCycle = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Cancelled on disposal and handed to every exchange, so a cycle
    /// that is half way through a page when the window closes is asked to stop
    /// rather than left running against a provider that is going away.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>
    /// The guard and the count of cycles in one number: one step up when a cycle takes the
    /// guard, one when it lets go, so it is odd while a cycle is in flight.
    /// </summary>
    /// <remarks>One word, so <see cref="TryTakeGuard"/> can turn an answered request away
    /// without holding the guard.</remarks>
    private long _cycleState;

    /// <summary>
    /// A reset that has been asked for and not yet taken effect, one flag each, applied
    /// by whichever cycle next holds the guard before it reads anything.
    /// </summary>
    /// <remarks>Not written straight to the store: a cycle already running would save
    /// its advanced watermark over the reset, and the request that followed would be turned
    /// away by the overlap guard.</remarks>
    private int _pendingRepublish;

    /// <inheritdoc cref="_pendingRepublish"/>
    private int _pendingRehydrate;

    private ITimer? _timer;

    /// <summary>The one-shot timer a local write arms, and re-arms while writes
    /// keep coming. Under <see cref="_gate"/> with the schedule timer, for the
    /// same reason.</summary>
    private ITimer? _settle;

    /// <summary>Set when the settle timer fired, cleared by the cycle that answers
    /// it. The same arrangement as <see cref="_pendingRepublish"/>, for the same
    /// reason: a cycle already in flight turns the request away, and without the
    /// flag the write that caused it would wait for the next tick.</summary>
    private int _changeSettled;

    private bool _disposed;

    /// <param name="tasks">Work's answer to the exchange (local ADR 0085 §11): its local-change
    /// notice runs a cycle <see cref="ChangeSettleDelay"/> later, and it says which of Work's
    /// documents this head keeps. Null on a head that composed none: schedule and button only.</param>
    /// <param name="github">The GitHub settings replication port, for its local-change
    /// notice only (local ADR 0088 §6 and §7). Null on a head that keeps no GitHub settings.</param>
    public TaskSyncWorker(
        IServiceProvider services,
        IAppFeatureSettings features,
        IDeviceCredentialStore credentials,
        ITaskSyncStateStore state,
        TimeProvider time,
        ILogger<TaskSyncWorker>? log = null,
        ITaskReplication? tasks = null,
        IGitHubSettingsReplication? github = null)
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
        _tasks = tasks;
        _github = github;
        _log =log ?? NullLogger<TaskSyncWorker>.Instance;

        // Both gates can move while the app is running, and each of them moving
        // is somebody watching to see whether it worked.
        _features.Changed += OnGateChanged;
        _credentials.Changed += OnGateChanged;
        if (_tasks is not null) _tasks.Changed += OnLocalChange;
        if (_github is not null) _github.Changed += OnLocalChange;

        ApplyGates();
    }

    /// <summary>
    /// Raised at both ends of a cycle, whether it succeeded or failed, so a
    /// screen showing <see cref="LastSummary"/> or <see cref="LastError"/> can
    /// redraw, <see cref="IsSyncing"/> included. A cycle that declines to start raises
    /// neither. Raised on a thread pool thread: a renderer has to marshal.
    /// </summary>
    public event Action? Changed;

    /// <summary>What the last exchange that succeeded did, or null when none has
    /// yet. Left alone by a failure, so a device that has been offline since
    /// lunch still shows what it did at lunch.</summary>
    public TaskSyncSummary? LastSummary { get; private set; }

    /// <summary>Why the last cycle failed, or null when the last one worked.
    /// Cleared by a success, so the sentence on screen is never older than the
    /// summary beside it.</summary>
    public string? LastError { get; private set; }

    /// <summary>True while a cycle is in flight, for a button to show busy.</summary>
    public bool IsSyncing => (Volatile.Read(ref _cycleState) & 1) != 0;

    /// <summary>How many cycles have taken the guard, one in flight included.</summary>
    private long CyclesStarted => (Interlocked.Read(ref _cycleState) + 1) / 2;

    /// <inheritdoc/>
    TaskSyncCycle? ITaskSyncCycles.LastCycle => LastSummary is { } summary ? new TaskSyncCycle(summary.At, summary.Applied) : null;

    /// <inheritdoc/>
    bool ITaskSyncCycles.LastFailed => LastError is not null;

    /// <summary>Where this device's progress is kept, for a settings screen to
    /// show. Passed through rather than making the screen resolve a second
    /// collaborator for one line of text.</summary>
    public string StorePath => _state.StorePath;

    /// <summary>
    /// Runs a cycle now on the thread pool, and returns before it has done anything;
    /// never blocks or throws. What happened arrives through <see cref="Changed"/>. A
    /// request that lands while a cycle is running does nothing.
    /// </summary>
    public void RequestSync() => _ = RequestSyncAsync();

    /// <summary>
    /// Forgets how far this device has pushed, so the next cycle offers every
    /// live task, tombstone and whole document on the machine again. Recorded rather
    /// than written, and applied by the next cycle (<see cref="_pendingRepublish"/>).
    /// </summary>
    /// <remarks>Safe to resend: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie</remarks>
    public void RepublishEverything()
    {
        Volatile.Write(ref _pendingRepublish, 1);
        RequestSync();
    }

    /// <summary>
    /// Forgets the feed position, so the next cycle reads the owner's change feed
    /// from the beginning — the way to refill a machine whose task database was emptied
    /// or restored. Recorded rather than written, as <see cref="RepublishEverything"/> is,
    /// so it runs in the next cycle rather than the next tick.
    /// </summary>
    public void RehydrateFromScratch()
    {
        Volatile.Write(ref _pendingRehydrate, 1);
        RequestSync();
    }

    /// <summary>Stops the loop, cancels whatever cycle is in flight, and lets go
    /// of both stores. Unsubscribing matters more than stopping the timer does: a
    /// worker that stayed on a singleton store's event would be kept alive by it
    /// and would go on starting cycles through a provider that has been disposed
    /// underneath it.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _settle?.Dispose();
            _settle = null;
        }

        _features.Changed -= OnGateChanged;
        _credentials.Changed -= OnGateChanged;
        if (_tasks is not null) _tasks.Changed -= OnLocalChange;
        if (_github is not null) _github.Changed -= OnLocalChange;

        _lifetime.Cancel();
        _lifetime.Dispose();

        // No cycle will run now, so nothing waiting for the first one should.
        _firstCycle.TrySetResult();
    }

    /// <summary>
    /// Waits for this device to have pulled once, for at most
    /// <paramref name="timeout"/>, asking for a cycle now. Returns at once when the loop
    /// is not running or the first cycle has finished; a failed cycle counts as finished,
    /// and a timeout is logged, never thrown.
    /// </summary>
    /// <remarks>Decision: local ADR 0085 §11</remarks>
    public async Task CatchUpAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (_firstCycle.Task.IsCompleted || !ShouldRun) return;

        RequestSync();

        try
        {
            await _firstCycle.Task.WaitAsync(timeout, _time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            LogFirstCycleTimedOut(_log, timeout);
        }
    }

    /// <summary>What <see cref="RequestSync"/> discards. Internal so a test can
    /// wait for the dispatch the button deliberately does not wait for -
    /// otherwise "a request that arrives during a cycle starts no second one" can
    /// only be written as a sleep, and a sleep asserts the machine's speed rather
    /// than the guard.</summary>
    /// <param name="requestedAfter">The number of the last cycle that cannot have answered this
    /// request, or null for the latest one started by now.</param>
    internal Task RequestSyncAsync(long? requestedAfter = null)
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
        }

        var after = requestedAfter ?? CyclesStarted;

        // A cycle is nobody's gesture: its pages open their own sync change sets.
        using (ChangeContext.Detach())
        {
            return Dispatch(() => RunGuardedAsync(after));
        }
    }

    /// <summary>How a request reaches the thread pool. Internal so a test can hold a
    /// dispatch back the way a busy pool does, and release it after the cycles it
    /// raced have run.</summary>
    internal Func<Func<Task>, Task> Dispatch { get; set; } = work => Task.Run(work, CancellationToken.None);

    /// <summary>Both gates, read together. A device with task sync on and no
    /// credential has no owner to replicate under, and a paired device with the
    /// feature off has asked for its tasks to stay on the machine; either one is
    /// reason enough for the loop not to exist.</summary>
    private bool ShouldRun => _features.IsEnabled(SyncFeatures.Sync) && _credentials.Current is not null;

    private void OnGateChanged() => ApplyGates();

    /// <summary>
    /// A task was written on this machine: arm the one-shot settle timer, or push it
    /// back if it is already armed, which makes it a debounce. Gated as a tick is.
    /// </summary>
    private void OnLocalChange()
    {
        lock (_gate)
        {
            if (_disposed || !ShouldRun) return;

            if (_settle is null)
            {
                // Created on the writer's call, inside its save, so without the
                // detachment the timer would hold the writer's execution context — its
                // change set (local ADR 0086 §7), the Tasks pane's self-write mark — and
                // every cycle after would run in it for the app's life.
                using (ChangeContext.Detach())
                {
                    _settle = _time.CreateTimer(_ => OnSettled(), state: null, ChangeSettleDelay, Timeout.InfiniteTimeSpan);
                }
            }
            else
            {
                _settle.Change(ChangeSettleDelay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>The writes have stopped for <see cref="ChangeSettleDelay"/>: run a
    /// cycle now. Recorded before it is requested, so a cycle already holding the
    /// guard - which turns the request away - runs one more on its way out and
    /// the write does not wait for the tick.</summary>
    private void OnSettled()
    {
        Volatile.Write(ref _changeSettled, 1);
        RequestSync();
    }

    /// <summary>
    /// Brings the timer into line with the two gates: started when both are
    /// satisfied, gone when either is not, with no restart needed. A running loop
    /// is left running, so an unrelated <c>Changed</c> does not keep deferring the next cycle.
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
            // because a real timer is driven by the machine's clock and nothing
            // in a test can move it: the schedule would then only be assertable
            // by waiting for it. Through the provider, FakeTimeProvider fires the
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
    /// </summary>
    /// <remarks><c>async void</c> because a timer callback returns void; an exception
    /// escaping it on the thread pool would end the process, so the catch stays.</remarks>
    private async void OnTickElapsed()
    {
        try
        {
            await RunGuardedAsync(requestedAfter: null).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // RunGuardedAsync already swallows everything a cycle can raise, so
            // reaching here means the guard itself failed. Swallowed all the
            // same, and for the reason above: the next tick tries again.
            LogTickFailed(_log, ex);
        }
    }

    /// <summary>The cycle with its own catch around it, so both the timer and the
    /// button call something that cannot fail. <paramref name="requestedAfter"/> is the
    /// number of the last cycle that cannot have answered the request, or null for a tick,
    /// which no earlier cycle answers.</summary>
    private async Task RunGuardedAsync(long? requestedAfter)
    {
        try
        {
            await RunCycleAsync(requestedAfter).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogCycleFailedUnexpectedly(_log, ex);
        }
    }

    /// <summary>
    /// One exchange, if both gates are open now: a button request never passed
    /// <see cref="ApplyGates"/>, and a tick can be in the air when a device is unpaired.
    /// </summary>
    /// <remarks>A failed result is logged as information, not error: it is usually no
    /// network. Only an exception is unexpected.</remarks>
    private async Task RunCycleAsync(long? requestedAfter)
    {
        if (!ShouldRun) return;

        // The one guard that covers both ways two cycles could overlap: a slow
        // cycle still running when the next tick arrives, and a tick arriving
        // while somebody presses the button. Two exchanges at once would each
        // advance the watermark from what they read before the other saved, and
        // the lower of the two writes last - so the device would skip whatever
        // fell between them, permanently and with nothing failing to say so.
        if (TryTakeGuard(requestedAfter) is not { } cycle) return;

        // After the guard, never before it: a raise from a cycle that turned out
        // not to be starting would put a screen into a busy state nothing was
        // going to bring it out of.
        Changed?.Invoke();

        try
        {
            // Inside the guard and before anything is read, so a reset asked for
            // while another cycle held the guard is applied by this one rather
            // than trampled by it. The settle flag is consumed here for the same
            // reason: this cycle's push reads the store after this line, so it
            // carries every write that fired the timer.
            ApplyPendingResets();
            ApplyFeedReplays();
            Interlocked.Exchange(ref _changeSettled, 0);

            var session = ResolveSession();

            // A head that composed no session has nothing to replicate, which is
            // an arrangement rather than a fault. Nothing to do, and no noise.
            if (session is null) return;

            // Once more at once when a token was refused during it; see
            // RefusedTokenRerun for why, and for why never twice.
            var result = await RefusedTokenRerun.RunAsync(
                _services, () => session.SyncAsync(_lifetime.Token), _log, "task").ConfigureAwait(false);

            // A switch expression, so CS8509 proves both cases handled (app-defaults ADR 0007).
            LastError = result switch
            {
                Ok<TaskSyncSummary>(var summary) => Completed(summary),
                Failure { Error: var error } => Failed(error),
            };

            string? Completed(TaskSyncSummary summary)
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
        catch (ObjectDisposedException) when (HostShutdown.IsUnderWay(_services, _lifetime))
        {
            // The host was disposed under the cycle.
        }
        catch (Exception ex)
        {
            LogCycleThrew(_log, ex);
            LastError = UnexpectedFailure;
        }
        finally
        {
            // A full fence, so the flags below are read only once the guard is free.
            Interlocked.Increment(ref _cycleState);

            // Succeeded or failed, this device has now tried to pull: whatever was
            // waiting to read the roadmap reads what it holds.
            _firstCycle.TrySetResult();

            Changed?.Invoke();

            // A reset that arrived while this cycle held the guard is still
            // pending: the RequestSync it came with was turned away. Now the
            // guard is free, so it runs - which is what makes "reset" mean the
            // next cycle rather than the next tick, five minutes away. It cannot
            // spin: the cycle it starts consumes the flags before it reads
            // anything, so the second pass finds nothing pending.
            // Asked under this cycle's own number: the turned-away request may have started
            // the next cycle already, and that one answers this request too.
            if (ResetPending || Volatile.Read(ref _changeSettled) == 1) _ = RequestSyncAsync(cycle);
        }
    }

    /// <summary>
    /// Takes the guard and returns the number of the cycle that now holds it, or null when a
    /// cycle is in flight or one numbered above <paramref name="requestedAfter"/> has run and
    /// so answered the request. No cycle answers a null one, a tick.
    /// </summary>
    /// <remarks>Neither refusal ever holds the guard: a new request arriving at that moment
    /// would be turned away, and nothing would look at its flag before the next tick.</remarks>
    private long? TryTakeGuard(long? requestedAfter)
    {
        var seen = Volatile.Read(ref _cycleState);

        while (true)
        {
            if ((seen & 1) != 0) return null;

            var started = seen / 2;
            if (started > requestedAfter) return null;

            var was = Interlocked.CompareExchange(ref _cycleState, seen + 1, seen);
            if (was == seen) return started + 1;

            seen = was;
        }
    }

    /// <summary>True while either reset is waiting for a cycle to carry it
    /// out.</summary>
    private bool ResetPending =>
        Volatile.Read(ref _pendingRepublish) == 1 || Volatile.Read(ref _pendingRehydrate) == 1;

    /// <summary>
    /// Takes whichever resets are pending and writes them, as one save, so no state
    /// between the two reaches disk. Claimed with <see cref="Interlocked.Exchange(ref int, int)"/>,
    /// so a reset arriving meanwhile stays pending for the next cycle.
    /// </summary>
    private void ApplyPendingResets()
    {
        var republish = Interlocked.Exchange(ref _pendingRepublish, 0) == 1;
        var rehydrate = Interlocked.Exchange(ref _pendingRehydrate, 0) == 1;

        if (!republish && !rehydrate) return;

        var state = _state.Current;

        // Every document the push offers again: the tasks, the roadmap's two, the
        // GitHub settings' two, every goal and every impediment.
        if (republish) state = state with { PushWatermark = DateTimeOffset.MinValue, DocumentWatermarks = null };
        if (rehydrate) state = state with { PullCursor = null };

        _state.Save(state);
    }

    /// <summary>
    /// Reads the feed from the start once for each replayable kind this head keeps and
    /// has not replayed yet, recorded in the same save so a restart does not take it again.
    /// </summary>
    /// <remarks>A build that could not take a kind moved its cursor past such documents;
    /// a replayed page writes nothing. Decision: local ADR 0088 §3</remarks>
    private void ApplyFeedReplays()
    {
        var state = _state.Current;
        var missing = KindsThisHeadTakes().Where(kind => !state.HasReplayedFeedFor(kind)).ToList();
        if (missing.Count == 0) return;

        foreach (var kind in missing) state = state.WithFeedReplay(kind);

        _state.Save(state with { PullCursor = null });
    }

    /// <summary>The replayable kinds Work keeps on this head.</summary>
    private IEnumerable<string> KindsThisHeadTakes() =>
        _tasks is null
            ? []
            : WorkFeedRoutes.Replayable.Where(each => _tasks.Keeps(each.Document)).Select(each => each.Kind);

    /// <summary>
    /// A session for this cycle, or null where this host composed none.
    /// </summary>
    /// <remarks>Guarded because on a head that chose no <see cref="ITaskSyncStateStore"/>
    /// the session is registered but unconstructable, and resolving it throws.</remarks>
    private TaskSyncSession? ResolveSession()
    {
        try
        {
            return _services.GetService<TaskSyncSession>();
        }
        catch (InvalidOperationException ex)
        {
            LogNotComposed(_log, ex);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The first task sync cycle had not finished after {Timeout}; the roadmap reads what this device holds.")]
    private static partial void LogFirstCycleTimedOut(ILogger logger, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Error, Message = "A task sync tick failed outside the cycle it was starting.")]
    private static partial void LogTickFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "A task sync cycle failed unexpectedly.")]
    private static partial void LogCycleFailedUnexpectedly(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "A task sync cycle did not complete: {Code} {Message}")]
    private static partial void LogCycleIncomplete(ILogger logger, string code, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "A task sync cycle threw.")]
    private static partial void LogCycleThrew(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Task sync is not composed in this host, so the loop has nothing to do.")]
    private static partial void LogNotComposed(ILogger logger, Exception exception);
}
