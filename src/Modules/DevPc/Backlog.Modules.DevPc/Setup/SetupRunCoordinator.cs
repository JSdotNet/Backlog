using Backlog.Modules.DevPc.Contracts;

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
    private readonly ISetupScripts _scripts;
    private readonly TimeProvider _time;
    private readonly Func<CancellationToken, Task<ToolListReading>>? _openList;
    private readonly Lock _gate = new();
    private Task _loop = Task.CompletedTask;
    private SetupRunState? _state;
    private bool _running;

    /// <param name="tools">The tools service over the list.</param>
    /// <param name="store">Where the run is saved.</param>
    /// <param name="runner">Runs a step and a check.</param>
    /// <param name="restart">Restarts the PC.</param>
    /// <param name="winget">Whether winget is there.</param>
    /// <param name="scripts">The scripts beside the list, and which of them the person read.</param>
    /// <param name="time">The clock.</param>
    /// <param name="openList">Opens the list before the first step of each start; null when it is open already.</param>
    public SetupRunCoordinator(
        IDevToolService tools,
        ISetupRunStore store,
        ISetupStepRunner runner,
        ISetupRestart restart,
        IWingetCheck winget,
        ISetupScripts scripts,
        TimeProvider time,
        Func<CancellationToken, Task<ToolListReading>>? openList = null)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _restart = restart ?? throw new ArgumentNullException(nameof(restart));
        _winget = winget ?? throw new ArgumentNullException(nameof(winget));
        _scripts = scripts ?? throw new ArgumentNullException(nameof(scripts));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _openList = openList;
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

        var toRead = new Dictionary<string, SetupScript>(StringComparer.OrdinalIgnoreCase);
        var checks = await CheckAsync(catalog.Tools, toRead, ct).ConfigureAwait(false);
        var review = SetupPlan.Review(catalog.Tools, winget, catalog.Message, checks);

        foreach (var name in review.Steps.Select(step => step.Script).OfType<string>())
        {
            Unread(name, toRead);
        }

        return review with
        {
            ScriptsToRead = [.. toRead.Values.Select(script => new SetupScriptToRead(script, _scripts.LastRead(script.Name) is not null))]
        };
    }

    /// <summary>
    /// Runs the check command of every row the person did not confirm by hand, and answers what each said, by
    /// row key. A check that uses a script the person has not read is not run: the script joins
    /// <paramref name="toRead"/>.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, SetupCheckResult>> CheckAsync(IReadOnlyList<DevToolInfo> tools, Dictionary<string, SetupScript> toRead, CancellationToken ct)
    {
        var checks = new Dictionary<string, SetupCheckResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in tools)
        {
            if (row is not { Kind: DevToolKind.Application, ConfiguredEnabled: true, Setup.Check: { } check }
                || DevToolStates.Of(row) is DevToolState.Confirmed)
            {
                continue;
            }

            var scripts = DevToolSetupStep.ScriptsOf(check).ToList();
            var unread = scripts.Count(name => Unread(name, toRead));
            checks[row.Key] = scripts.Any(name => _scripts.Read(name) is null) ? SetupCheckResult.NotRun
                : unread > 0 ? SetupCheckResult.Unread
                : await _runner.CheckAsync(check, ct).ConfigureAwait(false);
        }

        return checks;
    }

    /// <summary>Whether the person has not read the script <paramref name="name"/> in its present content, in
    /// which case it joins <paramref name="toRead"/>. False for a missing script.</summary>
    private bool Unread(string name, Dictionary<string, SetupScript> toRead)
    {
        if (_scripts.Read(name) is not { } script
            || string.Equals(_scripts.LastRead(name), script.Hash, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        toRead.TryAdd(script.Name, script);
        return true;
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

        // Start waits on the Review until the person ticks that they read these.
        _scripts.MarkRead([.. review.ScriptsToReadFor(leftOut).Select(read => read.Script)]);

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
        var owns = true;
        try
        {
            // Without a list every step would fail for that reason alone, so they keep waiting.
            if (!await ListOpenAsync().ConfigureAwait(false))
            {
                return;
            }

            while (true)
            {
                if (BeginNext() is not { } step)
                {
                    // BeginNext ended this loop, so a running one is now another's.
                    owns = false;
                    return;
                }

                Changed?.Invoke();
                if (await RunStepAsync(step).ConfigureAwait(false) is { } outcome)
                {
                    Update(state => SetupRunEngine.Complete(state, step.Key, outcome, _time.GetUtcNow()));
                }
            }
        }
        finally
        {
            if (owns)
            {
                lock (_gate)
                {
                    _running = false;
                }
            }

            Changed?.Invoke();
        }
    }

    /// <summary>Whether there is a list to run from, opened now when it was not yet; the kept copy counts.</summary>
    private async Task<bool> ListOpenAsync()
    {
        if (_openList is null)
        {
            return true;
        }

        try
        {
            return (await _openList(CancellationToken.None).ConfigureAwait(false)).Found;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return false;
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
    /// as soon as any step asks for one: an installer or a script may restart the PC itself. Null when only the
    /// check ran and the step still waits for what it needs.
    /// </summary>
    private async Task<SetupStepOutcome?> RunStepAsync(SetupStepRecord step)
    {
        try
        {
            if (await AlreadyDoneAsync(step).ConfigureAwait(false) is { } done)
            {
                return done;
            }

            if (step.InPlace)
            {
                Update(state => SetupRunEngine.CheckedNotDone(state, step.Key));
                if (Current?.Find(step.Key) is not { Status: SetupStepStatus.Running })
                {
                    return null;
                }
            }

            if (step.NeedsRestart)
            {
                await _restart.StartAfterSignInAsync().ConfigureAwait(false);
            }

            var outcome = SetupRunEngine.LimitRestarts(
                step,
                ScriptRefusal(step) ?? await _runner.RunAsync(step, CancellationToken.None).ConfigureAwait(false));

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

    /// <summary>Done without running, when the step's check answers done — a step finished before a restart, or
    /// found done once the scripts its check runs were read — or gives no answer for a step in place. Null
    /// when the step has to run.</summary>
    private async Task<SetupStepOutcome?> AlreadyDoneAsync(SetupStepRecord step)
    {
        if (step.Check is not { } check)
        {
            return null;
        }

        var runnable = DevToolSetupStep.ScriptsOf(check).All(name => _scripts.Read(name) is { } script
            && string.Equals(_scripts.LastRead(name), script.Hash, StringComparison.OrdinalIgnoreCase));

        return (runnable ? await _runner.CheckAsync(check).ConfigureAwait(false) : SetupCheckResult.NotRun) switch
        {
            SetupCheckResult.Done => new SetupStepOutcome(SetupStepResult.Done, "Done already: its check passed") { AlreadyDone = true },
            SetupCheckResult.NotRun when step.InPlace => new SetupStepOutcome(SetupStepResult.Done, "Done, not checked: it is on this PC, but its check could not run") { AlreadyDone = true, NotChecked = true },
            _ => null
        };
    }

    /// <summary>Why <paramref name="step"/>'s script may not run: it is gone, or its content is not the one
    /// the person read. Null when it may, or the step runs no script.</summary>
    private SetupStepOutcome? ScriptRefusal(SetupStepRecord step)
    {
        if (step.Script is not { } name)
        {
            return null;
        }

        if (_scripts.Read(name) is not { } script)
        {
            return new SetupStepOutcome(SetupStepResult.Failed, $"Its script {name} is not in the list's scripts folder");
        }

        return string.Equals(_scripts.LastRead(name), script.Hash, StringComparison.OrdinalIgnoreCase)
            ? null
            : new SetupStepOutcome(SetupStepResult.Failed, $"Its script {name} changed since you read it, so it did not run. Check the PC again to read it");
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
