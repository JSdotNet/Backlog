using System.Globalization;

using Backlog.Infrastructure.GitHub;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Services;
using Backlog.Mobile.UI.Tasks;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.Modules.Work.Adapters.Sync;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A phone and a desktop sharing My Day through the task feed
/// (.devbook/domain/work/requirements.task.md, My Day). The phone is its real task
/// view, task edits — the one service its Today, task page and Focus screens call —
/// outbox and sync client over its own SQLite file; the desktop is its own backlog
/// with the real merge and session, and the Tasks list over that backlog. The two
/// exchange through one replica that keeps what the deployed one keeps.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class MyDayPhoneAndDesktopTests : IDisposable
{
    private static readonly Guid Owner = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    private readonly TemporaryDirectory _temp = new("my-day-phone-desktop");
    private readonly FakeTaskReplica _replica = new();
    private readonly List<IDisposable> _devices = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static string Token(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        foreach (var device in _devices) device.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>Requirement "A tick on the phone is the desktop's tick".</summary>
    [Fact]
    public async Task Ticking_a_task_off()
    {
        // Given an untimed task in Today's open list on the phone
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync($"# Reply to Kim\n`task` `!ready` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Reply to Kim");
        Assert.Contains(task.Id, phone.Plan().Open.Select(row => row.Id));

        // When the reader ticks it off on the phone and the desktop syncs
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the phone shows it under Done today and the desktop shows it ticked off
        // under Completed
        Assert.Equal([task.Id], phone.Plan().Done.Select(row => row.Id));
        Assert.DoesNotContain(task.Id, phone.Plan().Open.Select(row => row.Id));
        using var list = await desktop.OpenListAsync();
        var row = Row(list, "Reply to Kim");
        Assert.True(row.IsPreviewCompleted);
        Assert.Equal(Today, row.PreviewCompletedOn);
    }

    /// <summary>Requirement "A tick on the phone is the desktop's tick".</summary>
    [Fact]
    public async Task Unticking_a_task()
    {
        // Given a task the reader ticked off on the phone today
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync($"# Reply to Kim\n`task` `!ready` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Reply to Kim");
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();
        phone.Clock.Advance(TimeSpan.FromMinutes(1));

        // When the reader unticks it and the desktop syncs
        await phone.Edits.MarkUndoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the phone shows it in Today's open list again, and the desktop shows it
        // unticked, in the status the tick left
        Assert.Equal([task.Id], phone.Plan().Open.Select(row => row.Id));
        Assert.Empty(phone.Plan().Done);
        using var list = await desktop.OpenListAsync();
        var row = Row(list, "Reply to Kim");
        Assert.False(row.IsPreviewCompleted);
        Assert.Equal(EntryStatus.Done, row.PreviewStatus);
    }

    /// <summary>Requirement "A repeating task ticked on the phone gets one next occurrence".</summary>
    [Fact]
    public async Task Ticking_a_repeating_task_off()
    {
        // Given a weekly My Day task due today
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync($"# Water the plants\n`task` `!ready` `due:{Token(Today)}` `repeat:weekly` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Water the plants");

        // When the phone ticks it off and the desktop syncs
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the desktop shows it ticked off, it holds one occurrence due a week later,
        // and the phone gets it on the next sync
        using var list = await desktop.OpenListAsync();
        Assert.True(list.Rows.Single(row => Id(row) == task.Id).IsPreviewCompleted);
        var next = Assert.Single(list.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id);
        Assert.Equal(Today.AddDays(7), next.PreviewDueOn);
        Assert.False(next.IsPreviewCompleted);

        await desktop.SyncAsync();
        await phone.PullAsync();
        Assert.NotNull(phone.View.Find(Id(next)));
    }

    /// <summary>Requirement "A repeating task ticked on the phone gets one next occurrence".</summary>
    [Fact]
    public async Task Pulling_the_tick_again()
    {
        // Given the desktop has given the phone-ticked repeating task its next occurrence
        var first = Desktop("first");
        var second = Desktop("second");
        var phone = Phone();
        await first.WriteAsync($"# Water the plants\n`task` `!ready` `due:{Token(Today)}` `repeat:weekly` `myday:{Token(Today)}`\n");
        await first.SyncAsync();
        await second.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Water the plants");
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await first.SyncAsync();
        using (var given = await first.OpenListAsync())
        {
            Assert.Single(given.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id);
        }

        // When a second desktop pulls the tick and the first pulls it again
        await second.SyncAsync();
        first.ForgetCursor();
        await first.SyncAsync();

        // Then each desktop still holds one next occurrence, and both hold the same one
        using var firstList = await first.OpenListAsync();
        using var secondList = await second.OpenListAsync();
        var onFirst = Assert.Single(firstList.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id);
        var onSecond = Assert.Single(secondList.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id);
        Assert.Equal(onFirst.TaskId, onSecond.TaskId);
    }

    /// <summary>Requirement "A repeating task ticked on the phone gets one next occurrence".</summary>
    [Fact]
    public async Task Unticking_after_the_next_occurrence_exists()
    {
        // Given the desktop has given the phone-ticked repeating task its next occurrence
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync($"# Water the plants\n`task` `!ready` `due:{Token(Today)}` `repeat:weekly` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Water the plants");
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();
        Guid next;
        using (var given = await desktop.OpenListAsync())
        {
            next = Id(Assert.Single(given.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id));
        }
        phone.Clock.Advance(TimeSpan.FromMinutes(1));

        // When the reader unticks the task on the phone and the desktop syncs
        await phone.Edits.MarkUndoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the desktop shows the task unticked and keeps the next occurrence
        using var list = await desktop.OpenListAsync();
        Assert.False(list.Rows.Single(row => Id(row) == task.Id).IsPreviewCompleted);
        Assert.Equal(next, Id(Assert.Single(list.Rows, row => row.PreviewTitle == "Water the plants" && Id(row) != task.Id)));
    }

    /// <summary>Requirement "A step ticked on the phone ticks the task's sub-item".</summary>
    [Fact]
    public async Task On_the_desktop()
    {
        // Given the reader ticked off two of the task's three steps on the phone
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync(
            $"# Write sync conflict tests\n`task` `!ready` `myday:{Token(Today)}`\n\n"
            + "## List the conflict cases\n`task` `!ready`\n\n## Cover the offline-edit case\n`task` `!ready`\n\n## Run the suite\n`task` `!ready`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Write sync conflict tests");
        var steps = task.Task.SubItems.OrderBy(step => step.Order).ToList();
        Assert.Equal(3, steps.Count);
        await phone.Edits.SetStepDoneAsync(task.Id, steps[0].Id, done: true, Cancellation);
        phone.Clock.Advance(TimeSpan.FromSeconds(10));
        await phone.Edits.SetStepDoneAsync(task.Id, steps[1].Id, done: true, Cancellation);
        await phone.FlushAsync();

        // When the desktop syncs
        await desktop.SyncAsync();

        // Then the desktop shows the task's steps as 2 of 3
        using var list = await desktop.OpenListAsync();
        var row = Row(list, "Write sync conflict tests");
        Assert.Equal((2, 3), (row.CompletedSubItemCount, row.SubItemCount));
    }

    /// <summary>Requirement "Move to tomorrow takes the task out of today's My Day".</summary>
    [Fact]
    public async Task Moving_a_task_from_its_page()
    {
        // Given a My Day task's page on the phone
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync($"# Book the venue\n`task` `!ready` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Book the venue");
        Assert.Contains(task.Id, phone.Plan().Open.Select(row => row.Id));

        // When the reader presses Move to tomorrow and the desktop syncs
        await phone.Edits.MoveToTomorrowAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the phone's Today is without it, the desktop drops it from My Day, and
        // offers Add to My Day on it — the row menu's label for a task not in My Day
        Assert.DoesNotContain(task.Id, phone.Plan().Open.Concat(phone.Plan().Done).Select(row => row.Id));
        using var list = await desktop.OpenListAsync();
        var row = Row(list, "Book the venue");
        Assert.False(list.IsInMyDay(row, Today));
        list.SetMyDayFilter(Today);
        Assert.DoesNotContain(list.FilteredRows, candidate => Id(candidate) == task.Id);
    }

    /// <summary>Requirement "Focus completes the task once its steps are done".</summary>
    [Fact]
    public async Task Completing_the_task()
    {
        // Given Focus offers Complete task on a three-step task — every step ticked off
        var desktop = Desktop("desktop");
        var phone = Phone();
        await desktop.WriteAsync(
            $"# Write sync conflict tests\n`task` `!ready` `myday:{Token(Today)}`\n\n"
            + "## List the conflict cases\n`task` `!ready`\n\n## Cover the offline-edit case\n`task` `!ready`\n\n## Run the suite\n`task` `!ready`\n");
        await desktop.SyncAsync();
        await phone.PullAsync();
        var task = phone.Find("Write sync conflict tests");
        foreach (var step in task.Task.SubItems.OrderBy(step => step.Order).ToList())
        {
            await phone.Edits.SetStepDoneAsync(task.Id, step.Id, done: true, Cancellation);
            phone.Clock.Advance(TimeSpan.FromSeconds(10));
        }
        // Focus offers Complete task in place of Step done once no step is left — the
        // phone's view reads all three steps ticked off
        var ticked = phone.Find("Write sync conflict tests").Task.SubItems ?? [];
        Assert.Equal(3, ticked.Count);
        Assert.All(ticked, step => Assert.Equal("done", step.Status, ignoreCase: true));

        // When the reader presses Complete task and the desktop syncs
        await phone.Edits.MarkDoneAsync(task.Id, Cancellation);
        await phone.FlushAsync();
        await desktop.SyncAsync();

        // Then the phone shows the task under Done today, and the desktop shows it
        // ticked off with its steps at 3 of 3
        Assert.Equal([task.Id], phone.Plan().Done.Select(row => row.Id));
        using var list = await desktop.OpenListAsync();
        var row = Row(list, "Write sync conflict tests");
        Assert.True(row.IsPreviewCompleted);
        Assert.Equal((3, 3), (row.CompletedSubItemCount, row.SubItemCount));
    }

    private static Guid Id(EntryRow row) => Guid.Parse(row.TaskId);

    private static EntryRow Row(TasksDesktopState list, string title) =>
        Assert.Single(list.Rows, row => row.PreviewTitle == title);

    private DesktopDevice Desktop(string name)
    {
        var device = new DesktopDevice(_temp.Combine(name), _replica, Guid.NewGuid());
        _devices.Add(device);
        return device;
    }

    private PhoneDevice Phone()
    {
        var device = new PhoneDevice(_temp.Combine("phone"), _replica);
        _devices.Add(device);
        return device;
    }

    /// <summary>The phone: its task view, outbox and task edits over its own file,
    /// talking to the shared replica as its own device, on a local clock a minute
    /// ahead of the desktop's writes.</summary>
    private sealed class PhoneDevice : IDisposable
    {
        private readonly HttpClient _http;

        public PhoneDevice(string root, FakeTaskReplica replica)
        {
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "backlog-mobile.db");

            Clock = new FakeTimeProvider(DateTimeOffset.UtcNow.AddMinutes(1));
            Clock.SetLocalTimeZone(TimeZoneInfo.Local);

            _http = new HttpClient(replica.For(Guid.NewGuid())) { BaseAddress = new Uri("https://sync.test") };
            var sync = new CloudSyncClient(_http);
            Outbox = new DeviceOutbox(new SqliteDeviceStore(database), [new TaskOutboxKind(sync)], Clock);
            View = new TaskViewProjection(new SqliteTaskViewStore(database), Outbox, sync, Clock);
            Edits = new TaskEdits(View, Outbox);
        }

        public FakeTimeProvider Clock { get; }

        public DeviceOutbox Outbox { get; }

        public TaskViewProjection View { get; }

        public TaskEdits Edits { get; }

        public Task PullAsync() => View.PullAsync(Cancellation);

        public Task FlushAsync() => Outbox.FlushAsync(Cancellation);

        public TaskViewRow Find(string title) => Assert.Single(View.Live(), row => row.Task.Title == title);

        /// <summary>What Today groups: the open list and Done today.</summary>
        public TodayPlan Plan() => TodayPlan.For(View.Day(View.Today), View.Today);

        public void Dispose()
        {
            View.Dispose();
            Outbox.Dispose();
            _http.Dispose();
        }
    }

    /// <summary>One desktop: its own backlog and sync state, with a session over the
    /// shared replica and a Tasks list over the backlog.</summary>
    private sealed class DesktopDevice : IDisposable
    {
        private readonly HttpClient _http;
        private readonly TaskSyncSession _session;
        private readonly WorkspaceSettingsStore _workspace;
        private readonly string _root;
        private readonly string _statePath;

        public DesktopDevice(string root, FakeTaskReplica replica, Guid deviceId)
        {
            _root = root;
            _statePath = Path.Combine(root, "sync", "task-sync-state.json");
            _workspace = new WorkspaceSettingsStore(root, Path.Combine(root, "settings.json"));
            Assert.Null(_workspace.TryUseRoot(Path.Combine(root, "workspace")));

            var tasks = TasksTestHost.RepositoryFor(_workspace);

            _http = new HttpClient(replica.For(deviceId)) { BaseAddress = new Uri("https://sync.test") };
            _session = new TaskSyncSession(
                new TaskSyncClient(_http),
                new TaskFeedMerge(new TaskReplication(tasks)),
                new TaskReplication(tasks),
                new FileTaskSyncStateStore(_statePath),
                new InMemoryDeviceCredentialStore(new DeviceCredential(Owner, deviceId, $"PC {deviceId:N}", "credential")),
                new FakeTimeProvider(DateTimeOffset.UtcNow));
        }

        public async Task WriteAsync(string text)
        {
            var saved = await TasksTestHost.EntriesFor(_workspace).SaveFromTextAsync(null, text, 0, cancellationToken: Cancellation);
            Assert.IsNotType<Failure>(saved.Value);
        }

        public async Task SyncAsync()
        {
            var synced = await _session.SyncAsync(Cancellation);
            Assert.True(synced is not Failure, (synced.Value as Failure)?.Error.Message);
        }

        /// <summary>Forgets where this desktop's feed stopped, so its next pull reads
        /// every document the replica holds again.</summary>
        public void ForgetCursor() => File.Delete(_statePath);

        public async Task<TasksDesktopState> OpenListAsync()
        {
            var gitHub = new GitHubIntegration(
                new GitHubSettingsStore(Path.Combine(_root, "github", "github.json")),
                new TasksPaneHost.FakeGitHubClient(),
                new StubProbe());

            var list = TasksTestHost.StateFor(_workspace, gitHub);
            await list.InitializeAsync();
            return list;
        }

        public void Dispose()
        {
            _http.Dispose();
            TestDatabases.Release(_root);
        }
    }
}
