using System.Globalization;

using Backlog.Modules.Work.UI.Roadmap;
using Backlog.SharedKernel;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The Days off dialog through the band (local ADR 0019, §4; requirements "Setting days
/// off in a list"): a Days off button on the toolbar opens it; it lists every date set off
/// the pattern, the ones to come first; a calendar flips a date with a press and takes a
/// run of days off with a Shift press, and the list removes an entry; every change is
/// written through the same port as a head press, at once, and the bars move while the
/// dialog stays open.
/// </summary>
public sealed class RoadmapDaysOffDialogTests : RoadmapBandHarness
{
    private static readonly DateOnly Monday12October = new(2026, 10, 12);
    private static readonly DateOnly Sunday18October = new(2026, 10, 18);
    private static readonly DateOnly Saturday17October = new(2026, 10, 17);
    private static readonly DateOnly Friday9October = new(2026, 10, 9);
    private static readonly DateOnly Saturday10October = new(2026, 10, 10);
    private static readonly DateOnly Sunday25October = new(2026, 10, 25);
    private static readonly DateOnly Monday5October = new(2026, 10, 5);
    private static readonly DateOnly Saturday3October = new(2026, 10, 3);
    private static readonly DateOnly Friday25September = new(2026, 9, 25);

    /// <summary>Requirement "The Days off button opens the dialog": with nothing set it
    /// says every date follows the pattern.</summary>
    [Fact]
    public async Task Opening_the_dialog()
    {
        // Given the roadmap is open
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Assert.Empty(band.FindAll("[data-testid='roadmap-days-off']"));

        // When the person presses Days off on the toolbar
        band.Find("[data-testid='roadmap-band-days-off']").Click();

        // Then the Days off dialog opens
        band.WaitForElement("[data-testid='roadmap-days-off']");
        Assert.Equal("Days off", band.Find("[data-testid='roadmap-days-off'] .modal__title").TextContent.Trim());
        Assert.NotNull(band.Find("[data-testid='roadmap-days-off-none']"));
    }

    /// <summary>ADR 0019 Verification 35, through the calendar: Mon 12 pressed and Sun 18
    /// pressed with Shift blocks Monday to Friday and none of the weekend, and the dialog
    /// lists them.</summary>
    [Fact]
    public async Task A_shift_press_blocks_the_worked_dates_of_the_run()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        Press(band, Monday12October);
        Press(band, Sunday18October, shift: true);

        Assert.Equal(
            [.. Enumerable.Range(0, 5).Select(offset => new DayOverride(Monday12October.AddDays(offset), false))],
            PaceFile.WorkingWeek.Overrides);
        band.WaitForAssertion(() => Assert.Equal(
            ["2026-10-12", "2026-10-13", "2026-10-14", "2026-10-15", "2026-10-16"],
            ListedDates(band)));
        Assert.All(band.FindAll(".roadmap-days-off__kind"), kind => Assert.Equal("Blocked", kind.TextContent.Trim()));
        Assert.Equal("true", Day(band, Sunday18October).GetAttribute("aria-pressed"));
    }

    /// <summary>Requirement "A range of days off blocks only the worked dates": two
    /// weeks off block their ten weekdays, leave the weekends alone, and leave both
    /// weeks no hours.</summary>
    [Fact]
    public async Task Two_weeks_off()
    {
        // Given no day overrides
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");
        Assert.Empty(PaceFile.WorkingWeek.Overrides);

        // When the person adds days off from Monday 12 October to Sunday 25 October
        Press(band, Monday12October);
        Press(band, Sunday25October, shift: true);

        // Then the ten weekdays from 12 to 23 October are blocked
        // And the four weekend dates carry no override
        // And weeks 42 and 43 count no hours
        var weekdays = Enumerable.Range(0, 14)
            .Select(offset => Monday12October.AddDays(offset))
            .Where(date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .ToList();
        Assert.Equal(10, weekdays.Count);
        Assert.Equal([.. weekdays.Select(date => new DayOverride(date, false))], PaceFile.WorkingWeek.Overrides);
        Assert.All(
            new[] { Saturday17October, Sunday18October, Saturday17October.AddDays(7), Sunday25October },
            date => Assert.Null(PaceFile.WorkingWeek.OverrideOn(date)));
        Assert.Equal(TimeSpan.Zero, HoursOfWeek(Monday12October));
        Assert.Equal(TimeSpan.Zero, HoursOfWeek(Monday12October.AddDays(7)));
    }

    /// <summary>Requirement "A range of days off blocks only the worked dates": a run over
    /// a date already blocked lists that date once, as blocked.</summary>
    [Fact]
    public async Task A_range_over_a_date_already_blocked()
    {
        // Given the person blocked Wednesday 14 October
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        Assert.Null(PaceFile.ToggleWorkedDay(Monday12October.AddDays(2)));
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        // When the person adds days off from Monday 12 October to Friday 16 October
        Press(band, Monday12October);
        Press(band, Monday12October.AddDays(4), shift: true);

        // Then the dialog lists the five dates from 12 to 16 October as blocked, each once
        band.WaitForAssertion(() => Assert.Equal(
            ["2026-10-12", "2026-10-13", "2026-10-14", "2026-10-15", "2026-10-16"],
            ListedDates(band)));
        Assert.All(band.FindAll(".roadmap-days-off__kind"), kind => Assert.Equal("Blocked", kind.TextContent.Trim()));
    }

    /// <summary>Scenario "A range over an unblocked Saturday": a worked Saturday inside
    /// a Shift run loses its override, so it reads its pattern — a day off — again.</summary>
    [Fact]
    public async Task A_range_over_an_unblocked_Saturday()
    {
        // Given the person unblocked Saturday 17 October
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        Assert.Null(PaceFile.ToggleWorkedDay(Saturday17October));
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");
        Assert.Equal(["2026-10-17"], ListedDates(band));

        // When the person adds days off from Monday 12 October to Sunday 18 October
        Press(band, Monday12October);
        Press(band, Sunday18October, shift: true);

        // Then Saturday 17 October carries no override and counts no hours
        Assert.Null(PaceFile.WorkingWeek.OverrideOn(Saturday17October));
        Assert.Equal(TimeSpan.Zero, PaceFile.WorkingWeek.WorkedOn(Saturday17October));
        band.WaitForAssertion(() => Assert.DoesNotContain("2026-10-17", ListedDates(band)));
    }

    /// <summary>ADR 0019 Verification 36 and requirement "A single worked date can be
    /// added", through the calendar: pressing a Saturday the pattern leaves off unblocks
    /// it — one override, listed with its weekday, the date no longer pressed — and it
    /// counts the hours Saturday stores.</summary>
    [Fact]
    public async Task Working_a_Saturday()
    {
        await WithCulture("en-US", async () =>
        {
            // Given Saturday is not worked and stores 10:00 to 14:00
            Configure("JSdotNet/Backlog");
            Assert.Null(WorkingWeek.SetDay(DayOfWeek.Saturday, false, new TimeOnly(10, 0), new TimeOnly(14, 0)));
            await ImportedAsync("plan-a");
            using var context = GatheringContext(14);
            var band = Drawn(context);
            Open(band, "roadmap-band-days-off", "roadmap-days-off");
            Assert.Equal("true", Day(band, Saturday10October).GetAttribute("aria-pressed"));

            // When the person adds Saturday 10 October as a worked date
            Press(band, Saturday10October);

            // Then the dialog lists "Sat 10 Oct, unblocked" and that date counts 4 hours
            Assert.Equal([new DayOverride(Saturday10October, true)], PaceFile.WorkingWeek.Overrides);
            band.WaitForAssertion(() =>
            {
                var entry = band.Find("[data-testid='roadmap-days-off-entry-2026-10-10']");
                Assert.Equal("Sat 10 Oct", entry.QuerySelector(".roadmap-days-off__date")!.TextContent.Trim());
                Assert.Equal("Unblocked", entry.QuerySelector(".roadmap-days-off__kind")!.TextContent.Trim());
                Assert.Equal("false", Day(band, Saturday10October).GetAttribute("aria-pressed"));
                Assert.Contains("day-calendar__day--marked", Day(band, Saturday10October).ClassName);
            });
            Assert.Equal(TimeSpan.FromHours(4), PaceFile.WorkingWeek.WorkedOn(Saturday10October));
        });
    }

    /// <summary>A press selects a worked date as a day off, and a second press deselects
    /// it, returning it to its pattern with nothing stored.</summary>
    [Fact]
    public async Task A_second_press_deselects_the_day_off()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        Press(band, Friday9October);
        Assert.Equal([new DayOverride(Friday9October, false)], PaceFile.WorkingWeek.Overrides);
        band.WaitForAssertion(() => Assert.Equal("true", Day(band, Friday9October).GetAttribute("aria-pressed")));

        Press(band, Friday9October);

        Assert.Empty(PaceFile.WorkingWeek.Overrides);
        band.WaitForAssertion(() =>
        {
            Assert.Equal("false", Day(band, Friday9October).GetAttribute("aria-pressed"));
            Assert.Empty(ListedDates(band));
        });
    }

    /// <summary>ADR 0019 Verification 37: removing the blocked Friday 9 October empties
    /// the set, and its head looks like an ordinary day head again.</summary>
    [Fact]
    public async Task Removing_a_blocked_Friday()
    {
        // Given the person blocked Friday 9 October
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        Assert.Null(PaceFile.ToggleWorkedDay(Friday9October));
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday5October);
        Assert.Contains("roadmap-timeline__quarter--weekend", DayHead(band, Friday9October).ClassName);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        // When the person removes its entry in the Days off dialog
        band.Find("[data-testid='roadmap-days-off-remove-2026-10-09']").Click();

        // Then the entry leaves the list and Friday 9 October counts 8.5 hours
        Assert.Empty(PaceFile.WorkingWeek.Overrides);
        band.WaitForAssertion(() =>
        {
            Assert.Empty(band.FindAll("[data-testid='roadmap-days-off-entry-2026-10-09']"));
            var head = DayHead(band, Friday9October);
            Assert.DoesNotContain("roadmap-timeline__quarter--weekend", head.ClassName);
            Assert.DoesNotContain("roadmap-timeline__quarter--override", head.ClassName);
            Assert.Equal("8.5h", head.QuerySelector(".roadmap-timeline__quarter-hours")?.TextContent.Trim());
        });
        Assert.Equal(TimeSpan.FromHours(8.5), PaceFile.WorkingWeek.WorkedOn(Friday9October));
        Assert.NotNull(band.Find("[data-testid='roadmap-days-off']"));
    }

    /// <summary>
    /// ADR 0019 Verification 38, scenario "Future overrides first, past ones hidden": with
    /// today Saturday 3 October, the dates still to come are listed soonest first, each
    /// with its weekday and whether it is blocked, and the past one is not listed.
    /// </summary>
    [Fact]
    public async Task Future_overrides_first_past_ones_hidden()
    {
        await WithCulture("en-US", async () =>
        {
            // Given today is Saturday 3 October
            // And 25 September and 9 October are blocked and 17 October unblocked
            Configure("JSdotNet/Backlog");
            await ImportedAsync("plan-a");
            Assert.Null(PaceFile.ToggleWorkedDay(Saturday17October));
            Assert.Null(PaceFile.ToggleWorkedDay(Friday25September));
            Assert.Null(PaceFile.ToggleWorkedDay(Friday9October));
            using var context = GatheringContext(14);
            var band = Drawn(context, Saturday3October);

            // When the person opens the Days off dialog
            Open(band, "roadmap-band-days-off", "roadmap-days-off");

            // Then it lists "Fri 9 Oct, blocked" before "Sat 17 Oct, unblocked"
            // And 25 September is hidden
            Assert.Equal(["Fri 9 Oct, Blocked", "Sat 17 Oct, Unblocked"], Listed(band));
            Assert.Empty(band.FindAll("[data-testid='roadmap-days-off-entry-2026-09-25']"));
        });
    }

    /// <summary>ADR 0019 Verification 38, scenario "Showing the past": "Show past" adds
    /// the dates gone by after the ones still to come.</summary>
    [Fact]
    public async Task Showing_the_past()
    {
        await WithCulture("en-US", async () =>
        {
            // Given the same overrides and the Days off dialog is open
            Configure("JSdotNet/Backlog");
            await ImportedAsync("plan-a");
            Assert.Null(PaceFile.ToggleWorkedDay(Saturday17October));
            Assert.Null(PaceFile.ToggleWorkedDay(Friday25September));
            Assert.Null(PaceFile.ToggleWorkedDay(Friday9October));
            using var context = GatheringContext(14);
            var band = Drawn(context, Saturday3October);
            Open(band, "roadmap-band-days-off", "roadmap-days-off");
            var showPast = band.Find("[data-testid='roadmap-days-off-show-past']");
            Assert.Equal("Show past (1)", showPast.TextContent.Trim());
            Assert.Equal("false", showPast.GetAttribute("aria-expanded"));

            // When the person presses "Show past"
            showPast.Click();

            // Then the list also shows "Fri 25 Sep, blocked", after the dates still to come
            band.WaitForAssertion(() => Assert.Equal(
                ["Fri 9 Oct, Blocked", "Sat 17 Oct, Unblocked", "Fri 25 Sep, Blocked"],
                Listed(band)));
            Assert.Equal("true", band.Find("[data-testid='roadmap-days-off-show-past']").GetAttribute("aria-expanded"));
        });
    }

    /// <summary>Requirement "The dialog writes the overrides a head press writes": a date
    /// blocked in the dialog reads on its head as a date blocked from the head does.</summary>
    [Fact]
    public async Task The_head_shows_a_date_blocked_in_the_dialog()
    {
        await WithCulture("en-US", async () =>
        {
            // Given the axis shows week 41 in days
            Configure("JSdotNet/Backlog");
            await ImportedAsync("plan-a");
            using var context = GatheringContext(14);
            var band = Drawn(context, Monday5October);
            Assert.Equal("Block Fri 9 Oct", DayHead(band, Friday9October).GetAttribute("aria-label"));
            Open(band, "roadmap-band-days-off", "roadmap-days-off");

            // When the person adds Friday 9 October as days off in the dialog
            Press(band, Friday9October);

            // Then Friday 9 October's head looks like Sunday 11 October's
            // And it carries the marker
            // And it is named "Unblock Fri 9 Oct"
            band.WaitForAssertion(() =>
            {
                var friday = DayHead(band, Friday9October);
                Assert.Equal(
                    DayHead(band, Friday9October.AddDays(2)).ClassList.Order(),
                    friday.ClassList.Where(name => name != "roadmap-timeline__quarter--override").Order());
                Assert.Contains("roadmap-timeline__quarter--override", friday.ClassList);
                Assert.Equal("Unblock Fri 9 Oct", friday.GetAttribute("aria-label"));
            });
        });
    }

    /// <summary>ADR 0019 Verification 39, scenario "A plan moves at once": a day off added
    /// inside an effort-placed window lengthens the bar without a reload, and the dialog
    /// stays open over it.</summary>
    [Fact]
    public async Task A_plan_moves_at_once()
    {
        // Given a plan of 7 points at 7 points a week starts on Monday 5 October
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");
        using var context = GatheringContext(7);
        var band = Drawn(context, Monday5October);
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 5), DrawnWindow(band, plan.Id)));
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        // When the person adds Wednesday 7 October as days off in the dialog
        Press(band, Monday5October.AddDays(2));

        // Then the plan's bar ends on Monday 12 October without the dialog being closed
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 8), DrawnWindow(band, plan.Id)));
        Assert.NotNull(band.Find("[data-testid='roadmap-days-off']"));
    }

    /// <summary>A Shift run longer than a year is refused with the cap in its message,
    /// and nothing but the first press is written.</summary>
    [Fact]
    public async Task A_shift_run_longer_than_a_year_is_refused()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context);
        Open(band, "roadmap-band-days-off", "roadmap-days-off");

        Press(band, Monday12October);
        Press(band, Monday12October.AddDays(400), shift: true);

        band.WaitForAssertion(() => Assert.Equal(
            "Take at most 366 days off at a time.",
            band.Find("[data-testid='roadmap-days-off-calendar-error']").TextContent.Trim()));
        Assert.Equal([new DayOverride(Monday12October, false)], PaceFile.WorkingWeek.Overrides);
    }

    /// <summary>A dialog its host passes no Today takes the date the injected clock says
    /// (app-defaults ADR 0005), which decides what the list counts as still to come.</summary>
    [Fact]
    public void A_dialog_given_no_today_reads_the_injected_clock()
    {
        using var context = Context();
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 10, 5, 12, 0, 0, TimeSpan.Zero)));

        var dialog = context.Render<RoadmapDaysOffDialog>(parameters => parameters
            .Add(component => component.Open, true));

        Assert.Equal(new DateOnly(2026, 10, 5), dialog.Instance.Today);
    }

    /// <summary>Presses <paramref name="date"/> on the calendar, paging to its month first.</summary>
    private static void Press(IRenderedComponent<RoadmapBand> band, DateOnly date, bool shift = false) =>
        Day(band, date).Click(new MouseEventArgs { ShiftKey = shift });

    /// <summary>The calendar's button for <paramref name="date"/>, paging to its month.</summary>
    private static AngleSharp.Dom.IElement Day(IRenderedComponent<RoadmapBand> band, DateOnly date)
    {
        const string prefix = "roadmap-days-off-calendar-";

        for (var page = 0; page < 36; page++)
        {
            if (Find(band, $"[data-testid='{prefix}{date:yyyy-MM-dd}']") is { } day) return day;

            var shown = DateOnly.ParseExact(
                band.Find($"[data-testid^='{prefix}2']").GetAttribute("data-testid")![prefix.Length..],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture);
            band.Find($"[data-testid='{prefix}{(date < shown ? "previous" : "next")}']").Click();
        }

        throw new InvalidOperationException($"The calendar never showed {date:yyyy-MM-dd}.");
    }

    /// <summary>The entries the dialog lists, top to bottom, as "Fri 9 Oct, Blocked".</summary>
    private static List<string> Listed(IRenderedComponent<RoadmapBand> band) =>
        [.. band.FindAll(".roadmap-days-off__entry").Select(entry =>
            $"{entry.QuerySelector(".roadmap-days-off__date")!.TextContent.Trim()}, {entry.QuerySelector(".roadmap-days-off__kind")!.TextContent.Trim()}")];

    /// <summary>The working hours the device's week counts over the seven dates from
    /// <paramref name="monday"/>, its day overrides included.</summary>
    private TimeSpan HoursOfWeek(DateOnly monday) =>
        TimeSpan.FromTicks(Enumerable.Range(0, 7).Sum(offset => PaceFile.WorkingWeek.WorkedOn(monday.AddDays(offset)).Ticks));

    /// <summary>The ISO dates the dialog lists, top to bottom.</summary>
    private static List<string> ListedDates(IRenderedComponent<RoadmapBand> band) =>
        [.. band.FindAll(".roadmap-days-off__entry time").Select(time => time.GetAttribute("datetime") ?? string.Empty)];

    private static AngleSharp.Dom.IElement? Find(IRenderedComponent<RoadmapBand> band, string selector) =>
        band.FindAll(selector).FirstOrDefault();

    private static IRenderedComponent<RoadmapBand> Drawn(BunitContext context, DateOnly? today = null)
    {
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(view => view.Today, today ?? PaceToday));
        band.WaitForElement("[data-testid='roadmap-timeline']");
        return band;
    }

    private static AngleSharp.Dom.IElement DayHead(IRenderedComponent<RoadmapBand> band, DateOnly date) =>
        band.Find($"[data-testid='roadmap-timeline-day-{date:yyyy-MM-dd}']");

    /// <summary>Where the chart draws an item: the first day of its first bar and how
    /// many days its bars cover.</summary>
    private static (DateOnly Start, int Days) DrawnWindow(IRenderedComponent<RoadmapBand> band, Guid itemId)
    {
        var bars = band.FindComponent<RoadmapTimeline>().Instance.Bars
            .Where(bar => RoadmapPlanView.NodeIdOf(bar.Id) == itemId)
            .ToList();
        Assert.NotEmpty(bars);

        var start = bars.Min(bar => bar.Start);
        return (start, bars.Max(bar => bar.End).DayNumber - start.DayNumber + 1);
    }

    private BunitContext GatheringContext(int totalEffort)
    {
        var context = Context();
        context.Services.AddSingleton<IRoadmapItemRollup>(new EveryItemGathers(totalEffort));
        return context;
    }

    private async Task<RoadmapItemDto> ImportedAsync(string tag)
    {
        var imported = await Planning.ImportPlanItemsAsync(
            [new PlanImportEntryDto("Plan", tag, RepositoryAliases: ["backlog"])],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsNotType<Failure>(imported.Value);

        return Assert.Single(
            (await Planning.GetPlanAsync(TestContext.Current.CancellationToken)).Items,
            item => item.Tag == tag);
    }

    private static async Task WithCulture(string name, Func<Task> test)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try
        {
            await test();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private sealed class EveryItemGathers(int totalEffort) : IRoadmapItemRollup
    {
        private RoadmapItemRollupDto Rollup => new(
            [new RoadmapGatheredLink("task-1", "Gathered task", totalEffort, RollupOrigin.Tag)],
            []);

        public Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rollup);

        public Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
            RoadmapPlanDto plan,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>>(
                plan.Items.ToDictionary(item => item.Id, _ => Rollup));
    }
}
