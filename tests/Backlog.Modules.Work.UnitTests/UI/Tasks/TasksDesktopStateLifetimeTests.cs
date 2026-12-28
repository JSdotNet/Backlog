using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// What the list state leaves running once nobody is looking at it any more.
/// <para>
/// The state schedules two kinds of work that outlive the gesture that started
/// it: a 750 ms debounced save per row, and a 900 ms "just saved" flash. Both
/// are timed, both call back into <c>Changed</c>, and both used to keep going
/// after the state was thrown away — a save writing into a folder the test had
/// already deleted, and a flash resuming inside a renderer that was gone. In an
/// app that is a disposed-object exception nobody sees; in the test host it is
/// work still queued on the runner's own threads when the assembly has finished,
/// which is what turned a fully green desktop UI run red at random (issue #211).
/// </para>
/// <para>
/// So these tests assert the negative: after disposal, nothing more happens.
/// </para>
/// <para>
/// Time is a <see cref="FiringClock"/> the tests move by hand. A test that
/// slept past a threshold could only say "by then", and the one that slept right
/// up against the debounce was a race by construction; advancing the clock to
/// either side of each threshold says exactly which side of it the state is on.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksDesktopStateLifetimeTests : IDisposable
{
    private static readonly TimeSpan QuitBound = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly FiringClock _clock = new();
    private readonly List<TemporaryDirectory> _tempDirs = [];
    private readonly List<TasksDesktopState> _states = [];

    /// <summary>
    /// Typing arms a debounce. Closing the pane before it elapses has to
    /// disarm it — and the pane is what owns the state, so the pane's own
    /// disposal is the trigger, not a separate call a test has to remember.
    /// </summary>
    [Fact]
    public async Task Disposing_the_pane_host_disarms_a_debounced_save()
    {
        var calls = new TaskStoreCalls();
        var host = await TasksPaneHost.CreateAsync(roadmapTags: null, [], _clock, calls);
        var changes = 0;
        host.State.Changed += () => changes++;

        host.State.NewRow();
        var row = host.State.Rows[^1];
        host.State.OnRawTextInput(row, "# Typed and abandoned\n`task` `!draft`\n");

        host.Dispose();
        var afterDisposal = changes;
        var callsAfterDisposal = calls.Count;

        _clock.Advance(TimeSpan.FromSeconds(2));

        // Counted as the save would start, not as it would land: a wrongly fired
        // debounce reaches the use cases before Advance returns, and the row's id
        // only after store I/O this assertion would not wait for.
        Assert.Equal(callsAfterDisposal, calls.Count);
        Assert.Null(row.Id);
        Assert.Equal(afterDisposal, changes);
    }

    /// <summary>
    /// The save flash is a 900 ms delay with a render on either side of it. A
    /// state that has been disposed still had that delay in flight, and it used
    /// to come back and re-render regardless.
    /// </summary>
    [Fact]
    public async Task Disposing_the_state_cancels_the_save_flash()
    {
        var state = State(TempRoot());
        await state.InitializeAsync();

        var row = await WriteEntryAsync(state, "# Saved and dropped\n`task` `!draft`\n");
        Assert.True(row.JustSaved);

        var changes = 0;
        state.Changed += () => changes++;

        state.Dispose();
        var firedAfterDisposal = _clock.Fired;

        _clock.Advance(TimeSpan.FromSeconds(2));

        // Neither the flash's delay nor the "Saved" dwell ran out after
        // disposal. Counted on the clock because a delay that did run out
        // resumes its method wherever the continuation is scheduled, which may
        // be after the count of changes below has been read.
        Assert.Equal(firedAfterDisposal, _clock.Fired);
        Assert.Equal(0, changes);
    }

    /// <summary>
    /// A debounce disposed as it comes due must not save: the store it would
    /// write to belongs to a workspace the owner has finished with. Disposing the
    /// timer alone does not settle this — the callback may already be scheduled —
    /// so the callback has to be told the state is gone.
    /// <para>
    /// This used to sleep 700 ms against the 750 and hope the two raced. On a
    /// moved clock there is no race to hope for: one millisecond short of the
    /// debounce nothing has saved, and past it, after disposal, nothing does.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_debounce_disposed_as_it_comes_due_does_not_save()
    {
        var calls = new TaskStoreCalls();
        var state = State(TempRoot(), calls);
        await state.InitializeAsync();

        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Elapsing right now\n`task` `!draft`\n");

        _clock.Advance(TimeSpan.FromMilliseconds(749));
        Assert.Null(row.Id);

        state.Dispose();
        var callsAfterDisposal = calls.Count;

        _clock.Advance(TimeSpan.FromSeconds(2));

        // A save that started would have called the use cases before Advance
        // returned; see TaskStoreCalls for why the row's id alone cannot say.
        Assert.Equal(callsAfterDisposal, calls.Count);
        Assert.Null(row.Id);
    }

    /// <summary>
    /// Each of the state's three waits ends on its own threshold and not a
    /// millisecond before: the 750 ms debounce, then the 900 ms tick beside the
    /// row it saved, then the 2 s "Saved" band — in that order, because the flash
    /// and the dwell both start where the save lands.
    /// </summary>
    [Fact]
    public async Task Each_wait_ends_on_its_threshold_and_not_before()
    {
        var state = State(TempRoot());
        await state.InitializeAsync();

        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Left to the debounce\n`task` `!draft`\n");

        _clock.Advance(TimeSpan.FromMilliseconds(749));
        Assert.Null(row.Id);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await TasksTestHost.UntilAsync(state, () => row.Id is not null && row.JustSaved && state.SaveState == AppSaveState.Saved);

        _clock.Advance(TimeSpan.FromMilliseconds(899));
        Assert.True(row.JustSaved);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await TasksTestHost.UntilAsync(state, () => !row.JustSaved);
        Assert.Equal(AppSaveState.Saved, state.SaveState);

        _clock.Advance(TimeSpan.FromMilliseconds(1099));
        Assert.Equal(AppSaveState.Saved, state.SaveState);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await TasksTestHost.UntilAsync(state, () => state.SaveState == AppSaveState.Idle);
    }

    /// <summary>
    /// The timer map is written by the typing thread and read-modified by every
    /// timer callback that fires. Typing across the debounce boundary puts both
    /// on it at once, and an unsynchronised <c>Dictionary</c> there does not only
    /// throw — it can drop the entry for a timer that was just armed, leaving a
    /// timer nothing can cancel and a save that lands after the text moved on.
    /// </summary>
    [Fact]
    public async Task Arming_debounces_across_the_boundary_keeps_the_timer_map_intact()
    {
        var state = State(TempRoot());
        await state.InitializeAsync();

        var rows = new List<EntryRow>();
        for (var index = 0; index < 32; index++)
        {
            state.NewRow();
            rows.Add(state.Rows[^1]);
        }

        // Re-arm every row continuously while another thread moves the clock
        // well past the 750 ms debounce, so the arming runs alongside the
        // callbacks the earlier arms come due on — which run on that thread.
        var advancing = Task.Run(() =>
        {
            for (var step = 0; step < 160; step++)
            {
                _clock.Advance(TimeSpan.FromMilliseconds(10));
                Thread.Yield();
            }
        }, TestContext.Current.CancellationToken);

        var revision = 0;
        while (!advancing.IsCompleted)
        {
            revision++;
            foreach (var row in rows)
            {
                state.OnRawTextInput(row, $"# Row {rows.IndexOf(row)} revision {revision}\n`task` `!draft`\n");
            }
        }

        // Every row is then flushed by hand, which is the gesture that has to be
        // able to cancel whatever the last arm left behind.
        foreach (var row in rows)
        {
            await state.EndEditAsync(row);
        }

        await advancing;
        _clock.Advance(TimeSpan.FromSeconds(2));

        foreach (var row in rows)
        {
            Assert.Contains($"revision {revision}", row.RawText, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The Home screens hand the state to bUnit as a scoped service rather than
    /// disposing it themselves, so the claim that the context's disposal reaches
    /// it is worth stating as a test rather than assuming.
    /// </summary>
    [Fact]
    public async Task A_state_registered_with_the_bunit_container_is_disposed_with_the_context()
    {
        var calls = new TaskStoreCalls();
        var state = State(TempRoot(), calls);
        await state.InitializeAsync();

        var context = new BunitContext();
        context.Services.AddScoped(_ => state);
        Assert.Same(state, context.Services.GetRequiredService<TasksDesktopState>());

        var changes = 0;
        state.Changed += () => changes++;

        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Left to the container\n`task` `!draft`\n");

        context.Dispose();
        var afterDisposal = changes;
        var callsAfterDisposal = calls.Count;

        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(callsAfterDisposal, calls.Count);
        Assert.Null(row.Id);
        Assert.Equal(afterDisposal, changes);
    }

    /// <summary>
    /// A window's state is scoped to the window (local ADR 0098 §7), and closing a
    /// popped-out window — or the WebView reloading its page — ends that scope
    /// asynchronously. An edit typed in the last debounce interval is written as the
    /// scope ends rather than dropped with its timer: the next window reads it back.
    /// </summary>
    [Fact]
    public async Task Ending_the_window_scope_writes_a_save_still_waiting_on_its_debounce()
    {
        var root = TempRoot();
        var state = State(root);
        await state.InitializeAsync();

        var services = new ServiceCollection();
        services.AddScoped(_ => state);
        await using var provider = services.BuildServiceProvider();

        var scope = provider.CreateAsyncScope();
        var windowState = scope.ServiceProvider.GetRequiredService<TasksDesktopState>();
        windowState.NewRow();
        var row = windowState.Rows[^1];
        windowState.OnRawTextInput(row, "# Typed as the window closed\n`task` `!draft`\n");

        _clock.Advance(TimeSpan.FromMilliseconds(749));
        Assert.Null(row.Id);

        await scope.DisposeAsync();

        Assert.NotNull(row.Id);

        var next = State(root);
        await next.InitializeAsync();
        Assert.Contains(next.Rows, other => other.Id == row.Id && other.RawText.Contains("Typed as the window closed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Quitting_writes_a_task_still_waiting_on_its_debounce_once()
    {
        var calls = new TaskStoreCalls();
        var edits = new PendingEdits(_clock);
        var state = State(TempRoot(), calls, edits);
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Typed as the app quit\n`task` `!draft`\n");

        await edits.FlushAllAsync(QuitBound).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(row.Id);
        var callsAfterFlush = calls.Count;

        await edits.FlushAllAsync(QuitBound).WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(callsAfterFlush, calls.Count);
    }

    [Fact]
    public async Task Quitting_waits_for_a_task_save_that_is_already_running()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var edits = new PendingEdits(_clock);
        var state = State(TempRoot(), new TaskStoreCalls { HoldSaves = held }, edits);
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Saving as the app quit\n`task` `!draft`\n");
        _clock.Advance(TimeSpan.FromMilliseconds(750));

        var flush = edits.FlushAllAsync(QuitBound);
        await StillWaitingAsync(flush);
        held.SetResult();
        await flush.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(row.Id);
    }

    [Fact]
    public async Task Quitting_while_a_new_task_is_first_saved_writes_the_newer_text_to_that_one_task()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var edits = new PendingEdits(_clock);
        var root = TempRoot();
        var state = State(root, new TaskStoreCalls { HoldSaves = held }, edits);
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Typed first\n`task` `!draft`\n");
        _clock.Advance(TimeSpan.FromMilliseconds(750));
        state.OnRawTextInput(row, "# Typed first and then more\n`task` `!draft`\n");

        var flush = edits.FlushAllAsync(QuitBound);
        await StillWaitingAsync(flush);
        held.SetResult();
        await flush.WaitAsync(Patience, TestContext.Current.CancellationToken);

        await OnlyTheNewerTextIsStoredAsync(root);
    }

    /// <summary>At a Windows sign-out a save begun on the UI thread cannot finish until the app
    /// has answered.</summary>
    [Fact]
    public async Task Quitting_writes_the_other_tasks_while_the_save_of_one_is_held_up()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new TaskStoreCalls { HoldSaves = held };
        var edits = new PendingEdits(_clock);
        var state = State(TempRoot(), calls, edits);
        await state.InitializeAsync();
        state.NewRow();
        var stuck = state.Rows[^1];
        state.OnRawTextInput(stuck, "# Held up\n`task` `!draft`\n");
        _clock.Advance(TimeSpan.FromMilliseconds(750));
        state.OnRawTextInput(stuck, "# Held up and typed on\n`task` `!draft`\n");
        calls.HoldSaves = null;
        state.NewRow();
        var other = state.Rows.Single(row => row != stuck);
        state.OnRawTextInput(other, "# Typed in another task\n`task` `!draft`\n");

        var flush = edits.FlushAllAsync(QuitBound);
        await Polling.WaitUntilAsync(() => Task.FromResult(other.Id is not null), () => "The other task was not written.");

        Assert.Null(stuck.Id);
        Assert.False(flush.IsCompleted);
        held.SetResult();
        await flush.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.NotNull(stuck.Id);
    }

    /// <summary>The press on the window's close takes the focus out of the editor, so its own
    /// save and the quit's arrive together.</summary>
    [Fact]
    public async Task Leaving_a_new_task_while_it_is_first_saved_writes_the_newer_text_to_that_one_task()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var root = TempRoot();
        var state = State(root, new TaskStoreCalls { HoldSaves = held });
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Typed first\n`task` `!draft`\n");
        _clock.Advance(TimeSpan.FromMilliseconds(750));
        state.OnRawTextInput(row, "# Typed first and then more\n`task` `!draft`\n");

        var leaving = state.EndEditAsync(row);
        held.SetResult();
        await leaving.WaitAsync(Patience, TestContext.Current.CancellationToken);

        await OnlyTheNewerTextIsStoredAsync(root);
    }

    private async Task OnlyTheNewerTextIsStoredAsync(string root)
    {
        var next = State(root);
        await next.InitializeAsync();
        var stored = Assert.Single(next.Rows);
        Assert.Contains("Typed first and then more", stored.RawText, StringComparison.Ordinal);
    }

    /// <summary>A flush that does not wait answers at once, well inside this.</summary>
    private static Task StillWaitingAsync(Task flush) =>
        Assert.ThrowsAsync<TimeoutException>(() => flush.WaitAsync(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken));

    [Fact]
    public async Task Quitting_waits_for_the_save_of_a_window_closed_just_before()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var edits = new PendingEdits(_clock);
        var state = State(TempRoot(), new TaskStoreCalls { HoldSaves = held }, edits);
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Typed as the window closed\n`task` `!draft`\n");
        var closing = state.DisposeAsync().AsTask();

        var flush = edits.FlushAllAsync(QuitBound);
        await StillWaitingAsync(flush);
        held.SetResult();
        await flush.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.NotNull(row.Id);
        await closing.WaitAsync(Patience, TestContext.Current.CancellationToken);
    }

    public void Dispose()
    {
        foreach (var state in _states)
        {
            state.Dispose();
        }

        foreach (var dir in _tempDirs)
        {
            TestDatabases.Release(dir.Path);
            dir.Dispose();
        }
    }

    private static async Task<EntryRow> WriteEntryAsync(TasksDesktopState state, string text)
    {
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, text);
        await state.EndEditAsync(row);
        return row;
    }

    private string TempRoot()
    {
        var root = new TemporaryDirectory("backlog-state-lifetime");
        _tempDirs.Add(root);
        return root.Path;
    }

    private TasksDesktopState State(string root, TaskStoreCalls? storeCalls = null, PendingEdits? pendingEdits = null)
    {
        var store = new WorkspaceSettingsStore(root, Path.Combine(root, "settings.json"));
        Assert.Null(store.TryUseRoot(Path.Combine(root, "local")));

        var settings = new GitHubSettingsStore(Path.Combine(root, "github.json"));
        var state = TasksTestHost.StateFor(store, new GitHubIntegration(settings, new StubGitHubClient(), new StubProbe(new GitHubConnection(false, "Not configured."))), clock: _clock, storeCalls: storeCalls, pendingEdits: pendingEdits);
        _states.Add(state);
        return state;
    }
}
