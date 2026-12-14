using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A chart drawn from dates is two things worth pinning. The first is the
/// arithmetic — a date becomes a distance, and every bar, rule and arrow on
/// screen is that one calculation repeated — so it is tested as numbers rather
/// than read back out of a rendered stylesheet. The second is everything the
/// timeline declines to do: invent a colour, snap the dates of a plan the reader
/// only looked at, draw an arrow to something that is not on screen, or drop a
/// span on a row that has no duration to give it.
/// </summary>
public sealed class RoadmapTimelineTests
{
    private static readonly RoadmapWindow Q1 = new(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));

    /// <summary>A quarter drawn at its own nominal length, which makes a day
    /// exactly one rem. Every measurement below is then a day count, so a wrong
    /// one names the day it is out by instead of arriving as a stray decimal.</summary>
    private static readonly RoadmapGeometry DayPerRem = new(Q1, RoadmapWindow.NominalQuarterDays);

    // 1 January 2026 is a Thursday, so the Mondays are the 5th, 12th, 19th and
    // 26th. Every date below is one of those or a stated number of days off one.
    private static readonly IReadOnlyList<RoadmapGroup> Plan =
    [
        new("delivery", "Delivery", [new RoadmapRow("build", "Build"), new RoadmapRow("ship", "Ship")], "#3366ff"),
        new("dates", "Dates", [new RoadmapRow("moments", "Moments", RoadmapRowKind.Milestones)])
    ];

    private static readonly IReadOnlyList<RoadmapBar> Work =
    [
        new("alpha", "build", "Alpha", On(1, 5), On(1, 16),
            Facets: [new RoadmapFacet("Tag", "design"), new RoadmapFacet("Repo", "ui")]),
        new("beta", "ship", "Beta", On(1, 19), On(1, 30), Shade: 2,
            Facets: [new RoadmapFacet("Tag", "infra")]),
        new("gamma", "build", "Gamma", On(2, 2), On(2, 13))
    ];

    private static readonly IReadOnlyList<RoadmapMilestone> Moments =
    [
        new("launch", "moments", "Launch", On(1, 26))
    ];

    private static DateOnly On(int month, int day) => new(2026, month, day);

    private static IRenderedComponent<RoadmapTimeline> Chart(
        BunitContext context,
        IReadOnlyList<RoadmapBar>? bars = null,
        Action<ComponentParameterCollectionBuilder<RoadmapTimeline>>? extra = null,
        IReadOnlyList<RoadmapMilestone>? milestones = null)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        return context.Render<RoadmapTimeline>(parameters =>
        {
            parameters
                .Add(timeline => timeline.Groups, Plan)
                .Add(timeline => timeline.Bars, bars ?? Work)
                .Add(timeline => timeline.Milestones, milestones ?? Moments)
                .Add(timeline => timeline.Window, Q1)
                .Add(timeline => timeline.TestId, "rm");

            extra?.Invoke(parameters);
        });
    }

    /// <summary>Which bars are on the chart, by id and in id order — the chart
    /// draws them row by row, and which row a bar sits on is pinned separately
    /// from which bars survive a filter.</summary>
    private static IEnumerable<string> DrawnBars(IRenderedComponent<RoadmapTimeline> view) =>
        view.FindAll(".roadmap-bar")
            .Select(bar => bar.GetAttribute("data-roadmap-bar")!)
            .Order(StringComparer.Ordinal);

    private static string Announcement(IRenderedComponent<RoadmapTimeline> view) =>
        view.Find("[data-testid='rm-announcement']").TextContent;

    // --- Band names ----------------------------------------------------------

    [Fact]
    public void An_unnamed_band_shows_no_name_but_still_names_its_rows_to_a_reader()
    {
        using var context = new BunitContext();
        IReadOnlyList<RoadmapGroup> plan = [Plan[0] with { Unnamed = true }, Plan[1]];

        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, plan)
            .Add(timeline => timeline.Bars, Work)
            .Add(timeline => timeline.Milestones, Moments)
            .Add(timeline => timeline.Window, Q1)
            .Add(timeline => timeline.TestId, "rm"));

        var names = view.FindAll(".roadmap-timeline__group-name").Select(name => name.TextContent.Trim()).ToList();
        Assert.DoesNotContain("Delivery", names);
        Assert.Contains("Dates", names);
        Assert.Contains(
            view.FindAll(".roadmap-timeline__group-rows p"),
            row => row.GetAttribute("title")?.StartsWith("Delivery", StringComparison.Ordinal) == true);
    }

    // --- Where a date lands ---------------------------------------------------

    [Fact]
    public void The_first_day_of_the_window_sits_hard_against_the_left_edge()
    {
        Assert.Equal(0, DayPerRem.XFor(Q1.Start));
        Assert.Equal(0, new RoadmapGeometry(Q1).XFor(Q1.Start));
    }

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(1, 11, 10)]
    [InlineData(2, 1, 31)]
    [InlineData(3, 31, 89)]
    public void A_date_is_placed_by_the_number_of_days_it_is_into_the_window(int month, int day, double expected) =>
        Assert.Equal(expected, DayPerRem.XFor(On(month, day)));

    [Fact]
    public void A_span_is_as_wide_as_the_days_it_covers_counting_both_ends()
    {
        // The one that has to be said out loud: a bar from the 1st to the 1st is
        // a day of work, not nothing. An exclusive end would draw it as a bar
        // with no width, and every bar on the chart a day short.
        Assert.Equal(1, DayPerRem.WidthFor(On(1, 1), On(1, 1)));
        Assert.Equal(7, DayPerRem.WidthFor(On(1, 5), On(1, 11)));
        Assert.Equal(12, DayPerRem.WidthFor(On(1, 5), On(1, 16)));
    }

    [Fact]
    public void A_span_too_short_to_draw_is_still_drawn()
    {
        // At a readable zoom a single day is a fifth of a rem, which is a bar
        // nobody can see and nobody can hit.
        Assert.Equal(RoadmapGeometry.MinBarWidthRem, new RoadmapGeometry(Q1).WidthFor(On(1, 1), On(1, 1)));
    }

    [Fact]
    public void The_track_is_as_long_as_the_window_it_draws()
    {
        Assert.Equal(90, DayPerRem.TrackWidthRem);
        Assert.Equal(90, Q1.TotalDays);
    }

    [Theory]
    [InlineData(0, 0, 1.375)]
    [InlineData(1, 2.75, 4.125)]
    [InlineData(2, 5.5, 6.875)]
    public void Rows_stack_by_their_index(int index, double top, double centre)
    {
        Assert.Equal(top, DayPerRem.RowTop(index));
        Assert.Equal(centre, DayPerRem.RowCenter(index));
    }

    [Fact]
    public void Positions_are_written_with_a_dot_on_a_machine_that_writes_commas()
    {
        // Not hypothetical: this is built on a nl-NL machine. "width: 15,77rem"
        // is not a length, so a chart formatted in the reader's culture would
        // collapse against the left edge there and nowhere else on earth.
        var reader = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");

        try
        {
            using var context = new BunitContext();

            var view = Chart(context);
            var track = view.Find(".roadmap-timeline__track").GetAttribute("style")!;

            // The premise, stated so this cannot quietly pass on a build with no
            // culture data to be wrong about.
            Assert.Equal(",", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
            Assert.Equal("12.5", RoadmapGeometry.N(12.5));
            Assert.Contains(".", track, StringComparison.Ordinal);
            Assert.DoesNotContain(",", track, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = reader;
        }
    }

    // --- Snapping to a week ---------------------------------------------------

    [Theory]
    [InlineData(5, 5)]
    [InlineData(6, 5)]
    [InlineData(7, 5)]
    [InlineData(8, 5)]
    [InlineData(9, 12)]
    [InlineData(10, 12)]
    [InlineData(11, 12)]
    public void A_date_snaps_to_whichever_week_boundary_is_nearest(int day, int expected)
    {
        // Nearest, not floor. Flooring would mean a bar dragged five days
        // forward moved nothing at all, which reads as a broken drag rather
        // than a rounded one. The week splits three days back, four forward.
        Assert.Equal(On(1, expected), RoadmapWindow.SnapToWeek(On(1, day), DayOfWeek.Monday));
    }

    [Fact]
    public void Which_day_a_week_starts_on_moves_every_boundary_with_it()
    {
        // The same Thursday, snapped against two different weeks: back to
        // Monday where the week opens on Monday, forward to Sunday where it
        // opens on Sunday.
        Assert.Equal(On(1, 5), RoadmapWindow.SnapToWeek(On(1, 8), DayOfWeek.Monday));
        Assert.Equal(On(1, 11), RoadmapWindow.SnapToWeek(On(1, 8), DayOfWeek.Sunday));
    }

    [Theory]
    [InlineData(5, 4)]
    [InlineData(7, 4)]
    [InlineData(8, 11)]
    [InlineData(11, 11)]
    [InlineData(12, 11)]
    public void An_end_date_snaps_to_the_last_day_of_a_week_rather_than_the_first(int day, int expected)
    {
        // An end is the last day inclusive, so it belongs on the Sunday. Snapped
        // like a start it would land on a Monday and draw a bar that stops the
        // moment its final week opens.
        var snapped = RoadmapChange.SnapWeekEnd(On(1, day), DayOfWeek.Monday);

        Assert.Equal(On(1, expected), snapped);
        Assert.Equal(DayOfWeek.Sunday, snapped.DayOfWeek);
    }

    // --- What a gesture does to a bar -----------------------------------------

    [Fact]
    public void A_move_carries_the_bar_s_length_with_it()
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 5), On(1, 16));

        var change = RoadmapChange.For(bar, RoadmapDrag.Move, 2, "build", DayOfWeek.Monday);

        Assert.NotNull(change);
        Assert.Equal(On(1, 19), change.Start);
        Assert.Equal(On(1, 30), change.End);
        Assert.Equal(bar.Days, change.ApplyTo(bar).Days);
        Assert.Equal(RoadmapDrag.Move, change.Kind);
    }

    [Fact]
    public void A_bar_moved_from_mid_week_lands_on_a_boundary_and_still_runs_as_long()
    {
        // Three days of work starting on a Wednesday, dragged a week: it lands
        // on the Monday, and it is still three days of work. The length is
        // carried rather than recomputed from the snapped start.
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 7), On(1, 9));

        var change = RoadmapChange.For(bar, RoadmapDrag.Move, 1, "build", DayOfWeek.Monday);

        Assert.NotNull(change);
        Assert.Equal(On(1, 12), change.Start);
        Assert.Equal(On(1, 14), change.End);
        Assert.Equal(3, change.ApplyTo(bar).Days);
    }

    [Theory]
    [InlineData(RoadmapDrag.Move)]
    [InlineData(RoadmapDrag.ResizeStart)]
    [InlineData(RoadmapDrag.ResizeEnd)]
    public void A_gesture_that_travelled_no_whole_week_reports_nothing(RoadmapDrag kind)
    {
        // Otherwise picking a bar up and putting it back down would snap its
        // dates to the nearest week and push a no-op onto the host's undo stack.
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 7), On(1, 9));

        Assert.Null(RoadmapChange.For(bar, kind, 0, "build", DayOfWeek.Monday));
    }

    [Theory]
    [InlineData(RoadmapDrag.Move)]
    [InlineData(RoadmapDrag.ResizeStart)]
    [InlineData(RoadmapDrag.ResizeEnd)]
    public void A_locked_bar_refuses_every_gesture(RoadmapDrag kind)
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 5), On(1, 16), Locked: true);

        Assert.Null(RoadmapChange.For(bar, kind, 3, "ship", DayOfWeek.Monday));
    }

    [Fact]
    public void A_bar_dropped_on_another_row_without_travelling_in_time_keeps_its_dates()
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 7), On(1, 9));

        var change = RoadmapChange.For(bar, RoadmapDrag.Move, 0, "ship", DayOfWeek.Monday);

        Assert.NotNull(change);
        Assert.Equal("ship", change.RowId);
        Assert.Equal(bar.Start, change.Start);
        Assert.Equal(bar.End, change.End);
    }

    [Fact]
    public void Resizing_one_edge_leaves_the_other_where_it_was()
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 12), On(1, 25));

        var start = RoadmapChange.For(bar, RoadmapDrag.ResizeStart, -1, null, DayOfWeek.Monday);
        var end = RoadmapChange.For(bar, RoadmapDrag.ResizeEnd, 1, null, DayOfWeek.Monday);

        Assert.NotNull(start);
        Assert.Equal(On(1, 5), start.Start);
        Assert.Equal(bar.End, start.End);
        Assert.Equal(RoadmapDrag.ResizeStart, start.Kind);

        Assert.NotNull(end);
        Assert.Equal(bar.Start, end.Start);
        Assert.Equal(On(2, 1), end.End);
        Assert.Equal(RoadmapDrag.ResizeEnd, end.Kind);
    }

    [Fact]
    public void An_edge_pulled_past_the_opposite_edge_clamps_instead_of_inverting()
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 5), On(1, 21));

        var start = RoadmapChange.For(bar, RoadmapDrag.ResizeStart, 5, null, DayOfWeek.Monday);
        var end = RoadmapChange.For(
            new RoadmapBar("beta", "ship", "Beta", On(1, 19), On(1, 25)),
            RoadmapDrag.ResizeEnd, -3, null, DayOfWeek.Monday);

        // The shortest bar the grid allows, rather than a bar drawn backwards.
        Assert.NotNull(start);
        Assert.Equal(On(1, 19), start.Start);
        Assert.Equal(bar.End, start.End);
        Assert.True(start.Start <= start.End);

        Assert.NotNull(end);
        Assert.Equal(On(1, 19), end.Start);
        Assert.Equal(On(1, 19), end.End);
    }

    [Fact]
    public void An_edge_that_clamps_back_to_where_it_started_reports_nothing()
    {
        // A clamp that lands on the date the edge already had has changed
        // nothing, and saying so anyway would report an edit the reader's
        // gesture did not make.
        var stub = new RoadmapBar("alpha", "build", "Alpha", On(1, 5), On(1, 8));
        var tail = new RoadmapBar("beta", "ship", "Beta", On(1, 8), On(1, 11));

        Assert.Null(RoadmapChange.For(stub, RoadmapDrag.ResizeStart, 1, null, DayOfWeek.Monday));
        Assert.Null(RoadmapChange.For(tail, RoadmapDrag.ResizeEnd, -1, null, DayOfWeek.Monday));
    }

    /// <summary>The fourth quarter of 2026, for the scenarios that name its dates.</summary>
    private static readonly RoadmapWindow Q4 = new(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));

    private static IRenderedComponent<RoadmapTimeline> ChartOf(
        BunitContext context,
        RoadmapBar bar,
        List<RoadmapChange> proposed)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        return context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, Plan)
            .Add(timeline => timeline.Bars, [bar])
            .Add(timeline => timeline.Window, Q4)
            .Add(timeline => timeline.TestId, "rm")
            .Add(timeline => timeline.OnBarChanged, (RoadmapChange change) => proposed.Add(change)));
    }

    /// <summary>Requirement "A drop that moves nothing proposes nothing": the pointer
    /// script reports a drag in whole weeks, rounded, so a drop less than half a week from
    /// where the bar was picked up arrives as no week and no row at all.</summary>
    [Fact]
    public void Picked_up_and_put_back()
    {
        // Given a bar from Wednesday 7 to Friday 9 October
        using var context = new BunitContext();
        var proposed = new List<RoadmapChange>();
        var view = ChartOf(context, new RoadmapBar("alpha", "build", "Alpha", new DateOnly(2026, 10, 7), new DateOnly(2026, 10, 9)), proposed);

        // When the person drags it less than half a week along its own lane and drops it
        view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        view.InvokeAsync(() => view.Instance.DragPreview(0, 0));
        view.InvokeAsync(() => view.Instance.DragCommit());

        // Then no change is proposed and the plan is not saved
        Assert.Empty(proposed);
    }

    /// <summary>Requirement "A drop that moves nothing proposes nothing": a start pulled
    /// a week on, past the end, clamps back to the date it had.</summary>
    [Fact]
    public void An_edge_pulled_past_the_other_edge()
    {
        // Given a bar from Monday 5 to Thursday 8 October
        using var context = new BunitContext();
        var proposed = new List<RoadmapChange>();
        var view = ChartOf(context, new RoadmapBar("alpha", "build", "Alpha", new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 8)), proposed);
        var before = view.Find("[data-testid='rm-bar-alpha']").GetAttribute("style");

        // When the person drags its start one week later, past its end
        view.InvokeAsync(() => view.Instance.DragBegin("alpha", "start"));
        view.InvokeAsync(() => view.Instance.DragPreview(1, 0));
        view.InvokeAsync(() => view.Instance.DragCommit());

        // Then the start stays on Monday 5 October and no change is proposed
        Assert.Equal(before, view.Find("[data-testid='rm-bar-alpha']").GetAttribute("style"));
        Assert.Empty(proposed);
    }

    // --- Filtering ------------------------------------------------------------

    [Fact]
    public void Every_bar_is_on_the_chart_until_something_is_filtered()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        Assert.Equal(["alpha", "beta", "gamma"], DrawnBars(view));
    }

    [Fact]
    public void The_filter_bar_offers_one_control_per_facet_the_bars_actually_carry()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        // In the order the bars first mention them, not alphabetically: that is
        // the order the caller thought of them in. The names are the caller's
        // too — this component has never heard of a tag or a repository.
        //
        // The name is the placeholder, and there is deliberately no label element
        // above it: this chart is drawn in bands as short as a quarter of a window,
        // and a stacked label costs a line to say what the placeholder already says.
        Assert.Empty(view.FindAll("[data-testid='rm-filters'] .field__label"));

        Assert.Equal(
            ["Tag", "Repo"],
            view.FindAll("[data-testid='rm-filters'] input").Select(input => input.GetAttribute("placeholder")));

        // Losing the label must not cost the control its name.
        Assert.Equal(
            ["Tag", "Repo"],
            view.FindAll("[data-testid='rm-filters'] input").Select(input => input.GetAttribute("aria-label")));

        view.Find("[data-testid='rm-filter-tag']");
        view.Find("[data-testid='rm-filter-repo']");
    }

    [Fact]
    public async Task A_drag_that_moved_something_is_not_also_a_click()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id)));

        // The bar body is a button, so the browser synthesises a click at the end of
        // every pointer drag. A host that opens an editor on activation would open it
        // every time somebody rescheduled something.
        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        await view.InvokeAsync(view.Instance.DragCommit);

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Empty(opened);

        // And only that one click. The next is the reader asking again.
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Equal(["alpha"], opened);
    }

    [Fact]
    public async Task A_drop_is_not_a_click_while_the_host_is_still_applying_it()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var applying = new TaskCompletionSource();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id))
            .Add(timeline => timeline.OnBarChanged, _ => applying.Task));

        // A real host saves the move and reloads before its change returns, and the
        // browser's click follows the pointerup straight away: it arrives while the
        // drop is still waiting on the host, not after.
        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        var commit = view.InvokeAsync(view.Instance.DragCommit);

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Empty(opened);

        applying.SetResult();
        await commit;

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Equal(["alpha"], opened);
    }

    [Fact]
    public async Task A_drop_the_host_failed_to_take_does_not_swallow_the_next_click()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id))
            .Add(timeline => timeline.OnBarChanged, _ => Task.FromException(new InvalidOperationException("save failed"))));

        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => view.InvokeAsync(view.Instance.DragCommit));

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Equal(["alpha"], opened);
    }

    [Fact]
    public async Task A_press_and_release_that_went_nowhere_still_opens()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id)));

        // Down and up with no travel is exactly what a click is.
        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(view.Instance.DragCommit);

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Equal(["alpha"], opened);
    }

    [Fact]
    public async Task A_cancelled_drag_that_had_moved_is_not_a_click_either()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id)));

        // Escape abandons the move, but the pointer is still down and releasing it
        // still synthesises a click.
        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(3, 0));
        await view.InvokeAsync(view.Instance.DragCancel);

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Empty(opened);
    }

    [Fact]
    public async Task A_new_gesture_disarms_a_suppression_whose_click_never_came()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id)));

        // Released outside the bar, so no click follows and the suppression is left
        // armed. It must not lie in wait for the reader's next real click.
        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        await view.InvokeAsync(view.Instance.DragCommit);

        await view.InvokeAsync(() => view.Instance.DragBegin("beta", "move"));
        await view.InvokeAsync(view.Instance.DragCommit);

        view.Find("[data-testid='rm-bar-beta'] .roadmap-bar__body").Click();

        Assert.Equal(["beta"], opened);
    }

    [Fact]
    public void A_caller_can_hand_the_chart_a_heading_it_already_has()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(chart => chart.Groups, Plan)
            .Add(chart => chart.Bars, Work)
            .Add(chart => chart.TitleContent, (RenderFragment)(builder =>
            {
                builder.OpenElement(0, "h2");
                builder.AddAttribute(1, "id", "somebody-elses-heading");
                builder.AddContent(2, "Roadmap");
                builder.CloseElement();
            }))
            .Add(chart => chart.LabelledBy, "somebody-elses-heading")
            .Add(chart => chart.TestId, "rm"));

        // The caller's heading, and no second one generated from Title.
        Assert.Equal("Roadmap", view.Find("h2#somebody-elses-heading").TextContent);
        Assert.Empty(view.FindAll(".roadmap-timeline__title"));

        // And the chart names itself from what it was given.
        Assert.Equal("somebody-elses-heading", view.Find("[data-testid='rm']").GetAttribute("aria-labelledby"));
    }

    [Fact]
    public void Bars_with_nothing_to_filter_on_get_no_filter_bar_at_all()
    {
        using var context = new BunitContext();

        var view = Chart(context, [new RoadmapBar("solo", "build", "Solo", On(1, 5), On(1, 16))]);

        Assert.Empty(view.FindAll("[data-testid='rm-filters']"));
    }

    [Fact]
    public void A_host_can_turn_the_filter_bar_off_even_where_there_is_something_to_filter()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(timeline => timeline.ShowFilters, false));

        Assert.Empty(view.FindAll("[data-testid='rm-filters']"));
        Assert.Equal(["alpha", "beta", "gamma"], DrawnBars(view));
    }

    [Fact]
    public void Choosing_a_facet_value_leaves_only_the_bars_that_carry_it()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        view.Find("[data-testid='rm-filter-tag'] input").Focus();
        view.FindAll("[data-testid='rm-filter-tag'] [role='option']")
            .Single(option => option.TextContent == "design")
            .Click();

        // beta is tagged something else; gamma carries no Tag facet at all, and
        // a bar that cannot answer the question is not an answer to it.
        Assert.Equal(["alpha"], DrawnBars(view));
    }

    [Fact]
    public void Clearing_the_filters_puts_every_bar_back()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        view.Find("[data-testid='rm-filter-tag'] input").Focus();
        view.FindAll("[data-testid='rm-filter-tag'] [role='option']")
            .Single(option => option.TextContent == "infra")
            .Click();

        Assert.Equal(["beta"], DrawnBars(view));

        view.Find("[data-testid='rm-filter-clear']").Click();

        Assert.Equal(["alpha", "beta", "gamma"], DrawnBars(view));
    }

    [Fact]
    public void What_is_being_filtered_on_is_reported_so_a_host_can_mirror_it()
    {
        using var context = new BunitContext();
        IReadOnlyDictionary<string, IReadOnlyList<string>>? reported = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.OnFilterChanged,
            (IReadOnlyDictionary<string, IReadOnlyList<string>> values) => reported = values));

        view.Find("[data-testid='rm-filter-tag'] input").Focus();
        view.FindAll("[data-testid='rm-filter-tag'] [role='option']")
            .Single(option => option.TextContent == "design")
            .Click();

        Assert.NotNull(reported);
        Assert.Equal(["design"], reported["Tag"]);
    }

    // --- Dependency arrows ----------------------------------------------------

    [Fact]
    public void An_arrow_is_drawn_for_a_link_whose_two_ends_are_both_on_the_chart()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "beta") }));

        var path = Assert.Single(view.FindAll("[data-testid='rm-links'] .roadmap-timeline__link"));

        Assert.StartsWith("M ", path.GetAttribute("d")!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_naming_something_that_is_not_in_the_plan_draws_nothing()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "nowhere") }));

        // Not a shorter arrow, not an arrow to the edge: no arrow. A line to
        // empty space is a claim about a relationship nobody can check.
        Assert.Empty(view.FindAll("[data-testid='rm-links']"));
    }

    [Fact]
    public void A_link_to_a_bar_filtered_off_the_chart_is_dropped_with_it()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "beta") }));

        Assert.Single(view.FindAll(".roadmap-timeline__link"));

        view.Find("[data-testid='rm-filter-tag'] input").Focus();
        view.FindAll("[data-testid='rm-filter-tag'] [role='option']")
            .Single(option => option.TextContent == "design")
            .Click();

        Assert.Equal(["alpha"], DrawnBars(view));
        Assert.Empty(view.FindAll("[data-testid='rm-links']"));
    }

    [Fact]
    public void A_milestone_can_be_either_end_of_a_dependency()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "launch"), new("launch", "gamma") }));

        view.Find("[data-testid='rm-milestone-launch']");

        Assert.Equal(2, view.FindAll(".roadmap-timeline__link").Count);
    }

    [Fact]
    public void Pointing_at_a_bar_traces_its_arrows_and_what_is_at_their_other_ends()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "beta"), new("gamma", "launch") }));

        Assert.Empty(view.FindAll(".roadmap-timeline__links--tracing"));

        view.Find("[data-testid='rm-bar-beta']").PointerEnter();

        // Only the arrow beta is an end of stands out; the other one recedes, and
        // the bar at the far end says it is the one being pointed at.
        view.Find(".roadmap-timeline__links--tracing");
        var traced = Assert.Single(view.FindAll(".roadmap-timeline__link--traced"));
        Assert.Equal(2, view.FindAll(".roadmap-timeline__link").Count);
        Assert.Contains("traced", traced.GetAttribute("marker-end")!, StringComparison.Ordinal);
        Assert.Contains("roadmap-bar--related", view.Find("[data-testid='rm-bar-alpha']").ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("roadmap-bar--related", view.Find("[data-testid='rm-bar-gamma']").ClassName, StringComparison.Ordinal);

        view.Find("[data-testid='rm-bar-beta']").PointerLeave();

        Assert.Empty(view.FindAll(".roadmap-timeline__links--tracing"));
        Assert.Empty(view.FindAll(".roadmap-timeline__link--traced"));
        Assert.Empty(view.FindAll(".roadmap-bar--related"));
    }

    [Fact]
    public void Focusing_a_milestone_traces_its_arrows_the_way_a_pointer_does()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "launch"), new("beta", "gamma") }));

        view.Find("[data-testid='rm-milestone-launch']").FocusIn();

        Assert.Single(view.FindAll(".roadmap-timeline__link--traced"));
        Assert.Contains("roadmap-bar--related", view.Find("[data-testid='rm-bar-alpha']").ClassName, StringComparison.Ordinal);

        view.Find("[data-testid='rm-milestone-launch']").FocusOut();

        Assert.Empty(view.FindAll(".roadmap-timeline__link--traced"));
    }

    [Fact]
    public void Pointing_at_something_with_no_arrows_dims_nothing()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.Links,
            new RoadmapLink[] { new("alpha", "beta") }));

        view.Find("[data-testid='rm-bar-gamma']").PointerEnter();

        // Fading every arrow because the pointer crossed an unrelated bar would
        // make the chart flicker for nothing.
        Assert.Empty(view.FindAll(".roadmap-timeline__links--tracing"));
    }

    /// <summary>Alpha and beta are the two parts of one piece of work, in two rows;
    /// gamma is the whole of its own. The key is deliberately unlike either bar id, so
    /// a timeline that read meaning into ids would fail here.</summary>
    private static readonly IReadOnlyList<RoadmapBar> SplitWork =
    [
        Work[0] with { PartOf = "shared work", PartIndex = 1, PartCount = 2 },
        Work[1] with { PartOf = "shared work", PartIndex = 2, PartCount = 2 },
        Work[2]
    ];

    [Fact]
    public void A_bar_that_is_one_of_several_parts_carries_a_chip_saying_which_and_a_whole_bar_none()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars: SplitWork);

        var chip = view.Find("[data-testid='rm-bar-alpha-part']");
        Assert.Equal("1/2", chip.TextContent);
        Assert.Equal("2/2", view.Find("[data-testid='rm-bar-beta-part']").TextContent);

        // Hidden from a screen reader: the host says the part in words in the detail.
        Assert.Equal("true", chip.GetAttribute("aria-hidden"));

        // Inside the bar, straight after the title, so a clipped title still has it.
        Assert.Equal("roadmap-bar__title", chip.PreviousElementSibling?.ClassName);

        Assert.Empty(view.FindAll("[data-testid='rm-bar-gamma-part']"));
    }

    [Fact]
    public void A_warning_in_words_reads_its_words_on_a_pill_and_any_other_warning_the_glyph()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars:
        [
            Work[0] with { Warning = "At risk", WarningInWords = true },
            Work[1] with { Warning = "Bank sample files missing" },
            Work[2],
        ]);

        var words = view.Find("[data-testid='rm-bar-alpha-warning']");
        Assert.Equal("At risk", words.TextContent);
        Assert.Equal("At risk", words.GetAttribute("title"));
        Assert.Contains("roadmap-bar__warning--words", words.ClassList);
        Assert.Equal("true", words.GetAttribute("aria-hidden"));

        var glyph = view.Find("[data-testid='rm-bar-beta-warning']");
        Assert.Equal("⚠︎", glyph.TextContent);
        Assert.Equal("Bank sample files missing", glyph.GetAttribute("title"));
        Assert.DoesNotContain("roadmap-bar__warning--words", glyph.ClassList);

        Assert.Empty(view.FindAll("[data-testid='rm-bar-gamma-warning']"));
    }

    [Fact]
    public void A_part_count_of_one_draws_no_chip_even_with_a_key()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars: [Work[0] with { PartOf = "alone" }, Work[1], Work[2]]);

        Assert.Empty(view.FindAll(".roadmap-bar__part"));
    }

    [Fact]
    public void Pointing_at_one_part_marks_its_siblings_and_nothing_else()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars: SplitWork);

        Assert.Empty(view.FindAll(".roadmap-bar--sibling"));

        view.Find("[data-testid='rm-bar-alpha']").PointerEnter();

        // The other part, in its own row; never the traced part itself, and never a
        // bar that only happens to sit near it.
        Assert.Contains("roadmap-bar--sibling", view.Find("[data-testid='rm-bar-beta']").ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("roadmap-bar--sibling", view.Find("[data-testid='rm-bar-alpha']").ClassName, StringComparison.Ordinal);
        Assert.DoesNotContain("roadmap-bar--sibling", view.Find("[data-testid='rm-bar-gamma']").ClassName, StringComparison.Ordinal);

        // A sibling is not an arrow's far end: with no links, nothing is related.
        Assert.Empty(view.FindAll(".roadmap-bar--related"));

        view.Find("[data-testid='rm-bar-alpha']").PointerLeave();

        Assert.Empty(view.FindAll(".roadmap-bar--sibling"));
    }

    [Fact]
    public void Focusing_one_part_marks_its_siblings_the_way_a_pointer_does()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars: SplitWork);

        view.Find("[data-testid='rm-bar-beta']").FocusIn();

        Assert.Contains("roadmap-bar--sibling", view.Find("[data-testid='rm-bar-alpha']").ClassName, StringComparison.Ordinal);

        view.Find("[data-testid='rm-bar-beta']").FocusOut();

        Assert.Empty(view.FindAll(".roadmap-bar--sibling"));
    }

    [Fact]
    public void Pointing_at_a_whole_bar_marks_no_siblings()
    {
        using var context = new BunitContext();

        var view = Chart(context, bars: SplitWork);

        view.Find("[data-testid='rm-bar-gamma']").PointerEnter();

        Assert.Empty(view.FindAll(".roadmap-bar--sibling"));
    }

    [Fact]
    public void The_badge_on_a_bar_counts_the_arrows_that_were_actually_drawn()
    {
        using var context = new BunitContext();

        // Zoomed in far enough that each bar holds its badge (RoadmapTimelineBar.BadgeRoomRem).
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.QuarterWidth, 64)
            .Add(timeline => timeline.Links,
                new RoadmapLink[] { new("alpha", "beta"), new("gamma", "beta"), new("ghost", "beta"), new("beta", "phantom") }));

        // Four links touch beta and two of them name nothing. The badge and the
        // arrows on screen are the same count, because a reader who sees "4" and
        // can find two lines has been told the chart is missing two.
        Assert.Equal(2, view.FindAll(".roadmap-timeline__link").Count);
        Assert.Equal("2", view.Find("[data-testid='rm-bar-beta'] .roadmap-bar__badge").TextContent);
        Assert.Contains("2 dependencies", view.Find("[data-testid='rm-bar-beta']").TextContent, StringComparison.Ordinal);

        // Arrows leaving a bar count as well as arriving ones: alpha, which waits on
        // nothing, still has the one it starts.
        Assert.Equal("1", view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__badge").TextContent);
        Assert.Contains("1 dependency", view.Find("[data-testid='rm-bar-alpha']").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1.0, 2, 1)]
    [InlineData(0.9, 3, 2)]
    public void A_link_with_room_in_front_of_it_is_an_elbow_and_one_without_is_a_detour(
        double endX, int alongs, int downs)
    {
        // Which of the two shapes is drawn is itself information: the detour is
        // the reader's cue that the dependent work starts before the thing it
        // waits for finishes. Counted as commands rather than compared as text,
        // because the coordinates are free to be tuned and the shape is not.
        var path = new RoadmapGeometry(Q1).LinkPath(0, 0, endX, 0);

        Assert.Equal(alongs, path.Count(command => command == 'H'));
        Assert.Equal(downs, path.Count(command => command == 'V'));
    }

    [Fact]
    public void A_link_doubling_back_along_one_row_is_routed_under_the_bar_not_through_it()
    {
        var geometry = new RoadmapGeometry(Q1);
        var centre = geometry.RowCenter(0);

        var path = geometry.LinkPath(10, centre, 2, centre);
        var channel = double.Parse(path.Split(' ')[6], CultureInfo.InvariantCulture);

        // Below the bar's centre line, still inside the row: a return line drawn
        // across the bar itself would read as a strikethrough.
        Assert.True(channel > centre);
        Assert.True(channel < geometry.RowHeightRem);
    }

    // --- The keyboard half of a drag ------------------------------------------

    [Fact]
    public void Space_picks_a_bar_up_and_says_so()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Contains("Grabbed Alpha", Announcement(view), StringComparison.Ordinal);
        Assert.Contains("roadmap-bar--grabbed", view.Find("[data-testid='rm-bar-alpha']").ClassName!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_click_that_follows_a_space_grab_does_not_open_the_bar()
    {
        using var context = new BunitContext();

        var opened = new List<string>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnBarSelected, id => opened.Add(id)));

        // The browser turns a Space on a button into a click on keyup, after the
        // keydown that grabbed the bar.
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Empty(opened);
        Assert.Contains("roadmap-bar--grabbed", view.Find("[data-testid='rm-bar-alpha']").ClassName!, StringComparison.Ordinal);

        // Once it is put down, a click opens it again.
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Click();

        Assert.Equal(["alpha"], opened);
    }

    // --- A locked bar whose end can still be resized ---------------------------

    private static readonly IReadOnlyList<RoadmapBar> InFlight =
    [
        new("alpha", "build", "Alpha", On(1, 5), On(1, 16), Locked: true, EndResizable: true),
        new("beta", "ship", "Beta", On(1, 19), On(1, 30), Locked: true)
    ];

    [Fact]
    public void A_locked_bar_that_offers_its_end_draws_the_end_grip_only()
    {
        using var context = new BunitContext();

        var view = Chart(context, InFlight);

        var alpha = view.Find("[data-testid='rm-bar-alpha']");
        Assert.Equal("true", alpha.GetAttribute("data-roadmap-end-resizable"));
        Assert.Single(alpha.QuerySelectorAll("[data-roadmap-grip='end']"));
        Assert.Empty(alpha.QuerySelectorAll("[data-roadmap-grip='start']"));

        var beta = view.Find("[data-testid='rm-bar-beta']");
        Assert.Equal("false", beta.GetAttribute("data-roadmap-end-resizable"));
        Assert.Empty(beta.QuerySelectorAll("[data-roadmap-grip='end']"));
    }

    [Fact]
    public void An_end_resizable_bar_is_not_offered_its_end_when_resizing_is_off()
    {
        using var context = new BunitContext();

        var view = Chart(context, InFlight, extra: parameters => parameters.Add(timeline => timeline.AllowResize, false));

        Assert.Empty(view.FindAll("[data-roadmap-grip='end']"));
    }

    [Fact]
    public void Shift_and_an_arrow_moves_the_end_of_a_locked_bar_that_offers_it()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, InFlight, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        Assert.Contains("start is fixed", Announcement(view), StringComparison.OrdinalIgnoreCase);

        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight", ShiftKey = true });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.NotNull(reported);
        Assert.Equal("alpha", reported.BarId);
        Assert.Equal(RoadmapDrag.ResizeEnd, reported.Kind);
        Assert.Equal(On(1, 5), reported.Start);
        Assert.True(reported.End > On(1, 16));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void Moving_and_start_resizing_are_refused_on_a_locked_bar_that_offers_its_end(bool shift, bool alt)
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, InFlight, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight", ShiftKey = shift, AltKey = alt });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Null(reported);
    }

    [Fact]
    public void A_plain_locked_bar_still_cannot_be_grabbed_by_the_keyboard()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, InFlight, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-beta'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight", ShiftKey = true });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Null(reported);
    }

    [Fact]
    public async Task A_pointer_drag_of_the_end_grip_reports_the_end_and_a_drag_of_the_body_reports_nothing()
    {
        using var context = new BunitContext();
        var reported = new List<RoadmapChange>();

        var view = Chart(context, InFlight, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported.Add(change)));

        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "move"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        await view.InvokeAsync(() => view.Instance.DragCommit());
        Assert.Empty(reported);

        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "start"));
        await view.InvokeAsync(() => view.Instance.DragPreview(-1, 0));
        await view.InvokeAsync(() => view.Instance.DragCommit());
        Assert.Empty(reported);

        await view.InvokeAsync(() => view.Instance.DragBegin("alpha", "end"));
        await view.InvokeAsync(() => view.Instance.DragPreview(2, 0));
        await view.InvokeAsync(() => view.Instance.DragCommit());

        var change = Assert.Single(reported);
        Assert.Equal(RoadmapDrag.ResizeEnd, change.Kind);
        Assert.Equal(On(1, 5), change.Start);
        Assert.True(change.End > On(1, 16));
    }

    [Theory]
    [InlineData(RoadmapDrag.Move)]
    [InlineData(RoadmapDrag.ResizeStart)]
    public void An_end_resizable_locked_bar_refuses_every_gesture_but_the_end(RoadmapDrag kind)
    {
        var bar = new RoadmapBar("alpha", "build", "Alpha", On(1, 5), On(1, 16), Locked: true, EndResizable: true);

        Assert.Null(RoadmapChange.For(bar, kind, 3, "ship", DayOfWeek.Monday));
        Assert.NotNull(RoadmapChange.For(bar, RoadmapDrag.ResizeEnd, 3, "ship", DayOfWeek.Monday));
    }

    [Fact]
    public void An_arrow_key_then_space_drops_the_bar_a_week_later()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.NotNull(reported);
        Assert.Equal("alpha", reported.BarId);
        Assert.Equal("build", reported.RowId);
        Assert.Equal(On(1, 12), reported.Start);
        Assert.Equal(On(1, 23), reported.End);
        Assert.Equal(RoadmapDrag.Move, reported.Kind);
        Assert.Contains("Dropped Alpha", Announcement(view), StringComparison.Ordinal);
    }

    /// <summary>A bar that is one part of something larger lands that larger thing somewhere
    /// else than its own dates; the host says where, and that is what is read out.</summary>
    [Fact]
    public void A_drop_is_announced_at_the_dates_the_host_says_it_lands_on()
    {
        using var context = new BunitContext();
        RoadmapChange? asked = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.DroppedAt,
            (Func<RoadmapChange, (DateOnly Start, DateOnly End)>)(change =>
            {
                asked = change;
                return (On(1, 5), On(2, 27));
            })));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.NotNull(asked);
        Assert.Equal(On(1, 12), asked.Start);
        Assert.Equal(
            $"Dropped Alpha at {On(1, 5).ToString("d MMM yyyy", CultureInfo.CurrentCulture)} to {On(2, 27).ToString("d MMM yyyy", CultureInfo.CurrentCulture)}.",
            Announcement(view));
    }

    [Fact]
    public void Escape_puts_the_bar_back_and_tells_the_host_nothing()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");
        var before = view.Find("[data-testid='rm-bar-alpha']").GetAttribute("style");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        bar.KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Null(reported);
        Assert.Contains("Move cancelled", Announcement(view), StringComparison.Ordinal);
        Assert.Equal(before, view.Find("[data-testid='rm-bar-alpha']").GetAttribute("style"));
    }

    [Fact]
    public void A_bar_walked_onto_another_row_of_bars_arrives_with_its_dates_untouched()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.NotNull(reported);
        Assert.Equal("ship", reported.RowId);
        Assert.Equal(On(1, 5), reported.Start);
        Assert.Equal(On(1, 16), reported.End);
    }

    [Fact]
    public void A_bar_walked_onto_a_milestones_row_is_refused_rather_than_quietly_undone()
    {
        using var context = new BunitContext();
        RoadmapChange? reported = null;

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.OnBarChanged,
            (RoadmapChange change) => reported = change));

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        // Said while the bar is still in the air, and it has not moved: the
        // reader is told they cannot, rather than allowed to drop it there and
        // watch it spring back.
        Assert.Contains("milestones", Announcement(view), StringComparison.Ordinal);
        view.Find("[data-testid='rm-row-build'] [data-testid='rm-bar-alpha']");

        bar.KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Null(reported);
    }

    // --- Where the focus ring goes when the bar changes row -------------------
    //
    // A bar is drawn inside its row's element, so moving it to another row makes
    // a new button and throws the old one, focus and all, away. The browser drops
    // the focus to <body>, and the reader's next Space goes nowhere. Each test
    // below reads the rendered chart at the moment focus is asked for: asking
    // before the render lands would focus a button that is about to be discarded.

    [Fact]
    public void A_grabbed_bar_walked_onto_another_row_takes_the_focus_ring_with_it()
    {
        using var context = new BunitContext();
        var runtime = new FocusRecordingRuntime();
        context.Services.AddSingleton<IJSRuntime>(runtime);

        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, Plan)
            .Add(timeline => timeline.Bars, Work)
            .Add(timeline => timeline.Window, Q1)
            .Add(timeline => timeline.TestId, "rm"));
        runtime.Chart = id => view.FindAll($"[id='{id}']").SingleOrDefault();

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        var focused = Assert.Single(runtime.Focused);
        Assert.Equal(view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").Id, focused.Id);
        Assert.Equal("ship", focused.Row);

        // And the bar is still in hand: the Space that follows reaches it and drops it.
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });

        Assert.Contains("Dropped Alpha", Announcement(view), StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_leaves_the_bar_on_its_row_does_not_move_the_focus()
    {
        using var context = new BunitContext();
        var runtime = new FocusRecordingRuntime();
        context.Services.AddSingleton<IJSRuntime>(runtime);

        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, Plan)
            .Add(timeline => timeline.Bars, Work)
            .Add(timeline => timeline.Window, Q1)
            .Add(timeline => timeline.TestId, "rm"));
        runtime.Chart = id => view.FindAll($"[id='{id}']").SingleOrDefault();

        var bar = view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body");
        bar.KeyDown(new KeyboardEventArgs { Key = " " });
        bar.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Empty(runtime.Focused);
    }

    [Fact]
    public void Escape_after_a_row_change_brings_the_focus_back_to_the_row_it_started_on()
    {
        using var context = new BunitContext();
        var runtime = new FocusRecordingRuntime();
        context.Services.AddSingleton<IJSRuntime>(runtime);

        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, Plan)
            .Add(timeline => timeline.Bars, Work)
            .Add(timeline => timeline.Window, Q1)
            .Add(timeline => timeline.TestId, "rm"));
        runtime.Chart = id => view.FindAll($"[id='{id}']").SingleOrDefault();

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal("build", runtime.Focused[^1].Row);
    }

    [Fact]
    public void A_bar_dropped_on_another_row_is_focused_where_the_host_put_it()
    {
        using var context = new BunitContext();
        var runtime = new FocusRecordingRuntime();
        context.Services.AddSingleton<IJSRuntime>(runtime);

        var view = context.Render<RoadmapHostHarness>(parameters => parameters
            .Add(host => host.Groups, Plan)
            .Add(host => host.Bars, Work)
            .Add(host => host.Window, Q1));
        runtime.Chart = id => view.FindAll($"[id='{id}']").SingleOrDefault();

        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        view.Find("[data-testid='rm-bar-alpha'] .roadmap-bar__body").KeyDown(new KeyboardEventArgs { Key = " " });

        // Applied by the host, so the bar now lives on "ship" for good — and the
        // last focus request was made once that was on screen.
        view.Find("[data-testid='rm-row-ship'] [data-testid='rm-bar-alpha']");
        Assert.Equal("ship", runtime.Focused[^1].Row);
    }

    /// <summary>
    /// Answers every call the chart makes, and for each <c>backlogFocus</c> notes
    /// which row the named button was in on the rendered chart at that moment —
    /// null when no such button was drawn. Only that is worth recording: whether
    /// focus was asked for is not the bug, when it was asked for is.
    /// </summary>
    private sealed class FocusRecordingRuntime : IJSRuntime
    {
        // The log is its own object: a call the runtime makes on itself reads to the
        // Blazor analyzers as a script call (BL0016), which a fake's bookkeeping is not.
        private readonly FocusLog _log = new();

        public Func<string, AngleSharp.Dom.IElement?>? Chart
        {
            get => _log.Chart;
            set => _log.Chart = value;
        }

        public List<(string Id, string? Row)> Focused => _log.Focused;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            _log.Record(identifier, args);
            return ValueTask.FromResult(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            _log.Record(identifier, args);
            return ValueTask.FromResult(default(TValue)!);
        }
    }

    private sealed class FocusLog
    {
        public Func<string, AngleSharp.Dom.IElement?>? Chart { get; set; }

        public List<(string Id, string? Row)> Focused { get; } = [];

        public void Record(string identifier, object?[]? args)
        {
            if (identifier == "backlogFocus" && args is [string id, ..])
            {
                var row = Chart?.Invoke(id)?.Closest("[data-roadmap-row]")?.GetAttribute("data-roadmap-row");

                Focused.Add((id, row));
            }
        }
    }

    // --- What the timeline declines to invent ---------------------------------

    [Fact]
    public void A_plan_with_no_groups_says_so_instead_of_ruling_an_empty_grid()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var view = context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.Groups, Array.Empty<RoadmapGroup>())
            .Add(timeline => timeline.Bars, Work)
            .Add(timeline => timeline.Window, Q1)
            .Add(timeline => timeline.EmptyMessage, "Nothing planned.")
            .Add(timeline => timeline.TestId, "rm"));

        Assert.Equal("Nothing planned.", view.Find("[data-testid='rm-empty']").TextContent);
        Assert.Empty(view.FindAll(".roadmap-timeline__track"));
    }

    [Fact]
    public void A_milestone_filed_under_a_band_rules_that_band_alone_from_its_first_row_to_its_last()
    {
        using var context = new BunitContext();

        var view = Chart(context, milestones: [new RoadmapMilestone("target", "moments", "Target", On(1, 26), Bands: ["delivery"])]);

        // Delivery is rows 0 and 1, so the rule starts at the top and is two rows tall;
        // the dates band below it is not crossed.
        var style = view.Find("[data-testid='rm-milestone-rule-target-delivery']").GetAttribute("style")!;
        Assert.Contains("top: 0rem", style, StringComparison.Ordinal);
        Assert.Contains("height: 5.5rem", style, StringComparison.Ordinal);
        Assert.Empty(view.FindAll("[data-testid='rm-milestone-rule-target-dates']"));
        Assert.Empty(view.FindAll("[data-testid='rm-milestone-rule-target']"));

        // Its marker is drawn in the colour of its line.
        Assert.NotNull(view.Find(".roadmap-milestone--banded [data-testid='rm-milestone-target']"));
    }

    [Fact]
    public void A_milestone_filed_under_a_band_that_is_not_drawn_rules_nothing()
    {
        using var context = new BunitContext();

        var view = Chart(context, milestones: [new RoadmapMilestone("target", "moments", "Target", On(1, 26), Bands: ["elsewhere"])]);

        Assert.Empty(view.FindAll(".roadmap-timeline__milestone-rule"));
    }

    [Fact]
    public void A_group_s_colour_is_handed_over_as_it_stands_and_nothing_else_is_tinted()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        Assert.Contains(
            "--roadmap-group-color: #3366ff",
            view.Find("[data-testid='rm-row-build']").GetAttribute("style")!,
            StringComparison.Ordinal);

        // The group that named no colour gets none — not a seventh hue picked
        // for it. The library's palette guide forbids a second semantic palette,
        // which is exactly what choosing six separable band colours would be.
        Assert.DoesNotContain(
            "color",
            view.Find("[data-testid='rm-row-moments']").GetAttribute("style")!,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_group_label_carries_its_whole_name_for_when_the_rows_beside_it_are_too_short_to_show_it()
    {
        using var context = new BunitContext();

        var view = Chart(context);

        // The label is clipped to its rows' height so the sidebar stays level with
        // the track; the hover title is where a clipped name can still be read.
        var label = view.Find("[data-testid='rm-group-dates'] .roadmap-timeline__group-name");
        Assert.Equal("Dates", label.GetAttribute("title"));
        Assert.Equal("Dates", label.TextContent);
    }

    [Fact]
    public void A_bar_is_drawn_from_its_dates_and_from_nothing_else()
    {
        using var context = new BunitContext();

        var view = Chart(context, extra: parameters => parameters.Add(
            timeline => timeline.QuarterWidth,
            RoadmapWindow.NominalQuarterDays));

        // A day to the rem: Alpha starts four days into the window and runs
        // twelve of them.
        Assert.Equal("left: 4rem; width: 12rem", view.Find("[data-testid='rm-bar-alpha']").GetAttribute("style"));
    }

    [Fact]
    public void A_shade_the_stylesheet_does_not_define_falls_back_to_one_it_does()
    {
        using var context = new BunitContext();

        var view = Chart(context, [new RoadmapBar("solo", "build", "Solo", On(1, 5), On(1, 16), Shade: 9)]);

        // The whole class list, deliberately: a bar's appearance is its group's
        // colour and a shade step of it, and an out-of-range shade lands on the
        // lightest defined step rather than on a class nothing styles.
        Assert.Equal("roadmap-bar roadmap-bar--shade-3", view.Find("[data-testid='rm-bar-solo']").ClassName);
    }

    [Fact]
    public void Bars_offer_no_dependency_handle_unless_the_host_takes_links()
    {
        using var context = new BunitContext();
        var view = Chart(context);

        Assert.Empty(view.FindAll("[data-roadmap-grip='link']"));
    }

    [Fact]
    public async Task Dropping_the_handle_on_a_bar_or_a_milestone_proposes_that_it_waits()
    {
        using var context = new BunitContext();
        var proposed = new List<RoadmapLink>();
        var view = Chart(context, extra: parameters => parameters
            .Add(timeline => timeline.OnLinkCreated, (RoadmapLink link) => proposed.Add(link)));

        Assert.Equal(3, view.FindAll("[data-roadmap-grip='link']").Count);

        await view.InvokeAsync(() => view.Instance.LinkCommit("alpha", "beta"));
        await view.InvokeAsync(() => view.Instance.LinkCommit("alpha", "launch"));

        // Onto itself, or onto something the chart never drew, says nothing.
        await view.InvokeAsync(() => view.Instance.LinkCommit("alpha", "alpha"));
        await view.InvokeAsync(() => view.Instance.LinkCommit("alpha", "nowhere"));

        Assert.Equal([new RoadmapLink("alpha", "beta"), new RoadmapLink("alpha", "launch")], proposed);

        // Proposed, not drawn: the arrow is the host's to hand back.
        Assert.Empty(view.FindAll(".roadmap-timeline__link"));
    }
}
