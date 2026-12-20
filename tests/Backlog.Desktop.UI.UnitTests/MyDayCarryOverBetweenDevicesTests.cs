using System.Globalization;

using Backlog.Mobile.UI.Components.Pages;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Services;
using Backlog.Mobile.UI.Tasks;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Adapters.Sync;

using Bunit;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Clear My Day overnight and a task carried over, on desktops and a phone paired
/// through the task feed (.devbook/domain/work/requirements.task.md, My Day; local ADR
/// 0088 §9).
/// <para>
/// Each desktop is the Tasks pane over its own backlog and its own My Day preferences
/// file, with the real merge and sync session; the phone is its real task view, outbox
/// and sync client over its own SQLite file, its task page rendered where a scenario
/// presses on it, and its Today read through <see cref="TodayPlan"/>, the model the
/// Today screen draws. All of them exchange through one replica double that keeps what
/// the deployed one keeps.
/// </para>
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class MyDayCarryOverBetweenDevicesTests : IDisposable
{
    private static readonly Guid Owner = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    private readonly TemporaryDirectory _temp = new("my-day-carry-over-devices");
    private readonly FakeTaskReplica _replica = new();
    private readonly List<IDisposable> _devices = [];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static string Token(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        foreach (var device in Enumerable.Reverse(_devices)) device.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>Requirement "An unfinished task carries over when My Day is kept".</summary>
    [Fact]
    public async Task Yesterday_s_open_task_on_both_heads()
    {
        // Given Clear My Day overnight is off and a task was picked yesterday
        var desktop = await DesktopAsync();
        var phone = Phone();
        Assert.Null(desktop.Host.MyDay.SetClearsOvernight(false));
        await desktop.Host.WriteEntryAsync($"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today.AddDays(-1))}`\n");
        await desktop.SyncAsync();

        // When the desktop opens Tasks and the phone opens Today
        var pane = desktop.Host.Render();
        await pane.Find("[data-testid='myday-filter-option']").ClickAsync(new());
        var today = await phone.OpenTodayAsync();

        // Then the desktop lists it under the My Day filter, and the phone shows it untimed
        // in Today's open list
        Assert.Equal(["Deploy it"], desktop.Host.State.FilteredRows.Select(row => row.PreviewTitle));
        var open = Assert.Single(today.Open);
        Assert.Equal("Deploy it", open.Task.Title);
        Assert.Null(open.AgendaTimeOn(phone.View.Today));
        Assert.Empty(today.Done);
    }

    /// <summary>Requirement "An unfinished task carries over when My Day is kept".</summary>
    [Fact]
    public async Task The_same_task_with_the_switch_on()
    {
        // Given Clear My Day overnight is on and an open task was picked for yesterday
        var desktop = await DesktopAsync();
        var phone = Phone();
        Assert.Null(desktop.Host.MyDay.SetClearsOvernight(true));
        await desktop.Host.WriteEntryAsync($"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today.AddDays(-1))}`\n");
        await desktop.Host.WriteEntryAsync($"# Provision the box\n`task` `!ready` `@backlog` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();

        // When the desktop opens the Tasks pane and the phone opens Today after its next pull
        var pane = desktop.Host.Render();
        await pane.Find("[data-testid='myday-filter-option']").ClickAsync(new());
        var today = await phone.OpenTodayAsync();

        // Then neither device shows the task in today's My Day
        Assert.Equal(["Provision the box"], desktop.Host.State.FilteredRows.Select(row => row.PreviewTitle));
        Assert.Equal(["Provision the box"], today.Open.Concat(today.Done).Select(row => row.Task.Title));
    }

    /// <summary>Requirement "A carried task ticked off today stays until the day ends".</summary>
    [Fact]
    public async Task Ticked_off_yesterday()
    {
        // Given Clear My Day overnight is off and a task picked for two days ago was ticked
        // off yesterday
        var desktop = await DesktopAsync();
        var phone = Phone();
        Assert.Null(desktop.Host.MyDay.SetClearsOvernight(false));
        await desktop.Host.WriteEntryAsync(
            $"# Book the room\n`task` `!done` `completed:{Token(Today.AddDays(-1))}` `@backlog` `myday:{Token(Today.AddDays(-2))}`\n");
        await desktop.Host.WriteEntryAsync($"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today.AddDays(-2))}`\n");
        await desktop.SyncAsync();

        // When the reader opens Today on the phone or the Tasks pane on the desktop
        var today = await phone.OpenTodayAsync();
        var pane = desktop.Host.Render();
        await pane.Find("[data-testid='myday-filter-option']").ClickAsync(new());

        // Then the task is not in today's My Day
        Assert.Equal(["Deploy it"], today.Open.Concat(today.Done).Select(row => row.Task.Title));
        Assert.Equal(["Deploy it"], desktop.Host.State.FilteredRows.Select(row => row.PreviewTitle));
    }

    /// <summary>Requirement "A task picked for a later day never shows today".</summary>
    [Fact]
    public async Task Moved_to_tomorrow_with_the_switch_off()
    {
        // Given Clear My Day overnight is off and the phone shows the page of an open task
        // in today's My Day
        var desktop = await DesktopAsync();
        var phone = Phone();
        Assert.Null(desktop.Host.MyDay.SetClearsOvernight(false));
        var row = await desktop.Host.WriteEntryAsync($"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today)}`\n");
        await desktop.SyncAsync();
        await phone.View.PullAsync(Cancellation);
        phone.Clock.Advance(TimeSpan.FromMinutes(1));
        var page = phone.Page(Guid.Parse(row.TaskId!));
        page.WaitForAssertion(() => Assert.NotNull(page.Find("[data-testid='task-detail-tomorrow']")));

        // When the reader presses Move to tomorrow and the desktop syncs
        await page.Find("[data-testid='task-detail-tomorrow']").ClickAsync(new());
        await phone.Outbox.FlushAsync(Cancellation);
        await desktop.SyncAsync();

        // Then neither device shows the task in today's My Day until tomorrow
        desktop.Host.State.SetMyDayFilter(Today);
        Assert.Empty(desktop.Host.State.FilteredRows);
        Assert.Empty(phone.View.Day(Today));
        desktop.Host.State.SetMyDayFilter(Today.AddDays(1));
        Assert.Equal(["Deploy it"], desktop.Host.State.FilteredRows.Select(entry => entry.PreviewTitle));
        Assert.Equal(["Deploy it"], phone.View.Day(Today.AddDays(1)).Select(entry => entry.Task.Title));
    }

    /// <summary>Requirement "A carried task shows no agenda time".</summary>
    [Fact]
    public async Task Yesterday_s_block()
    {
        // Given Clear My Day overnight is off, and a task picked yesterday with the block
        // 10:00–11:00
        var desktop = await DesktopAsync();
        var phone = Phone();
        Assert.Null(desktop.Host.MyDay.SetClearsOvernight(false));
        var row = await desktop.Host.WriteEntryAsync(
            $"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today.AddDays(-1))}` `at:10:00` `for:60m`\n");
        await desktop.SyncAsync();

        // When both devices show the task
        var today = await phone.OpenTodayAsync();
        var page = phone.Page(Guid.Parse(row.TaskId!));
        await desktop.Host.OpenAsync(row);
        var pane = desktop.Host.Render();

        // Then the phone lists it untimed without Focus, and the desktop shows no block and
        // no agenda control
        var listed = Assert.Single(today.Open);
        Assert.Null(listed.AgendaTimeOn(phone.View.Today));
        page.WaitForAssertion(() => Assert.NotNull(page.Find("[data-testid='task-detail']")));
        Assert.Empty(page.FindAll("[data-testid='task-detail-time']"));
        Assert.Empty(page.FindAll("[data-testid='task-detail-focus']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-action-agenda']"));
        Assert.Null(pane.Find($"[data-task-id='{row.TaskId}']").QuerySelector(".task-item__detail--agenda"));
        Assert.DoesNotContain("10:00", pane.Find($"[data-task-id='{row.TaskId}']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>Requirement "A change to the switch reaches every paired device".</summary>
    [Fact]
    public async Task Turning_it_off_on_one_desktop()
    {
        // Given two paired desktops and a phone with Clear My Day overnight on
        var first = await DesktopAsync();
        var second = await DesktopAsync();
        var phone = Phone();
        Assert.Null(first.Host.MyDay.SetClearsOvernight(true));
        await first.Host.WriteEntryAsync($"# Deploy it\n`task` `!ready` `@backlog` `myday:{Token(Today.AddDays(-1))}`\n");
        await first.Host.WriteEntryAsync($"# Provision the box\n`task` `!ready` `@backlog` `myday:{Token(Today)}`\n");
        await first.SyncAsync();
        await second.SyncAsync();
        await phone.View.PullAsync(Cancellation);
        Assert.True(second.Host.MyDay.ClearsOvernight);

        // When the reader turns it off on the first desktop and the other devices pull
        Assert.Null(first.Host.MyDay.SetClearsOvernight(false));
        await first.SyncAsync();
        await second.SyncAsync();
        var today = await phone.OpenTodayAsync();

        // Then the second desktop reads it as off and all three devices list the same My Day
        Assert.False(second.Host.MyDay.ClearsOvernight);
        string[] both = ["Deploy it", "Provision the box"];
        first.Host.State.SetMyDayFilter(Today);
        second.Host.State.SetMyDayFilter(Today);
        Assert.Equal(both, first.Host.State.FilteredRows.Select(row => row.PreviewTitle).Order());
        Assert.Equal(both, second.Host.State.FilteredRows.Select(row => row.PreviewTitle).Order());
        Assert.Equal(both, today.Open.Concat(today.Done).Select(row => row.Task.Title).Order());
    }

    /// <summary>Requirement "A change to the switch reaches every paired device". The
    /// desktops stamp their choices on one shared fake clock, so "later" is set rather than
    /// slept for; the later choice syncs first and the earlier one last, so a sync that let
    /// the last arrival win would leave the switch off.</summary>
    [Fact]
    public async Task Two_flips_between_syncs()
    {
        // Given the reader turns the switch off on the first desktop and later turns it on on
        // the second, before either syncs. A desktop that never set the switch reads it as
        // on, so the second had it off from an earlier choice of its own: turning it on is a
        // choice only on a switch that is off.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var first = await DesktopAsync(clock);
        var second = await DesktopAsync(clock);
        var phone = Phone();
        Assert.Null(second.Host.MyDay.SetClearsOvernight(false));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(first.Host.MyDay.SetClearsOvernight(false));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(second.Host.MyDay.SetClearsOvernight(true));

        // When both desktops and the phone sync, the later choice first
        await second.SyncAsync();
        await first.SyncAsync();
        await second.SyncAsync();
        await phone.View.PullAsync(Cancellation);

        // Then every device reads the switch as on, the later choice
        Assert.True(first.Host.MyDay.ClearsOvernight);
        Assert.True(second.Host.MyDay.ClearsOvernight);
        Assert.True(phone.View.ClearsOvernight);
    }

    private async Task<DesktopDevice> DesktopAsync(TimeProvider? myDayClock = null)
    {
        var desktop = await DesktopDevice.CreateAsync(_replica, myDayClock);
        _devices.Add(desktop);
        return desktop;
    }

    private PhoneDevice Phone()
    {
        var phone = new PhoneDevice(_temp.Combine($"phone-{_devices.Count}"), _replica);
        _devices.Add(phone);
        return phone;
    }

    /// <summary>One desktop: the Tasks pane over its own backlog and My Day preferences,
    /// with a sync session over the same folder and preferences.</summary>
    private sealed class DesktopDevice : IDisposable
    {
        private readonly HttpClient _http;
        private readonly TaskSyncSession _session;

        private DesktopDevice(TasksPaneHost host, FakeTaskReplica replica)
        {
            Host = host;
            var deviceId = Guid.NewGuid();
            var settings = new WorkspaceSettingsStore(host.StorageRoot, Path.Combine(host.StorageRoot, "sync-settings.json"));
            var tasks = TasksTestHost.RepositoryFor(settings);

            _http = new HttpClient(replica.For(deviceId)) { BaseAddress = new Uri("https://sync.test") };
            _session = new TaskSyncSession(
                new TaskSyncClient(_http),
                new TaskFeedMerge(new TaskReplication(tasks, myDay: host.MyDay)),
                new TaskReplication(tasks, myDay: host.MyDay),
                new FileTaskSyncStateStore(Path.Combine(host.StorageRoot, "sync", "task-sync-state.json")),
                new InMemoryDeviceCredentialStore(new DeviceCredential(Owner, deviceId, $"PC {deviceId:N}", "credential")),
                TimeProvider.System);
        }

        public TasksPaneHost Host { get; }

        public static async Task<DesktopDevice> CreateAsync(FakeTaskReplica replica, TimeProvider? myDayClock) =>
            new(await TasksPaneHost.CreateAsync(roadmapTags: null, [], myDayClock: myDayClock), replica);

        /// <summary>A sync, and the list reading back what it brought.</summary>
        public async Task SyncAsync()
        {
            var synced = await _session.SyncAsync(Cancellation);
            Assert.True(synced is not Failure, (synced.Value as Failure)?.Error.Message);
            await Host.State.ReloadFromStoreAsync();
        }

        public void Dispose()
        {
            _http.Dispose();
            Host.Dispose();
        }
    }

    /// <summary>The phone: its task view, outbox and sync client over its own file, a
    /// little ahead of the desktops' clock so an edit it makes is the later one.</summary>
    private sealed class PhoneDevice : IDisposable
    {
        private readonly HttpClient _http;
        private readonly List<BunitContext> _pages = [];

        public PhoneDevice(string root, FakeTaskReplica replica)
        {
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "backlog-mobile.db");
            Clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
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

        /// <summary>Today as the Today screen draws it, after a pull.</summary>
        public async Task<TodayPlan> OpenTodayAsync()
        {
            await View.PullAsync(Cancellation);
            return TodayPlan.For(View.Day(View.Today), View.Today);
        }

        /// <summary>The task's own page, rendered over this phone's services.</summary>
        public IRenderedComponent<TaskPage> Page(Guid id)
        {
            var context = new BunitContext();
            context.JSInterop.Mode = JSRuntimeMode.Loose;
            context.Services.AddSingleton(View);
            context.Services.AddSingleton(Edits);
            context.Services.AddSingleton(Outbox);
            _pages.Add(context);
            return context.Render<TaskPage>(parameters => parameters.Add(page => page.Id, id));
        }

        public void Dispose()
        {
            foreach (var page in _pages) page.Dispose();
            View.Dispose();
            Outbox.Dispose();
            _http.Dispose();
        }
    }
}
