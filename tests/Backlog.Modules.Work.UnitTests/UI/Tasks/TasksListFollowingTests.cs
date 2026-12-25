using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// What a window's list state asks of the Tasks use cases while the window draws no task
/// (<see cref="TasksDesktopState.FollowsTaskList"/>), and how it catches up afterwards.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksListFollowingTests : IDisposable
{
    private readonly FiringClock _clock = new();
    private readonly TaskStoreCalls _calls = new();
    private readonly CountedPlan _plan = new();
    private readonly TemporaryDirectory _temp = new("backlog-list-following");
    private readonly WorkspaceSettingsStore _workspace;
    private readonly List<TasksDesktopState> _states = [];

    public TasksListFollowingTests()
    {
        _workspace = new WorkspaceSettingsStore(_temp.Path, _temp.Combine("settings.json"));
        Assert.Null(_workspace.TryUseRoot(_temp.Combine("first")));
    }

    [Fact]
    public async Task A_window_reads_a_moved_workspace_by_default()
    {
        await WriteElsewhereAsync("second", "# In the second folder\n`task` `!ready`\n");
        var state = State();
        await state.InitializeAsync();

        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));

        await TasksTestHost.UntilAsync(state, () => state.Rows.Count == 1);
        Assert.Equal("In the second folder", state.Rows[0].PreviewTitle);
    }

    [Fact]
    public void A_moved_workspace_is_not_read_while_the_list_is_not_followed()
    {
        var state = State();
        state.FollowsTaskList = false;

        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));

        Assert.Equal(0, _calls.Count);
        Assert.Equal(0, _plan.Reads);
    }

    [Fact]
    public async Task The_previous_workspaces_rows_are_gone_once_it_moved_unfollowed()
    {
        var state = State();
        await state.InitializeAsync();
        await WriteAsync(state, "# In the first folder\n`task` `!ready`\n");
        state.FollowsTaskList = false;

        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));

        Assert.Empty(state.Rows);
        Assert.Empty(state.FilteredRows);
        Assert.False(state.HasLoaded);
    }

    [Fact]
    public async Task Turning_the_switch_off_keeps_the_rows()
    {
        var state = State();
        await state.InitializeAsync();
        await WriteAsync(state, "# Still here\n`task` `!ready`\n");

        state.FollowsTaskList = false;

        Assert.Equal("Still here", Assert.Single(state.Rows).PreviewTitle);
        Assert.True(state.HasLoaded);
    }

    [Fact]
    public async Task The_next_load_after_an_unfollowed_move_reads_the_current_workspace()
    {
        await WriteElsewhereAsync("second", "# In the second folder\n`task` `!ready`\n");
        var state = State();
        await state.InitializeAsync();
        state.FollowsTaskList = false;
        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));

        state.FollowsTaskList = true;
        await state.InitializeAsync();

        Assert.Equal("In the second folder", Assert.Single(state.Rows).PreviewTitle);
    }

    [Fact]
    public async Task A_load_still_out_when_the_workspace_moves_unfollowed_leaves_the_list_unloaded()
    {
        await WriteAsync(await LoadedAsync(State()), "# In the first folder\n`task` `!ready`\n");
        var state = State();
        var held = _calls.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = state.InitializeAsync();
        await Polling.WaitUntilAsync(() => Task.FromResult(_calls.ListsHeld == 1));

        state.FollowsTaskList = false;
        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));
        held.SetResult();
        await load;

        Assert.Empty(state.Rows);
        Assert.False(state.HasLoaded);
    }

    [Fact]
    public async Task A_load_still_out_when_a_followed_workspace_moves_ends_on_the_new_one()
    {
        await WriteElsewhereAsync("second", "# In the second folder\n`task` `!ready`\n");
        await WriteAsync(await LoadedAsync(State()), "# In the first folder\n`task` `!ready`\n");
        var state = State();
        var held = _calls.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = state.InitializeAsync();
        await Polling.WaitUntilAsync(() => Task.FromResult(_calls.ListsHeld == 1));

        _calls.HoldLists = null;
        Assert.Null(_workspace.TryUseRoot(_temp.Combine("second")));
        held.SetResult();
        await load;

        Assert.Equal("In the second folder", Assert.Single(state.Rows).PreviewTitle);
        Assert.True(state.HasLoaded);
    }

    [Fact]
    public async Task A_reload_asked_for_unfollowed_reads_nothing()
    {
        var state = State();
        await state.InitializeAsync();
        state.FollowsTaskList = false;
        var before = _calls.Count;

        await state.ReloadFromStoreAsync();

        Assert.Equal(before, _calls.Count);
    }

    [Fact]
    public async Task A_reload_after_following_again_shows_what_was_written_meanwhile()
    {
        var state = State();
        await state.InitializeAsync();
        state.FollowsTaskList = false;
        await WriteAsync(await LoadedAsync(State()), "# Written meanwhile\n`task` `!ready`\n");

        state.FollowsTaskList = true;
        await state.ReloadFromStoreAsync();

        Assert.Equal("Written meanwhile", Assert.Single(state.Rows).PreviewTitle);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void A_changed_plan_is_read_only_by_a_window_that_follows_the_list(bool follows, int reads)
    {
        var state = State();
        state.FollowsTaskList = follows;

        _plan.Raise();

        Assert.Equal(reads, _plan.Reads);
    }

    [Fact]
    public async Task A_save_still_waiting_when_the_list_is_no_longer_followed_lands()
    {
        var state = State();
        await state.InitializeAsync();
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, "# Typed just before\n`task` `!draft`\n");

        state.FollowsTaskList = false;
        _clock.Advance(TimeSpan.FromMilliseconds(750));

        await TasksTestHost.UntilAsync(state, () => row.Id is not null);
        Assert.Equal("Typed just before", Assert.Single((await LoadedAsync(State())).Rows).PreviewTitle);
    }

    [Fact]
    public async Task A_save_that_spawns_a_next_occurrence_unfollowed_does_not_read_the_list_again()
    {
        var state = State();
        await state.InitializeAsync();
        var row = await WriteAsync(state, "# Weekly review\n`task` `!in-progress` `due:2026-08-21` `repeat:weekly`\n");

        state.FollowsTaskList = false;
        await state.ToggleCompletedAsync(row, new DateOnly(2026, 8, 21));
        Assert.Single(state.Rows);

        state.FollowsTaskList = true;
        await state.ReloadFromStoreAsync();
        Assert.Equal(2, state.Rows.Count);
    }

    public void Dispose()
    {
        foreach (var state in _states) state.Dispose();

        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    private TasksDesktopState State()
    {
        var gitHub = new GitHubIntegration(new GitHubSettingsStore(_temp.Combine("github.json")), new StubGitHubClient(), new StubProbe());
        var state = TasksTestHost.StateFor(_workspace, gitHub, roadmapTags: _plan, clock: _clock, storeCalls: _calls);
        _states.Add(state);
        return state;
    }

    private static async Task<TasksDesktopState> LoadedAsync(TasksDesktopState state)
    {
        await state.InitializeAsync();
        return state;
    }

    private static async Task<EntryRow> WriteAsync(TasksDesktopState state, string text)
    {
        state.NewRow();
        var row = state.Rows[^1];
        state.OnRawTextInput(row, text);
        await state.EndEditAsync(row);
        return row;
    }

    /// <summary>Leaves one entry in another workspace folder, and this one where it was.</summary>
    private async Task WriteElsewhereAsync(string folder, string text)
    {
        var here = _workspace.RootDirectory;
        Assert.Null(_workspace.TryUseRoot(_temp.Combine(folder)));
        var writer = await LoadedAsync(State());
        await WriteAsync(writer, text);
        writer.Dispose();
        Assert.Null(_workspace.TryUseRoot(here));
    }

    /// <summary>A plan with no tags that counts how often they are read.</summary>
    private sealed class CountedPlan : IRoadmapTagSource
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public event Action? Changed;

        public Task<IReadOnlyList<string>> TagsInUseAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _reads);
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public void Raise() => Changed?.Invoke();
    }
}
