using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The roadmap's day heads through the band (local ADR 0019, §§4 to 6): pressing one
/// blocks or unblocks its date in the working week the pace carries, which re-places
/// every bar sized by its effort at once; a head that has begun shows the hours the
/// person actually worked alone, or no figure when those cannot be read; and the Hours
/// switch on the toolbar hides every head's hours line, remembered on this device.
/// </summary>
public sealed class RoadmapBandWorkingDayTests : RoadmapBandHarness
{
    /// <summary>Monday 28 September 2026, a worked weekday inside the plan's window, and
    /// on a day column: today is Friday 25 September, so 14 September to 4 October is
    /// ruled a column a day.</summary>
    private static readonly DateOnly Monday28September = new(2026, 9, 28);

    /// <summary>Thursday 24 September 2026, the day before today.</summary>
    private static readonly DateOnly Thursday24September = new(2026, 9, 24);

    /// <summary>
    /// ADR 0019 Verification 31, and requirement "A day head is a toggle": pressing a
    /// worked day's head inside an effort-placed window blocks the date, and the bar
    /// lengthens by one worked date without a reload — the pace changed, and the band
    /// re-reads on that as it does for a typed pace.
    /// </summary>
    [Fact]
    public async Task Pressing_a_day_head_blocks_the_date_and_the_bar_lengthens_at_once()
    {
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        // 14 points at Mine's 7 a week: two working weeks, Friday 25 September to
        // Thursday 8 October.
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 14), DrawnWindow(band, plan.Id)));
        Assert.Equal(Named("Block", Monday28September), DayHead(band, Monday28September).GetAttribute("aria-label"));

        DayHead(band, Monday28September).Click();

        // One worked date fewer inside it, so it ends one worked date later: Friday 9 October.
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 15), DrawnWindow(band, plan.Id)));
        band.WaitForAssertion(() =>
        {
            var head = DayHead(band, Monday28September);
            Assert.Equal(Named("Unblock", Monday28September), head.GetAttribute("aria-label"));
            Assert.Contains("roadmap-timeline__quarter--weekend", head.ClassName);
            Assert.Contains("roadmap-timeline__quarter--override", head.ClassName);
        });
        Assert.False(PaceFile.WorkingWeek.IsWorked(Monday28September));
    }

    /// <summary>Pressing it again brings the date back to its pattern, and the bar back
    /// to where it was.</summary>
    [Fact]
    public async Task Pressing_a_blocked_head_again_unblocks_it_and_the_bar_returns()
    {
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        DayHead(band, Monday28September).Click();
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 15), DrawnWindow(band, plan.Id)));

        DayHead(band, Monday28September).Click();
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 14), DrawnWindow(band, plan.Id)));
        band.WaitForAssertion(() =>
            Assert.DoesNotContain("roadmap-timeline__quarter--override", DayHead(band, Monday28September).ClassName));
    }

    /// <summary>A pace that keeps no working week refuses the press, and the band says
    /// why where it says its other refusals; no bar moves.</summary>
    [Fact]
    public async Task A_refused_press_is_shown_and_moves_nothing()
    {
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");

        using var context = GatheringContext(14);
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        var band = Drawn(context, PaceToday);
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 14), DrawnWindow(band, plan.Id)));

        DayHead(band, Monday28September).Click();

        band.WaitForAssertion(() => Assert.Equal(
            "This device keeps no working week to block or unblock a day in.",
            band.Find("[data-testid='roadmap-band-error']").TextContent.Trim()));
        Assert.Equal((plan.Start, 14), DrawnWindow(band, plan.Id));
        Assert.Equal(Named("Block", Monday28September), DayHead(band, Monday28September).GetAttribute("aria-label"));
    }

    /// <summary>
    /// ADR 0019 Verification 18, through the band: once the plan is drawn, the band asks
    /// for the hours the person worked from the first date the axis rules in weeks to
    /// today, and a past worked day reads them alone — "6.2h", never beside "8.5h" — with
    /// both figures in its tooltip.
    /// </summary>
    [Fact]
    public async Task A_past_day_head_reads_the_actual_hours_alone()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Thursday24September] = TimeSpan.FromHours(6.2) };

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        band.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(band, Thursday24September)));
        Assert.EndsWith(" · 6.2h worked of 8.5h planned", DayHead(band, Thursday24September).GetAttribute("title"), StringComparison.Ordinal);

        Assert.Equal((RoadmapWindow.GraduatedWeeksFrom(PaceToday, DayOfWeek.Monday), PaceToday), ActualHours.LastRange);

        // Today has begun too, and nobody worked it yet; Monday has not begun, and reads
        // its planned hours alone.
        Assert.Equal("0h", HoursLine(band, PaceToday));
        Assert.Equal("8.5h", HoursLine(band, Monday28September));
        Assert.EndsWith(" · 8.5h", DayHead(band, Monday28September).GetAttribute("title"), StringComparison.Ordinal);
    }

    /// <summary>
    /// ADR 0019 Verification 27, "Actual hours move nothing": adding a stretch to a past
    /// date changes no bar and no measured pace.
    /// <para>
    /// The band is the one place the actual hours and the placement meet — it reads both
    /// ports, and the pace service has no actual-hours input at all — so the proof is
    /// here, over both paths that place the bars again once the stretches exist: an open
    /// band that already shows them redrawing for a task change (the reload reads the
    /// pace and lays the plan out again, with the hours already held), and a band opened
    /// fresh over them (the first layout, the paces read again from scratch). Each must
    /// draw the window and the measured pace a band over no stretches drew. Showing the
    /// hours alone, as a switch off and on does, would recompute nothing and prove
    /// nothing.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Actual_hours_added_to_a_past_date_move_no_bar_and_no_measured_pace()
    {
        Configure("JSdotNet/Backlog");
        Finished.Add(new CompletedEffortDto(PaceToday, 28) { RepositoryAliases = ["backlog"] }); // 14 a week
        var plan = await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan>();

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        // The baseline: a band over no stretches at all, every past head at "0h".
        band.WaitForAssertion(() =>
        {
            Assert.Equal("0h", HoursLine(band, Thursday24September));
            Assert.Equal("true", MeasuredPace(band).GetAttribute("aria-pressed"));
        });
        var baseline = Placed(band, plan.Id);

        // 14 points at the measured 14 a week: one working week, Friday 25 September to
        // Thursday 1 October.
        Assert.Equal((plan.Start, 7), baseline.Window);
        Assert.Equal("14", baseline.Pace);
        Assert.Contains("Placing at 14 pt/wk", baseline.Hint, StringComparison.Ordinal);

        // Stretches land on two past dates, and the open band reads them.
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan>
        {
            [Thursday24September] = TimeSpan.FromHours(6.2),
            [Thursday24September.AddDays(-3)] = TimeSpan.FromHours(9)
        };
        HoursSwitch(band).Click();
        HoursSwitch(band).Click();
        band.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(band, Thursday24September)));

        // A task change makes the open band read the paces and place the plan again, now
        // with the stretches in hand. Wait for that layout to land, not just to start.
        var rendersBefore = band.RenderCount;
        var readsBefore = ReadsOfFinished;
        WorkChanges.Raise();
        band.WaitForAssertion(() =>
        {
            Assert.True(ReadsOfFinished > readsBefore, "The reload never read the paces.");
            Assert.True(band.RenderCount > rendersBefore, "The reload never drew.");
        });

        Assert.Equal(baseline, Placed(band, plan.Id));
        Assert.Equal("true", MeasuredPace(band).GetAttribute("aria-pressed"));
        Assert.Equal("6.2h", HoursLine(band, Thursday24September));

        // A band opened fresh over the stretches lays the plan out from scratch.
        using var reopened = GatheringContext(14);
        var fresh = Drawn(reopened, PaceToday);
        fresh.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(fresh, Thursday24September)));

        Assert.Equal(baseline, Placed(fresh, plan.Id));
        Assert.Equal("true", MeasuredPace(fresh).GetAttribute("aria-pressed"));
    }

    /// <summary>The actual hours are read once the plan is drawn and again when the pace
    /// changes — not on every render.</summary>
    [Fact]
    public async Task The_actual_hours_are_read_once_and_again_on_a_pace_change()
    {
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan>();

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);
        band.WaitForAssertion(() => Assert.Equal(1, ActualHours.Reads));

        // A render that changes nothing the read depends on asks nothing more.
        band.Render();
        Assert.Equal(1, ActualHours.Reads);

        DayHead(band, Monday28September).Click();
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 15), DrawnWindow(band, plan.Id)));
        band.WaitForAssertion(() => Assert.Equal(2, ActualHours.Reads));
    }

    /// <summary>
    /// ADR 0019 Verification 33, requirement "A begun head shows no hours when actual
    /// hours cannot be read": a read that fails leaves today and every earlier head with
    /// no figure — never their planned hours — while heads still to come keep theirs, and
    /// the roadmap still opens and still toggles.
    /// </summary>
    [Fact]
    public async Task A_failed_read_of_the_actual_hours_leaves_begun_heads_empty()
    {
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");
        ActualHours.Fails = true;

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        band.WaitForAssertion(() => Assert.True(ActualHours.Reads >= 1));
        Assert.Equal(string.Empty, HoursLine(band, Thursday24September));
        Assert.Equal(string.Empty, HoursLine(band, PaceToday));
        Assert.Equal("8.5h", HoursLine(band, Monday28September));
        Assert.EndsWith(" · 8.5h planned", DayHead(band, Thursday24September).GetAttribute("title"), StringComparison.Ordinal);
        Assert.Empty(band.FindAll("[data-testid='roadmap-band-error']"));

        DayHead(band, Monday28September).Click();
        band.WaitForAssertion(() => Assert.Equal((plan.Start, 15), DrawnWindow(band, plan.Id)));
    }

    /// <summary>A host that cannot state the actual hours at all — no Sessions activity
    /// composed — answers null, and a begun head shows no figure, as for a failed read.</summary>
    [Fact]
    public async Task No_actual_hours_to_state_leaves_begun_heads_empty()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");

        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);

        band.WaitForAssertion(() => Assert.Equal(1, ActualHours.Reads));
        Assert.Equal(string.Empty, HoursLine(band, Thursday24September));
        Assert.Equal("8.5h", HoursLine(band, Monday28September));
    }

    /// <summary>
    /// ADR 0019 Verification 32, requirement "The Hours switch shows or hides the hours
    /// line": on a fresh device the switch is on; turned off, no head shows an hours line
    /// and the actual hours are no longer read; and the choice survives a restart on this
    /// device — a new band over the same device file opens with it off, reads nothing, and
    /// its days off are still shaded.
    /// </summary>
    [Fact]
    public async Task The_hours_switch_hides_the_hours_line_and_is_remembered_on_the_device()
    {
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Thursday24September] = TimeSpan.FromHours(6.2) };

        using (var context = GatheringContext(14))
        {
            var band = Drawn(context, PaceToday);
            band.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(band, Thursday24September)));
            Assert.Equal("true", HoursSwitch(band).GetAttribute("aria-checked"));

            HoursSwitch(band).Click();

            band.WaitForAssertion(() => Assert.Empty(band.FindAll(".roadmap-timeline__quarter-hours")));
            Assert.Equal("false", HoursSwitch(band).GetAttribute("aria-checked"));
            Assert.Contains("roadmap-timeline__quarter--weekend", DayHead(band, new DateOnly(2026, 9, 26)).ClassName);
        }

        Assert.False(new ShellNavigationStore(ShellNavigationFile).RoadmapHoursShown);
        var readsBefore = ActualHours.Reads;

        using (var restarted = GatheringContext(14))
        {
            var band = Drawn(restarted, PaceToday);

            Assert.Equal("false", HoursSwitch(band).GetAttribute("aria-checked"));
            Assert.Empty(band.FindAll(".roadmap-timeline__quarter-hours"));
            Assert.Equal(readsBefore, ActualHours.Reads);

            // Turned back on, the line returns and the actual hours are read for it.
            HoursSwitch(band).Click();

            band.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(band, Thursday24September)));
            Assert.Equal(readsBefore + 1, ActualHours.Reads);
        }

        Assert.True(new ShellNavigationStore(ShellNavigationFile).RoadmapHoursShown);
    }

    // --- Requirements "Blocking and unblocking a day" ------------------------------------

    /// <summary>Requirement "A blocked date counts no hours": blocking Friday 9 October
    /// from its head leaves it no hours and week 41 its other 34.</summary>
    [Fact]
    public async Task Blocking_a_Friday()
    {
        // Given Friday 9 October is worked from 09:00 to 17:30
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday5October);
        Assert.Equal("8.5h", HoursLine(band, Friday9October));

        // When the person blocks it
        DayHead(band, Friday9October).Click();

        // Then its head shows no hours and week 41 counts 34 hours
        band.WaitForAssertion(() => Assert.Equal(string.Empty, HoursLine(band, Friday9October)));
        Assert.Equal(TimeSpan.FromHours(34), HoursOfWeek(Monday5October));
    }

    /// <summary>Requirement "An unblocked date counts its weekday's hours": an unblocked
    /// Saturday counts the 10:00 to 14:00 Saturday stores, and the next Saturday none.</summary>
    [Fact]
    public async Task Unblocking_a_Saturday()
    {
        // Given Saturday is not worked and stores 10:00 to 14:00
        Configure("JSdotNet/Backlog");
        Assert.Null(WorkingWeek.SetDay(DayOfWeek.Saturday, false, new TimeOnly(10, 0), new TimeOnly(14, 0)));
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday5October);

        // When the person unblocks Saturday 10 October
        DayHead(band, Saturday10October).Click();

        // Then that date counts 4 hours and Saturday 17 October still counts none
        band.WaitForAssertion(() => Assert.Equal("4h", HoursLine(band, Saturday10October)));
        Assert.Equal(TimeSpan.FromHours(4), PaceFile.WorkingWeek.WorkedOn(Saturday10October));
        Assert.Equal(string.Empty, HoursLine(band, Saturday10October.AddDays(7)));
        Assert.Equal(TimeSpan.Zero, PaceFile.WorkingWeek.WorkedOn(Saturday10October.AddDays(7)));
    }

    /// <summary>Requirement "Returning to the pattern removes the override": a second
    /// press on a blocked Friday's head leaves no override behind.</summary>
    [Fact]
    public async Task Unblocking_a_blocked_Friday()
    {
        // Given the person blocked Friday 9 October
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        Assert.Null(PaceFile.ToggleWorkedDay(Friday9October));
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday5October);
        Assert.Equal(string.Empty, HoursLine(band, Friday9October));

        // When the person presses its head again
        DayHead(band, Friday9October).Click();

        // Then Friday 9 October holds no override and counts 8.5 hours
        band.WaitForAssertion(() => Assert.Equal("8.5h", HoursLine(band, Friday9October)));
        Assert.Null(PaceFile.WorkingWeek.OverrideOn(Friday9October));
        Assert.Empty(PaceFile.WorkingWeek.Overrides);
        Assert.Equal(TimeSpan.FromHours(8.5), PaceFile.WorkingWeek.WorkedOn(Friday9October));
    }

    /// <summary>
    /// Requirement "A past date can be changed": a Friday already gone is blocked as one
    /// to come would be, and the two-week pace measured over it counts its hours out.
    /// <para>
    /// On the harness's dates rather than the scenario's: the pace is measured as of the
    /// harness's clock, Friday 25 September, so the past Friday blocked is the 18th —
    /// last week's, as Friday 9 October is on Monday 12 October.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Blocking_last_Friday()
    {
        // Given today is Friday 25 September, and 17 points were finished in the two
        // weeks the pace is measured over, 85 working hours: 8.5 a week
        Configure("JSdotNet/Backlog");
        Finished.Add(new CompletedEffortDto(PaceToday, 17) { RepositoryAliases = ["backlog"] });
        await ImportedAsync("plan-a");
        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);
        band.WaitForAssertion(() => Assert.Equal("8.5", PaceSlider(band).GetAttribute("value")));

        // When the person blocks Friday 18 September
        DayHead(band, Friday18September).Click();

        // Then Friday 18 September counts no hours and the measured paces count without
        // it: 17 points over 76.5 hours, 9.4444 a week
        band.WaitForAssertion(() => Assert.Equal("9.4444", PaceSlider(band).GetAttribute("value")));
        Assert.Equal(TimeSpan.Zero, PaceFile.WorkingWeek.WorkedOn(Friday18September));
        Assert.Equal(string.Empty, HoursLine(band, Friday18September));
    }

    // --- Requirement "An effort window counts the overrides" -----------------------------

    /// <summary>A blocked Wednesday inside a one-week window pushes its end one worked
    /// date on, to Monday 12 October, without a reload.</summary>
    [Fact]
    public async Task A_blocked_day_in_the_window()
    {
        // Given a plan of 7 points at 7 points a week starts on Monday 5 October
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");
        using var context = GatheringContext(7);
        var band = Drawn(context, Monday5October);
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 5), DrawnWindow(band, plan.Id)));

        // When the person blocks Wednesday 7 October
        DayHead(band, Monday5October.AddDays(2)).Click();

        // Then the plan ends on Monday 12 October instead of Friday 9 October
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 8), DrawnWindow(band, plan.Id)));
    }

    /// <summary>An unblocked Saturday that stores a full day takes the blocked
    /// Wednesday's place, so the window ends on Saturday 10 October.</summary>
    [Fact]
    public async Task An_unblocked_day_in_the_window()
    {
        // Given the same plan with Wednesday 7 October blocked
        // And Saturday stores 09:00 to 17:30
        Configure("JSdotNet/Backlog");
        Assert.Null(WorkingWeek.SetDay(DayOfWeek.Saturday, false, new TimeOnly(9, 0), new TimeOnly(17, 30)));
        var plan = await ImportedAsync("plan-a");
        Assert.Null(PaceFile.ToggleWorkedDay(Monday5October.AddDays(2)));
        using var context = GatheringContext(7);
        var band = Drawn(context, Monday5October);
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 8), DrawnWindow(band, plan.Id)));

        // When the person unblocks Saturday 10 October
        DayHead(band, Saturday10October).Click();

        // Then the plan ends on Saturday 10 October
        band.WaitForAssertion(() => Assert.Equal((Monday5October, 6), DrawnWindow(band, plan.Id)));
    }

    // --- Requirements "Reading the near term closely", through the band ------------------

    /// <summary>Requirement "The Hours switch shows or hides the hours line": switched
    /// off, no head shows an hours figure and no column changes its width.</summary>
    [Fact]
    public async Task Turning_the_hours_off()
    {
        // Given the Hours switch is on
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Thursday24September] = TimeSpan.FromHours(6.2) };
        using var context = GatheringContext(14);
        var band = Drawn(context, PaceToday);
        band.WaitForAssertion(() => Assert.Equal("6.2h", HoursLine(band, Thursday24September)));
        Assert.Equal("true", HoursSwitch(band).GetAttribute("aria-checked"));
        Assert.Equal("8.5h", HoursLine(band, Monday28September));
        var widths = ColumnStyles(band);

        // When the person turns it off
        HoursSwitch(band).Click();

        // Then no day or week head shows an hours figure
        // And every column keeps its width
        band.WaitForAssertion(() => Assert.Empty(band.FindAll(".roadmap-timeline__quarter-hours")));
        Assert.Equal("false", HoursSwitch(band).GetAttribute("aria-checked"));
        Assert.Equal(widths, ColumnStyles(band));
    }

    /// <summary>Requirement "A begun head shows no hours when actual hours cannot be
    /// read": the session activity unreadable, every begun head says nothing, the heads
    /// to come their planned hours, and the bars stand where readable hours put them.</summary>
    [Fact]
    public async Task Session_activity_is_unreadable()
    {
        // Given today is Monday 12 October and session activity is unreadable
        Configure("JSdotNet/Backlog");
        var plan = await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan>();
        (DateOnly Start, int Days) before;
        using (var readable = GatheringContext(14))
        {
            var drawn = Drawn(readable, Monday12October);
            drawn.WaitForAssertion(() => Assert.Equal("0h", HoursLine(drawn, Monday12October)));
            before = DrawnWindow(drawn, plan.Id);
        }

        ActualHours.Fails = true;

        // When the roadmap opens on last week in days
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday12October);
        band.WaitForAssertion(() => Assert.True(ActualHours.Reads >= 2));

        // Then last week's, today's and week 42's heads show no hours
        // And Tuesday 13 October's head reads "8.5h"
        // And the bars are drawn as before
        for (var date = Monday5October; date <= Monday12October; date = date.AddDays(1))
        {
            Assert.Equal(string.Empty, HoursLine(band, date));
        }

        Assert.Equal("8.5h", HoursLine(band, Monday12October.AddDays(1)));
        Assert.Equal(before, DrawnWindow(band, plan.Id));
    }

    /// <summary>Requirement "A head that has begun shows its actual hours": a past
    /// Saturday the pattern leaves off reads the hours the person worked on it.</summary>
    [Fact]
    public async Task A_past_day_not_worked()
    {
        // Given today is Monday 12 October and the person's working stretches total 2
        // hours on Saturday 10 October, a day the pattern leaves off
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Saturday10October] = TimeSpan.FromHours(2) };
        Assert.False(PaceFile.WorkingWeek.IsWorked(Saturday10October));

        // When the axis shows Saturday 10 October
        using var context = GatheringContext(14);
        var band = Drawn(context, Monday12October);

        // Then its head reads "2.0h"
        band.WaitForAssertion(() => Assert.Equal("2.0h", HoursLine(band, Saturday10October)));
        Assert.Contains("roadmap-timeline__quarter--weekend", DayHead(band, Saturday10October).ClassName);
    }

    // --- Requirement "A begun head's hours open the report behind them" ------------------

    /// <summary>Pressing a begun day's hours opens the report on that date's week, with
    /// the day's total and each stretch it adds up from.</summary>
    [Fact]
    public async Task Checking_a_day_s_figure()
    {
        // Given today is Monday 5 October and Thursday 1 October's head reads "4.0h"
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Thursday1October] = TimeSpan.FromHours(4) };
        var report = new FourHoursOnThursday();
        using var context = GatheringContext(14);
        context.Services.AddSingleton<IRoadmapHoursReport>(report);
        var band = Drawn(context, Monday5October);
        band.WaitForAssertion(() => Assert.Equal("4.0h", HoursOpener(band, Thursday1October).TextContent.Trim()));

        // When the person presses "4.0h"
        HoursOpener(band, Thursday1October).Click();

        // Then the report opens on 28 September to 4 October
        // And Thursday's total reads 4.0h
        // And each stretch shows when it ran, its length and its prompts
        band.WaitForAssertion(() => Assert.NotEmpty(band.FindAll("[data-testid='roadmap-hours-stretch']")));
        Assert.Equal([(Monday28September, Monday28September.AddDays(6))], report.Asked);
        var thursday = band.Find("[data-testid='roadmap-hours-day-2026-10-01']");
        Assert.Contains("4.0h", thursday.QuerySelector(".roadmap-hours__day-total")!.TextContent, StringComparison.Ordinal);
        Assert.All(thursday.QuerySelectorAll("[data-testid='roadmap-hours-stretch']"), stretch =>
        {
            Assert.NotEmpty(stretch.QuerySelector(".roadmap-hours__when")!.TextContent.Trim());
            Assert.NotEmpty(stretch.QuerySelector(".roadmap-hours__length")!.TextContent.Trim());
            Assert.NotEmpty(stretch.QuerySelector(".roadmap-hours__turns")!.TextContent.Trim());
        });
        Assert.Equal(
            [("10:00–12:00", "2:00", "3 prompts"), ("14:00–16:00", "2:00", "1 prompt")],
            thursday.QuerySelectorAll("[data-testid='roadmap-hours-stretch']").Select(stretch => (
                stretch.QuerySelector(".roadmap-hours__when")!.TextContent.Trim(),
                stretch.QuerySelector(".roadmap-hours__length")!.TextContent.Trim(),
                stretch.QuerySelector(".roadmap-hours__turns")!.TextContent.Trim())).ToList());
    }

    /// <summary>The hours sit over a day head that is a toggle of its own, and pressing
    /// them opens the report without blocking the day.</summary>
    [Fact]
    public async Task The_day_head_still_toggles()
    {
        // Given Thursday 1 October's head reads "4.0h"
        Configure("JSdotNet/Backlog");
        await ImportedAsync("plan-a");
        ActualHours.Answer = new Dictionary<DateOnly, TimeSpan> { [Thursday1October] = TimeSpan.FromHours(4) };
        using var context = GatheringContext(14);
        context.Services.AddSingleton<IRoadmapHoursReport>(new FourHoursOnThursday());
        var band = Drawn(context, Monday5October);
        band.WaitForAssertion(() => Assert.Equal("4.0h", HoursOpener(band, Thursday1October).TextContent.Trim()));

        // When the person presses "4.0h"
        HoursOpener(band, Thursday1October).Click();
        band.WaitForAssertion(() => Assert.NotEmpty(band.FindAll("[data-testid='roadmap-hours-stretch']")));

        // Then Thursday 1 October stays a worked day
        Assert.True(PaceFile.WorkingWeek.IsWorked(Thursday1October));
        Assert.Empty(PaceFile.WorkingWeek.Overrides);
        Assert.Equal(Named("Block", Thursday1October), DayHead(band, Thursday1October).GetAttribute("aria-label"));
    }

    private static readonly DateOnly Thursday1October = new(2026, 10, 1);
    private static readonly DateOnly Monday5October = new(2026, 10, 5);
    private static readonly DateOnly Friday9October = new(2026, 10, 9);
    private static readonly DateOnly Saturday10October = new(2026, 10, 10);
    private static readonly DateOnly Monday12October = new(2026, 10, 12);
    private static readonly DateOnly Friday18September = new(2026, 9, 18);

    /// <summary>The working hours the device's week counts over the seven dates from
    /// <paramref name="monday"/>, its day overrides included.</summary>
    private TimeSpan HoursOfWeek(DateOnly monday) =>
        TimeSpan.FromTicks(Enumerable.Range(0, 7).Sum(offset => PaceFile.WorkingWeek.WorkedOn(monday.AddDays(offset)).Ticks));

    /// <summary>Where every head of the axis stands and how wide it is.</summary>
    private static List<string?> ColumnStyles(IRenderedComponent<RoadmapBand> band) =>
        [.. band.FindAll(".roadmap-timeline__axis .roadmap-timeline__quarter:not(.roadmap-timeline__hours-layer)").Select(head => head.GetAttribute("style"))];

    /// <summary>The button a begun head's hours are, which opens the report.</summary>
    private static AngleSharp.Dom.IElement HoursOpener(IRenderedComponent<RoadmapBand> band, DateOnly date) =>
        band.Find($"#roadmap-hours-{date:yyyy-MM-dd}");

    /// <summary>The report behind the heads: four hours on Thursday 1 October in two
    /// stretches, and nothing on the other days of the week asked.</summary>
    private sealed class FourHoursOnThursday : IRoadmapHoursReport
    {
        private static readonly TimeSpan Summer = TimeSpan.FromHours(2);

        public List<(DateOnly From, DateOnly Through)> Asked { get; } = [];

        public Task<IReadOnlyList<RoadmapWorkedDayDto>?> ReadDaysAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default)
        {
            Asked.Add((from, through));

            var days = new List<RoadmapWorkedDayDto>();
            for (var date = from; date <= through && date <= Monday5October; date = date.AddDays(1))
            {
                days.Add(date == Thursday1October
                    ? new RoadmapWorkedDayDto(date, TimeSpan.FromHours(4),
                    [
                        new RoadmapWorkedStretchDto(
                            new DateTimeOffset(2026, 10, 1, 10, 0, 0, Summer),
                            new DateTimeOffset(2026, 10, 1, 12, 0, 0, Summer),
                            3,
                            [new("Roadmap heads", "JSdotNet/Backlog", "tower")]),
                        new RoadmapWorkedStretchDto(
                            new DateTimeOffset(2026, 10, 1, 14, 0, 0, Summer),
                            new DateTimeOffset(2026, 10, 1, 16, 0, 0, Summer),
                            1,
                            [new("Hours report", null, "tower")])
                    ])
                    : new RoadmapWorkedDayDto(date, TimeSpan.Zero, []));
            }

            return Task.FromResult<IReadOnlyList<RoadmapWorkedDayDto>?>(days);
        }
    }

    private static IRenderedComponent<RoadmapBand> Drawn(BunitContext context, DateOnly today)
    {
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(view => view.Today, today));
        band.WaitForElement("[data-testid='roadmap-timeline']");
        return band;
    }

    /// <summary>A day head's accessible name in the culture the test runs under:
    /// "Block Mon 28 Sep" in en-US, "Block Mon 28 Sept" in en-GB.</summary>
    private static string Named(string verb, DateOnly date) =>
        $"{verb} {date.ToString("ddd d MMM", System.Globalization.CultureInfo.CurrentCulture)}";

    private static AngleSharp.Dom.IElement DayHead(IRenderedComponent<RoadmapBand> band, DateOnly date) =>
        band.Find($"[data-testid='roadmap-timeline-day-{date:yyyy-MM-dd}']");

    /// <summary>The one hours figure a day head shows on its own line, or empty.</summary>
    private static string HoursLine(IRenderedComponent<RoadmapBand> band, DateOnly date) =>
        DayHead(band, date).QuerySelector(".roadmap-timeline__quarter-hours")?.TextContent.Trim() ?? string.Empty;

    /// <summary>The Hours switch on the toolbar.</summary>
    private static AngleSharp.Dom.IElement HoursSwitch(IRenderedComponent<RoadmapBand> band) =>
        band.Find("[data-testid='roadmap-band-hours'] button[role='switch']");

    /// <summary>The backlog band's pace slider, its thumb at the pace in use.</summary>
    private static AngleSharp.Dom.IElement PaceSlider(IRenderedComponent<RoadmapBand> band) =>
        band.Find("input[data-testid='roadmap-pace-slider-backlog']");

    /// <summary>The backlog band's "Measured", pressed while the measured pace places it.</summary>
    private static AngleSharp.Dom.IElement MeasuredPace(IRenderedComponent<RoadmapBand> band) =>
        band.Find("[data-testid='roadmap-pace-measured-backlog']");

    /// <summary>The backlog band's info mark: the effort managed and what places the lane.</summary>
    private static string PaceHint(IRenderedComponent<RoadmapBand> band) =>
        band.Find("[data-testid='roadmap-pace-hint-text-backlog']").TextContent;

    /// <summary>What actual hours must never move: where the chart draws an item, and the
    /// backlog band's pace in use and what its info mark says places the lane.</summary>
    private static ((DateOnly Start, int Days) Window, string? Pace, string Hint) Placed(
        IRenderedComponent<RoadmapBand> band,
        Guid itemId) =>
        (DrawnWindow(band, itemId), PaceSlider(band).GetAttribute("value"), PaceHint(band));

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

    /// <summary>A band whose every item gathers <paramref name="totalEffort"/> points.</summary>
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
