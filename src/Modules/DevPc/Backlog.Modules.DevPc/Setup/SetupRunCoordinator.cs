using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.Setup;

/// <summary>
/// Drives one setup run of this PC over its ports: checks the PC, runs the steps one at a time in the
/// background, saves the run after each, and stops where the person has to act — a restart asked for,
/// or the end. The rules are <see cref="SetupRunEngine"/>'s.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#setup-run</remarks>
public sealed class SetupRunCoordinator : ISetupRun
{
    private readonly IDevToolService _tools;
    private readonly ISetupRunStore _store;
    private readonly ISetupStepRunner _runner;
    private readonly ISetupRestart _restart;
    private readonly IWingetCheck _winget;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private Task _loop = Task.CompletedTask;
    private SetupRunState? _state;
    private bool _running;

    public SetupRunCoordinator(
        IDevToolService tools,
        ISetupRunStore store,
        ISetupStepRunner runner,
        ISetupRestart restart,
        IWingetCheck winget,
        TimeProvider time)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _restart = restart ?? throw new ArgumentNullException(nameof(restart));
        _winget = winget ?? throw new ArgumentNullException(nameof(winget));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public SetupRunState? Current
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    public event Action? Changed;

    /// <summary>The loop running now, so a test can wait for it; completed when none runs.</summary>
    internal Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _loop;
            }
        }
    }

    public async Task<SetupReview> ReviewAsync(CancellationToken ct = default)
    {
        // winget first: without it the app installs nothing, and the Review says so before anything else.
        var winget = await _winget.IsAvailableAsync(ct).ConfigureAwait(false);
        var catalog = await _tools.ListAsync(ct).ConfigureAwait(false);

        return SetupPlan.Review(catalog.Tools, winget, catalog.Message);
    }

    public Task StartAsync(SetupReview review, IReadOnlyCollection<string> leftOut, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(leftOut);

        lock (_gate)
        {
            if (_running)
            {
                return Task.CompletedTask;
            }

            Keep(SetupRunEngine.Start(review, leftOut, _time.GetUtcNow()));
        }

        RunInBackground();

        return Task.CompletedTask;
    }

    public async Task<bool> ResumeAsync(CancellationToken ct = default)
    {
        SetupRunState state;
        bool restarted;
        lock (_gate)
        {
            if (_running)
            {
                return true;
            }

            if ((_state ?? _store.Load()) is not { } saved)
            {
                return false;
            }

            (state, restarted) = SetupRunEngine.Resume(saved, _restart.BootedAt);
            Keep(state);
        }

        if (restarted)
        {
            await _restart.CancelStartAfterSignInAsync(ct).ConfigureAwait(false);
        }

        RunInBackground();

        return !state.Finished;
    }

    public Task RetryAsync(string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (!IsRunning)
        {
            Update(state => SetupRunEngine.Retry(state, key));
            RunInBackground();
        }

        return Task.CompletedTask;
    }

    public void RequestStop() => Update(SetupRunEngine.Stop);

    public async Task<(bool Restarting, string Message)> RestartNowAsync(CancellationToken ct = default)
    {
        if (!await _restart.StartAfterSignInAsync(ct).ConfigureAwait(false))
        {
            return (false, "Dev PCs could not arrange to open after you sign in, so it did not restart. Restart yourself and open Dev PCs again.");
        }

        if (!await _restart.RestartAsync(ct).ConfigureAwait(false))
        {
            await _restart.CancelStartAfterSignInAsync(ct).ConfigureAwait(false);
            return (false, "Windows did not restart. Save your work and try again, or restart yourself.");
        }

        // On a PC the restart ends this process before this matters; where it does not, as in the
        // harness, the run continues as it would after sign-in.
        await ResumeAsync(ct).ConfigureAwait(false);

        return (true, "This PC restarts now. Dev PCs opens after you sign in and continues.");
    }

    public Task RestartLaterAsync(CancellationToken ct = default)
    {
        Update(SetupRunEngine.Defer);
        RunInBackground();

        return Task.CompletedTask;
    }

    public async Task SetHandDoneAsync(string key, bool done, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await _tools.AcknowledgeAsync(key, done, ct).ConfigureAwait(false);
        Update(state => SetupRunEngine.SetHandDone(state, key, done));
        RunInBackground();
    }

    public async Task DiscardAsync(CancellationToken ct = default)
    {
        if (IsRunning)
        {
            return;
        }

        _store.Clear();
        await _restart.CancelStartAfterSignInAsync(ct).ConfigureAwait(false);
        lock (_gate)
        {
            _state = null;
        }

        Changed?.Invoke();
    }

    /// <summary>Starts the loop when a step can run and none does; it ends at the first point the person
    /// has to act.</summary>
    private void RunInBackground()
    {
        lock (_gate)
        {
            if (!_running && _state is { } state && !SetupRunEngine.AwaitsRestart(state) && SetupRunEngine.Next(state) is not null)
            {
                _running = true;
                _loop = Task.Run(RunLoopAsync);
            }
        }

        Changed?.Invoke();
    }

    private async Task RunLoopAsync()
    {
        try
        {
            while (BeginNext() is { } step)
            {
                Changed?.Invoke();
                var outcome = await RunStepAsync(step).ConfigureAwait(false);
                Update(state => SetupRunEngine.Complete(state, step.Key, outcome, _time.GetUtcNow()));
            }
        }
        finally
        {
            lock (_gate)
            {
                _running = false;
            }

            Changed?.Invoke();
        }
    }

    /// <summary>Marks the next step running, or ends the loop when none can run. Both under one lock, so a
    /// change that makes a step ready either is seen here or starts a loop of its own.</summary>
    private SetupStepRecord? BeginNext()
    {
        lock (_gate)
        {
            if (_state is { } state && !SetupRunEngine.AwaitsRestart(state) && SetupRunEngine.Next(state) is { } step)
            {
                Keep(SetupRunEngine.Begin(state, step.Key, _time.GetUtcNow()));
                return step;
            }

            if (_state is { } last)
            {
                Keep(SetupRunEngine.Settle(last));
            }

            _running = false;
            return null;
        }
    }

    /// <summary>
    /// Runs one step. The start after sign-in is arranged before a step the list says restarts the PC, and
    /// as soon as any step asks for one: an installer or a script may restart the PC itself.
    /// </summary>
    private async Task<SetupStepOutcome> RunStepAsync(SetupStepRecord step)
    {
        try
        {
            if (step.NeedsRestart)
            {
                await _restart.StartAfterSignInAsync().ConfigureAwait(false);
            }

            var outcome = await _runner.RunAsync(step, CancellationToken.None).ConfigureAwait(false);

            if (outcome.Result is SetupStepResult.RestartNeeded)
            {
                await _restart.StartAfterSignInAsync().ConfigureAwait(false);
            }
            else if (step.NeedsRestart && outcome.Result is SetupStepResult.Failed && Current?.RestartRequestedAt is null)
            {
                await _restart.CancelStartAfterSignInAsync().ConfigureAwait(false);
            }

            return outcome;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new SetupStepOutcome(SetupStepResult.Failed, exception.Message);
        }
    }

    /// <summary>Applies <paramref name="change"/> to the run as it stands now, saves it and tells the screens.</summary>
    private void Update(Func<SetupRunState, SetupRunState> change)
    {
        lock (_gate)
        {
            if (_state is not { } state)
            {
                return;
            }

            Keep(change(state));
        }

        Changed?.Invoke();
    }

    /// <summary>Holds and saves <paramref name="state"/>; the caller holds the lock, so the file keeps the order.</summary>
    private void Keep(SetupRunState state)
    {
        _state = state;
        _store.Save(state);
    }
}
