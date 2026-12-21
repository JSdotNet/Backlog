using Backlog.Modules.Work.Extensions;
using Backlog.Modules.Work.Sync;
using System.Net;
using System.Text;
using System.Text.Json;

using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Work.FileSystem;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.SharedKernel;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Two paired desktops sharing a roadmap through the task feed (local ADR 0088 §2, §4 and
/// §5).
/// <para>
/// Each device is composed the way a host composes itself — the real Roadmap module,
/// the real plan row in its own <c>backlog.db</c>, the real pace file, the real
/// merge and session — and the two exchange through one replica. The replica is a
/// double at the HTTP edge that keeps what the deployed service keeps: one document
/// per id, a push that is not a later version refused, and a feed in write order. The
/// service's own tests say it does exactly that; what these say is that two desktops
/// built on it end holding the same plan and pace.
/// </para>
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class RoadmapSyncBetweenDevicesTests : IDisposable
{
    private static readonly Guid Owner = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    private readonly TemporaryDirectory _temp = new("roadmap-sync-devices");

    private readonly FakeTaskReplica _replica = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>ADR 0088 §4: A saves a plan and syncs; B syncs and loads
    /// the same items and milestones, and its <c>roadmap_plan.updated_at</c> equals
    /// A's.</summary>
    [Fact]
    public async Task Two_paired_devices_share_a_plan()
    {
        using var a = Device("a");
        using var b = Device("b");

        await a.AddItemAsync("Ship sync");
        await a.Planning(planning => planning.AddMilestoneAsync("1.0", new DateOnly(2026, 10, 31)));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        var pulled = await b.SyncAsync();
        Assert.IsNotType<Failure>(pulled.Value);

        var plan = await b.Planning(planning => planning.GetPlanAsync());
        Assert.Equal("Ship sync", Assert.Single(plan.Items).Title);
        Assert.Equal("1.0", Assert.Single(plan.Milestones).Title);

        var sent = await a.PlanCopyAsync();
        var held = await b.PlanCopyAsync();
        Assert.Equal(sent!.UpdatedAt, held!.UpdatedAt);
        Assert.Equal(sent.Content, held.Content);
    }

    /// <summary>ADR 0088 §2: both save before either syncs; after both
    /// sync, both hold the later plan. The older push is refused — a short accepted
    /// count — and an older copy pulled writes nothing. Scenario "Both devices saved"
    /// of requirement "The newer saved plan replaces the older whole".</summary>
    [Fact]
    public async Task Both_devices_saved()
    {
        // Given two paired devices, each of which saved the plan since they last synced
        using var a = Device("a");
        using var b = Device("b");

        await a.AddItemAsync("Saved first, on A");
        await b.AddItemAsync("Saved later, on B");
        var later = (await b.PlanCopyAsync())!;
        Assert.True(later.UpdatedAt > (await a.PlanCopyAsync())!.UpdatedAt);

        // When the devices sync
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        var refused = await a.PushAsync();
        Assert.Equal(1, refused.Refused);

        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        // Then both hold the plan saved later, without the earlier save's changes
        Assert.Equal(later, await a.PlanCopyAsync());
        Assert.Equal(later, await b.PlanCopyAsync());
        Assert.Equal("Saved later, on B", Assert.Single((await a.Planning(planning => planning.GetPlanAsync())).Items).Title);
        Assert.Equal("Saved later, on B", Assert.Single((await b.Planning(planning => planning.GetPlanAsync())).Items).Title);
    }

    [Fact]
    public async Task An_older_copy_pulled_writes_nothing()
    {
        using var a = Device("a");
        using var b = Device("b");

        await a.AddItemAsync("Saved first, on A");
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        await b.AddItemAsync("Saved later, on B");
        var mine = await b.PlanCopyAsync();

        var pulled = await b.PullAsync();

        Assert.Equal(0, pulled.Applied);
        Assert.Equal(mine, await b.PlanCopyAsync());
    }

    /// <summary>ADR 0088 §5: A changes the typed pace, the source and one
    /// repository's pair and syncs; B then reads the same values and places by the
    /// same paces. A pace change on A and a plan edit on B, made in the same interval,
    /// both survive. Scenario "Pace on one device, plan on the other" of requirement
    /// "The pace syncs apart from the plan".</summary>
    [Fact]
    public async Task Pace_on_one_device_plan_on_the_other()
    {
        // Given two paired devices with sync on, holding one plan
        using var a = Device("a");
        using var b = Device("b");

        await a.AddItemAsync("Moved on B meanwhile");
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        var item = Assert.Single((await b.Planning(planning => planning.GetPlanAsync())).Items);

        // When the person changes the pace on the first device and moves a plan on the
        // second before they sync
        Assert.Null(a.Pace.Set(12m));
        Assert.Null(a.Pace.Choose(PaceSource.LastFourWeeks));
        Assert.Null(a.Pace.Set(3.5m, "backlog"));
        var moved = await b.Planning(planning => planning.RescheduleItemAsync(
            item.Id, new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16)));
        Assert.IsNotType<Failure>(moved.Value);

        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // Then both devices hold the new pace and the moved plan
        Assert.Equal(12m, a.Pace.StoryPointsPerWeek);
        Assert.Equal(12m, b.Pace.StoryPointsPerWeek);
        Assert.Equal(PaceSource.LastFourWeeks, b.Pace.Source);
        Assert.Equal(3.5m, b.Pace.StoryPointsPerWeekFor("backlog"));
        Assert.Equal(
            await a.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync("backlog")),
            await b.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync("backlog")));
        Assert.Equal(
            await a.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync()),
            await b.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync()));

        // And B's move reached A, rather than being lost to A's pace change.
        foreach (var device in new[] { a, b })
        {
            var held = Assert.Single((await device.Planning(planning => planning.GetPlanAsync())).Items);
            Assert.Equal((new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 16)), (held.Start, held.End));
        }
    }

    /// <summary>
    /// ADR 0088 §5, driven the way a person drives it: B edits the plan, and
    /// afterwards — so a plan stamp from A would be the newer one — A types a pace into
    /// its open roadmap. A pace change writes the pace's document and nothing else, so
    /// after both sync B's edit stands on both; and B, whose roadmap is open when the
    /// pace arrives, redraws the bar still sized by its effort exactly as A draws it.
    /// </summary>
    [Fact]
    public async Task A_pace_typed_on_the_roadmap_leaves_a_plan_edit_made_elsewhere_and_redraws_both()
    {
        using var a = Device("a");
        using var b = Device("b");

        // One plan sized by its effort: 14 points gathered by its tag, nobody started.
        await a.EntryAsync("# Ship the sync\n`task` `!ready` `+ship` `effort:14`\n");
        var imported = await a.Planning(planning => planning.ImportPlanItemsAsync(
            [new PlanImportEntryDto("Ship", "ship", RepositoryAliases: ["backlog"])],
            cancellationToken: Cancellation));
        Assert.IsNotType<Failure>(imported.Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        var ship = Assert.Single((await b.Planning(planning => planning.GetPlanAsync())).Items);
        var onB = b.Roadmap();
        // 14 points at the untouched 7 a week: two working weeks.
        onB.WaitForAssertion(() => Assert.Equal(Window(ship.Start, 14, 7m), DrawnWindow(onB, ship.Id)));

        await b.AddItemAsync("Edited on B meanwhile");

        var onA = a.Roadmap();
        onA.WaitForElement("[data-testid='roadmap-pace-manual'] input").Change("14");
        onA.WaitForAssertion(() => Assert.Equal(Window(ship.Start, 14, 14m), DrawnWindow(onA, ship.Id)));

        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // B's edit survived on both: A's pace change sent no plan to win over it.
        Assert.Equal(await b.PlanCopyAsync(), await a.PlanCopyAsync());
        Assert.Contains(
            (await a.Planning(planning => planning.GetPlanAsync())).Items,
            item => item.Title == "Edited on B meanwhile");

        // And B draws what A draws, from the pace alone.
        Assert.Equal(14m, b.Pace.StoryPointsPerWeek);
        onB.WaitForAssertion(() => Assert.Equal(Window(ship.Start, 14, 14m), DrawnWindow(onB, ship.Id)));
        Assert.Equal(ship.End, Assert.Single(
            (await b.Planning(planning => planning.GetPlanAsync())).Items,
            item => item.Id == ship.Id).End);
    }

    /// <summary>
    /// ADR 0096 §10: A edits the working week and syncs; B pulls, its
    /// <c>working-hours.json</c> holds A's week, it draws the same bars as A, and the
    /// working week its dashboard reads outlines the new hours.
    /// </summary>
    [Fact]
    public async Task The_working_week_follows_and_both_devices_draw_the_same_bars()
    {
        using var a = Device("a");
        using var b = Device("b");

        await a.EntryAsync("# Ship the sync\n`task` `!ready` `+ship` `effort:14`\n");
        var imported = await a.Planning(planning => planning.ImportPlanItemsAsync(
            [new PlanImportEntryDto("Ship", "ship", RepositoryAliases: ["backlog"])],
            cancellationToken: Cancellation));
        Assert.IsNotType<Failure>(imported.Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        var ship = Assert.Single((await b.Planning(planning => planning.GetPlanAsync())).Items);
        var onA = a.Roadmap();
        var onB = b.Roadmap();

        // A keeps a pace of its own, so it has a pace document to carry the week: a
        // device that never set one sends nothing (ADRs 0088 §2 and 0096 §10).
        Assert.Null(a.Pace.Set(14m));

        // A works Monday mornings only, 08:00 to 12:00.
        var morning = (Start: new TimeOnly(8, 0), End: new TimeOnly(12, 0));
        Assert.Null(a.Week.SetDay(DayOfWeek.Monday, true, morning.Start, morning.End));
        foreach (var day in new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            Assert.Null(a.Week.SetDay(day, false, morning.Start, morning.End));
        }

        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        Assert.True(WorkingHoursSettingsStore.SameWeek(a.Week.Current, b.Week.Current));
        Assert.True(WorkingHoursSettingsStore.SameWeek(
            a.Week.Current, new WorkingHoursSettingsStore(b.WeekPath).Current));

        // The week the dashboard's grid outlines on B is the new one.
        var dashboardWeek = b.Service<IWorkingHoursSettings>().Current;
        Assert.True(dashboardWeek.Covers(DayOfWeek.Monday, 8));
        Assert.False(dashboardWeek.Covers(DayOfWeek.Monday, 14));
        Assert.False(dashboardWeek.Covers(DayOfWeek.Wednesday, 10));

        // The bar is counted in A's week and at A's pace on both: 14 points at 14 a week
        // is one of A's weeks — a single Monday — which the default week would not draw.
        Assert.Equal(14m, b.Pace.StoryPointsPerWeek);
        var expected = Window(ship.Start, 14, 14m, a.Week.Current);
        Assert.NotEqual(Window(ship.Start, 14, 14m), expected);
        onA.WaitForAssertion(() => Assert.Equal(expected, DrawnWindow(onA, ship.Id)));
        onB.WaitForAssertion(() => Assert.Equal(expected, DrawnWindow(onB, ship.Id)));

        // And A, having pulled nothing newer, still holds its own week at its own stamp.
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.True(WorkingHoursSettingsStore.SameWeek(a.Week.Current, b.Week.Current));
    }

    /// <summary>The window an item sized by its effort draws: its first worked day and
    /// how many calendar days the hours it needs run to, in the default week unless
    /// another is given.</summary>
    private static (DateOnly Start, int Days) Window(DateOnly start, int effort, decimal pace, WorkingHours? week = null)
    {
        var counted = week ?? WorkingHours.Default;
        var from = EffortWindow.FirstWorkedDay(start, counted);
        return (from, EffortWindow.EndFrom(from, effort, pace, counted).DayNumber - from.DayNumber + 1);
    }

    /// <summary>Where a device's chart draws an item: its first day and how many days
    /// its bars cover.</summary>
    private static (DateOnly Start, int Days) DrawnWindow(IRenderedComponent<RoadmapBand> band, Guid itemId)
    {
        var bars = band.FindComponent<RoadmapTimeline>().Instance.Bars
            .Where(bar => RoadmapPlanView.NodeIdOf(bar.Id) == itemId)
            .ToList();
        Assert.NotEmpty(bars);

        var start = bars.Min(bar => bar.Start);
        return (start, bars.Max(bar => bar.End).DayNumber - start.DayNumber + 1);
    }

    /// <summary>ADR 0088 §2, for the plan: B has no plan row, pairs and
    /// syncs. It pushes nothing, and afterwards both hold A's plan. Scenario "Pairing a
    /// new machine" of requirement "A device that never saved a plan sends none".</summary>
    [Fact]
    public async Task Pairing_a_new_machine()
    {
        // Given a device holding a plan
        using var a = Device("a");
        await a.AddItemAsync("A's plan");
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        var aPlan = await a.PlanCopyAsync();

        // And a newly paired device that has never saved one
        using var b = Device("b");
        Assert.Null(await b.PlanCopyAsync());

        // When the devices sync
        var synced = Assert.IsType<Ok<TaskSyncSummary>>((await b.SyncAsync()).Value).Value;
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // Then both show the first device's plan
        Assert.Equal(0, synced.Pushed);
        Assert.Equal(0, _replica.PushesFrom(b.DeviceId));
        Assert.Equal(aPlan, await a.PlanCopyAsync());
        Assert.Equal(aPlan, await b.PlanCopyAsync());
        Assert.Equal("A's plan", Assert.Single((await a.Planning(planning => planning.GetPlanAsync())).Items).Title);
        Assert.Equal("A's plan", Assert.Single((await b.Planning(planning => planning.GetPlanAsync())).Items).Title);
    }

    /// <summary>ADR 0088 §2, for the pace: B never set one, pairs and syncs,
    /// and both then place plans at A's pace rather than B's untouched seven a week.
    /// Scenario "Pairing a device with no pace" of requirement "A device that never set
    /// a pace sends none".</summary>
    [Fact]
    public async Task Pairing_a_device_with_no_pace()
    {
        // Given a device placing plans at 12 points a week
        using var a = Device("a");
        Assert.Null(a.Pace.Set(12m));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // And a newly paired device on which no pace was set
        using var b = Device("b");
        Assert.Equal(PlanningVelocitySettingsStore.Default, await b.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync()));

        // When the devices sync
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // Then both place plans at 12 points a week
        Assert.Equal(12m, await a.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync()));
        Assert.Equal(12m, await b.Velocity(velocity => velocity.GetStoryPointsPerWeekAsync()));
    }

    /// <summary>
    /// ADR 0096 §9 over sync: a date blocked by a press on the first device's day head
    /// travels inside its working week, and the second device counts no hours on it.
    /// Scenario "A blocked day reaches the other device" of requirement "Day overrides
    /// travel inside the working week".
    /// </summary>
    [Fact]
    public async Task A_blocked_day_reaches_the_other_device()
    {
        // Given two paired devices with sync on, holding one plan — the first keeping a
        // pace of its own, so it has a pace document to carry its week: a device that
        // never set one sends none (requirement "A device that never set a pace sends none")
        using var a = Device("a");
        using var b = Device("b");
        await a.AddItemAsync("Ship sync");
        Assert.Null(a.Pace.Set(9m));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        Assert.Equal(TimeSpan.FromHours(8.5), b.Week.Current.WorkedOn(Friday9October));

        // When the person blocks Friday 9 October on the first device
        await BlockFridayOnTheDayHeadAndSync(a, b);

        // Then the second device counts no hours on Friday 9 October
        AssertNoHoursOnFriday(b);
    }

    /// <summary>
    /// Scenario "A blocked day reaches a device that never saved a pace" of requirement
    /// "Day overrides travel inside the working week": the paired device has never saved
    /// a pace, nor pulled one, so it holds no pace document at all when the first
    /// device's week, block included, arrives.
    /// </summary>
    [Fact]
    public async Task A_blocked_day_reaches_a_device_that_never_saved_a_pace()
    {
        // Given the first device keeps a pace of its own and a paired device has never
        // saved or pulled one
        using var a = Device("a");
        using var b = Device("b");
        await a.AddItemAsync("Ship sync");
        Assert.Null(a.Pace.Set(9m));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.False(File.Exists(b.Pace.SettingsPath));
        Assert.Equal(TimeSpan.FromHours(8.5), b.Week.Current.WorkedOn(Friday9October));

        // When the person blocks Friday 9 October on the first device and the devices sync
        await BlockFridayOnTheDayHeadAndSync(a, b);

        // Then the paired device counts no hours on Friday 9 October
        AssertNoHoursOnFriday(b);
    }

    private static async Task BlockFridayOnTheDayHeadAndSync(DesktopDevice blocking, DesktopDevice receiving)
    {
        var roadmap = blocking.Roadmap(Monday12October);
        roadmap.Find($"[data-testid='roadmap-timeline-day-{Friday9October:yyyy-MM-dd}']").Click();
        roadmap.WaitForAssertion(() => Assert.False(blocking.Week.Current.IsWorked(Friday9October)));

        Assert.IsNotType<Failure>((await blocking.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await receiving.SyncAsync()).Value);
    }

    private static void AssertNoHoursOnFriday(DesktopDevice device)
    {
        Assert.Equal(TimeSpan.Zero, device.Week.Current.WorkedOn(Friday9October));
        Assert.Equal(0d, device.Roadmap(Monday12October).FindComponent<RoadmapTimeline>().Instance.PlannedHoursOn!(Friday9October));
    }

    /// <summary>
    /// ADR 0096 §9 over sync: the overrides ride under the week's own stamp, so the newer
    /// change to the week wins with its overrides — here without the first device's
    /// block. Scenario "A newer change to the week wins with its overrides" of
    /// requirement "Day overrides travel inside the working week".
    /// </summary>
    [Fact]
    public async Task A_newer_change_to_the_week_wins_with_its_overrides()
    {
        // Given the first device blocked Friday 9 October and the second device has not
        // pulled it — both keeping a pace of their own, so each has a pace document to
        // carry its week in
        using var a = Device("a");
        using var b = Device("b");
        Assert.Null(a.Pace.Set(9m));
        Assert.Null(b.Pace.Set(9m));
        Assert.Null(a.Pace.ToggleWorkedDay(Friday9October));
        Assert.False(a.Week.Current.IsWorked(Friday9October));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // When the person changes Monday's hours on the second device and the devices sync
        Assert.Null(b.Week.SetDay(DayOfWeek.Monday, true, new TimeOnly(8, 0), new TimeOnly(12, 0)));
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);

        // Then both devices hold the second device's working week
        Assert.True(WorkingHoursSettingsStore.SameWeek(a.Week.Current, b.Week.Current));
        Assert.Equal(TimeSpan.FromHours(4), a.Week.Current.WorkedOn(new DateOnly(2026, 10, 5)));

        // And Friday 9 October is worked
        Assert.True(a.Week.Current.IsWorked(Friday9October));
        Assert.True(b.Week.Current.IsWorked(Friday9October));
    }

    /// <summary>
    /// A pace document written before day overrides existed carries a working week with
    /// no <c>overrides</c> list. Pulled onto a device that had blocked a date, it reads
    /// as a week with no overrides: the roadmap counts every date by its weekday's
    /// pattern. Scenario "A pace saved before overrides existed" of requirement "A
    /// working week without overrides has none".
    /// </summary>
    [Fact]
    public async Task A_pace_saved_before_overrides_existed()
    {
        // Given a pace document whose working week has no overrides list — Monday
        // 08:00 to 12:00, Tuesday to Friday 09:00 to 17:30 — the newest the devices hold
        using var b = Device("b");
        await b.AddItemAsync("Ship sync");
        Assert.Null(b.Pace.ToggleWorkedDay(Friday9October));
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        var legacyRoot = _temp.Combine("legacy");
        Directory.CreateDirectory(Path.Combine(legacyRoot, "velocity"));
        File.WriteAllText(Path.Combine(legacyRoot, "velocity", "planning-velocity.json"), $$"""
            {
              "updatedAt": "{{DateTimeOffset.UtcNow.AddDays(1):O}}",
              "storyPointsPerWeek": 7,
              "source": "Manual",
              "workingWeek": {
                "days": [
                  { "day": "Monday", "working": true, "start": "08:00", "end": "12:00" },
                  { "day": "Tuesday", "working": true, "start": "09:00", "end": "17:30" },
                  { "day": "Wednesday", "working": true, "start": "09:00", "end": "17:30" },
                  { "day": "Thursday", "working": true, "start": "09:00", "end": "17:30" },
                  { "day": "Friday", "working": true, "start": "09:00", "end": "17:30" },
                  { "day": "Saturday", "working": false, "start": "09:00", "end": "17:30" },
                  { "day": "Sunday", "working": false, "start": "09:00", "end": "17:30" }
                ]
              }
            }
            """);
        using (var legacy = new DesktopDevice(legacyRoot, _replica, Guid.NewGuid()))
        {
            Assert.IsNotType<Failure>((await legacy.SyncAsync()).Value);
        }

        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        // When the roadmap opens
        var roadmap = b.Roadmap(new DateOnly(2026, 10, 3));

        // Then every date counts the hours its weekday's pattern gives it
        var planned = roadmap.FindComponent<RoadmapTimeline>().Instance.PlannedHoursOn!;
        Assert.Equal(
            [4d, 8.5d, 8.5d, 8.5d, 8.5d, 0d, 0d],
            Enumerable.Range(0, 7).Select(offset => planned(new DateOnly(2026, 10, 5).AddDays(offset))).ToArray());
    }

    /// <summary>
    /// ADR 0096 §11: the Hours switch is kept in the device's own shell file and never
    /// travels. Scenario "The choice stays on the device" of requirement "The Hours
    /// switch shows or hides the hours line".
    /// </summary>
    [Fact]
    public async Task The_choice_stays_on_the_device()
    {
        // Given two paired devices with sync on
        var a = Device("a");
        using var b = Device("b");
        try
        {
            await a.AddItemAsync("Ship sync");
            Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
            Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

            // And the person turned the Hours switch off on the first
            var onA = a.Roadmap(Monday12October);
            HoursSwitch(onA).Click();
            onA.WaitForAssertion(() => Assert.Equal("false", HoursSwitch(onA).GetAttribute("aria-checked")));
            Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
            Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

            // When the person restarts the first and opens the roadmap on the second
            var restarted = Restart(a);
            a = restarted;
            var restartedRoadmap = a.Roadmap(Monday12October);
            var onB = b.Roadmap(Monday12October);

            // Then the first device's switch is still off and the second's is on
            Assert.Equal("false", HoursSwitch(restartedRoadmap).GetAttribute("aria-checked"));
            Assert.Equal("true", HoursSwitch(onB).GetAttribute("aria-checked"));
        }
        finally
        {
            a.Dispose();
        }
    }

    /// <summary>
    /// ADR 0096 §9: days off added as a range in the first device's dialog are the same
    /// overrides a head press writes, so they travel in its working week and the second
    /// device's dialog lists them. Scenario "A range reaches the other device" of
    /// requirement "The dialog writes the overrides a head press writes".
    /// </summary>
    [Fact]
    public async Task A_range_reaches_the_other_device()
    {
        // Given two paired devices with sync on — the first keeping a pace of its own,
        // so it has a pace document to carry its week
        using var a = Device("a");
        using var b = Device("b");
        await a.AddItemAsync("Ship sync");
        Assert.Null(a.Pace.Set(9m));
        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        // When the person adds days off from Monday 12 October to Sunday 25 October on
        // the first device
        var onA = a.Roadmap(Saturday3October);
        onA.Find("[data-testid='roadmap-band-days-off']").Click();
        onA.WaitForElement("[data-testid='roadmap-days-off']");
        CalendarDay(onA, Monday12October).Click(new MouseEventArgs());
        CalendarDay(onA, new DateOnly(2026, 10, 25)).Click(new MouseEventArgs { ShiftKey = true });
        onA.WaitForAssertion(() => Assert.Equal(10, a.Week.Current.Overrides.Count));

        Assert.IsNotType<Failure>((await a.SyncAsync()).Value);
        Assert.IsNotType<Failure>((await b.SyncAsync()).Value);

        // Then the second device's Days off dialog lists the same ten blocked dates
        var onB = b.Roadmap(Saturday3October);
        onB.Find("[data-testid='roadmap-band-days-off']").Click();
        onB.WaitForElement("[data-testid='roadmap-days-off']");
        var weekdays = Enumerable.Range(0, 14)
            .Select(offset => Monday12October.AddDays(offset))
            .Where(date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Select(date => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .ToList();
        onB.WaitForAssertion(() => Assert.Equal(
            weekdays,
            [.. onB.FindAll(".roadmap-days-off__entry time").Select(time => time.GetAttribute("datetime") ?? string.Empty)]));
        Assert.All(onB.FindAll(".roadmap-days-off__kind"), kind => Assert.Equal("Blocked", kind.TextContent.Trim()));
    }

    private static readonly DateOnly Saturday3October = new(2026, 10, 3);
    private static readonly DateOnly Friday9October = new(2026, 10, 9);
    private static readonly DateOnly Monday12October = new(2026, 10, 12);

    /// <summary>The Hours switch on the roadmap's toolbar.</summary>
    private static AngleSharp.Dom.IElement HoursSwitch(IRenderedComponent<RoadmapBand> band) =>
        band.Find("[data-testid='roadmap-band-hours'] button[role='switch']");

    /// <summary>The Days off dialog's calendar button for <paramref name="date"/>,
    /// paging to its month.</summary>
    private static AngleSharp.Dom.IElement CalendarDay(IRenderedComponent<RoadmapBand> band, DateOnly date)
    {
        const string prefix = "roadmap-days-off-calendar-";

        for (var page = 0; page < 36; page++)
        {
            if (band.FindAll($"[data-testid='{prefix}{date:yyyy-MM-dd}']").FirstOrDefault() is { } day) return day;

            var shown = DateOnly.ParseExact(
                band.Find($"[data-testid^='{prefix}2']").GetAttribute("data-testid")![prefix.Length..],
                "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture);
            band.Find($"[data-testid='{prefix}{(date < shown ? "previous" : "next")}']").Click();
        }

        throw new InvalidOperationException($"The calendar never showed {date:yyyy-MM-dd}.");
    }

    private DesktopDevice Device(string name) =>
        new(_temp.Combine(name), _replica, Guid.NewGuid());

    /// <summary>The same device composed again over its own root, as after a restart
    /// of the app: the one given is disposed first.</summary>
    private DesktopDevice Restart(DesktopDevice device)
    {
        device.Dispose();
        return new DesktopDevice(device.Root, _replica, device.DeviceId);
    }

    /// <summary>
    /// One desktop: its own storage root, pace file and sync state, composed through
    /// the same registrations the hosts call, with a session over the shared replica.
    /// </summary>
    private sealed class DesktopDevice : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly HttpClient _http;
        private readonly TaskSyncSession _session;

        public DesktopDevice(string root, FakeTaskReplica replica, Guid deviceId)
        {
            DeviceId = deviceId;
            Root = root;

            var workspace = new WorkspaceSettingsStore(root, Path.Combine(root, "settings.json"));
            WeekPath = Path.Combine(root, "velocity", "working-hours.json");
            Week = new WorkingHoursSettingsStore(WeekPath);
            Pace = new PlanningVelocitySettingsStore(Path.Combine(root, "velocity", "planning-velocity.json"), time: null, Week);

            var services = new ServiceCollection();
            services.AddSingleton(workspace);
            services.AddSingleton<ITaskRepository>(_ => new RootedSqliteTaskRepository(() => workspace.RootDirectory));
            services.AddSingleton<ITaskReads>(_ => new SqliteTaskReads(() => workspace.RootDirectory));
            services.AddSingleton(_ => new RootedSqliteRoadmapPlanRepository(() => workspace.RootDirectory));
            services.AddSingleton<IRoadmapPlanRepository>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());
            services.AddSingleton<IRoadmapReplicaStore>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());
            services.AddSingleton<IPlanReads>(_ => new SqlitePlanReads(() => workspace.RootDirectory));
            // Both devices configure the one repository the shared plan is filed under:
            // each draws it in that repository's band rather than under no repository.
            var repositories = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
            var (configured, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
            Assert.Empty(errors);
            Assert.IsType<Ok>(repositories.SetRepositories(configured).Value);
            services.AddSingleton(repositories);
            services.AddSingleton(Pace);
            services.AddSingleton(Week);
            services.AddSingleton<IWorkingHoursSettings>(Week);
            // The device's own shell file, where the roadmap keeps how it is looked at
            // (the Hours switch), as the desktop host composes it.
            services.AddSingleton(new ShellNavigationStore(Path.Combine(root, "shell", "shell-navigation.json")));
            services.AddTasksAdapters();
            services.AddTasksModule();
            services.AddRoadmapModule();
            services.AddWorkJoins();
            services.AddWorkAdapters();

            _provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });

            var tasks = _provider.GetRequiredService<ITaskRepository>();
            var roadmap = _provider.GetRequiredService<IRoadmapReplication>();

            _http = new HttpClient(replica.For(deviceId)) { BaseAddress = new Uri("https://sync.test") };
            _session = new TaskSyncSession(
                new TaskSyncClient(_http),
                new TaskFeedMerge(new TaskReplication(tasks, roadmap: roadmap)),
                new TaskReplication(tasks, roadmap: roadmap),
                new FileTaskSyncStateStore(Path.Combine(root, "sync", "task-sync-state.json")),
                new InMemoryDeviceCredentialStore(new DeviceCredential(Owner, deviceId, $"PC {deviceId:N}", "credential")),
                new FakeTimeProvider(DateTimeOffset.UtcNow));
        }

        public Guid DeviceId { get; }

        public string Root { get; }

        public PlanningVelocitySettingsStore Pace { get; }

        /// <summary>The device's working week, carried with the pace.</summary>
        public WorkingHoursSettingsStore Week { get; }

        public string WeekPath { get; }

        public T Service<T>() where T : notnull => _provider.GetRequiredService<T>();

        public async Task<T> Planning<T>(Func<PlanCalls, Task<T>> use)
        {
            using var scope = _provider.CreateScope();
            return await use(new PlanCalls(scope.ServiceProvider));
        }

        public async Task<T> Velocity<T>(Func<IPlanningVelocity, Task<T>> use)
        {
            using var scope = _provider.CreateScope();
            return await use(scope.ServiceProvider.GetRequiredService<IPlanningVelocity>());
        }

        /// <summary>
        /// The roadmap open on this device: the real band, resolving what it injects
        /// from this device's own composition, so what it draws is what this device
        /// holds and what it writes is written here. Disposed with the device.
        /// </summary>
        public IRenderedComponent<RoadmapBand> Roadmap(DateOnly? today = null)
        {
            var scope = _provider.CreateScope();
            var ui = new BunitContext();
            ui.JSInterop.Mode = JSRuntimeMode.Loose;
            ui.Services.AddFallbackServiceProvider(scope.ServiceProvider);
            // The band gathers the plan's handlers from the IServiceProvider it is handed, which
            // in a test context is the context's own container and not its fallback: so they are
            // handed over from the device's scope, as the device's host would resolve them.
            new PlanCalls(scope.ServiceProvider).AddTo(ui.Services);
            _open.Add(ui);
            _open.Add(scope);

            var band = ui.Render<RoadmapBand>(parameters => parameters.Add(view => view.Today, today));
            band.WaitForElement("[data-testid='roadmap-timeline']");
            return band;
        }

        private readonly List<IDisposable> _open = [];

        public async Task EntryAsync(string text)
        {
            using var scope = _provider.CreateScope();
            var saved = await new ModuleTasks(scope.ServiceProvider)
                .SaveFromTextAsync(null, text, 0, cancellationToken: Cancellation);
            Assert.IsNotType<Failure>(saved.Value);
        }

        public async Task AddItemAsync(string title)
        {
            var added = await Planning(planning => planning.AddItemAsync(
                title, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 9)));
            Assert.IsNotType<Failure>(added.Value);
        }

        public Task<RoadmapReplicaCopyDto?> PlanCopyAsync() =>
            _provider.GetRequiredService<IRoadmapReplication>().ReadAsync(RoadmapReplicaDocument.Plan, Cancellation);

        public Task<Result<TaskSyncSummary>> SyncAsync() => _session.SyncAsync(Cancellation);

        public async Task<TaskSyncSummary> PushAsync()
        {
            return Assert.IsType<Ok<TaskSyncSummary>>((await _session.PushAsync(Cancellation)).Value).Value;
        }

        public async Task<TaskSyncSummary> PullAsync()
        {
            return Assert.IsType<Ok<TaskSyncSummary>>((await _session.PullAsync(Cancellation)).Value).Value;
        }

        public void Dispose()
        {
            // The open roadmaps first: each holds a scope of the provider below.
            foreach (var open in Enumerable.Reverse(_open)) open.Dispose();
            _http.Dispose();
            _provider.Dispose();
        }
    }
}
