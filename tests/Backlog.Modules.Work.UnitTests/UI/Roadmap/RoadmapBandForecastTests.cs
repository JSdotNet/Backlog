using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.UI.Roadmap;
using Backlog.UI.Components.Roadmap;

using Bunit;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The plan scenarios of <c>.devbook/domain/work/requirements.plan.md</c> that read a plan
/// off its work, through the band: forecasting work in flight, looking back at finished
/// plans, placing a plan in time, and the overdue alert. Over the real stored plan and the
/// real backlog the module gathers from, in this test's own temp folder, so what is drawn
/// is what the stored tasks and plan make. The band is opened on Monday 12 October 2026
/// unless a test says otherwise, on the default working week.
/// </summary>
public sealed class RoadmapBandForecastTests : RoadmapBandHarness
{
    private static readonly DateOnly Monday12 = October(12);

    private static DateOnly October(int day) => new(2026, 10, day);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // --- Arranging ---------------------------------------------------------------------

    /// <summary>Writes tasks into the real backlog, each <c>repo:</c> resolved against the
    /// configured repositories the way the Tasks side files them.</summary>
    private async Task TasksAsync(string tasks)
    {
        var entries = TasksTestHost.EntriesFor(TasksTestHost.RepositoryFor(Settings), new ConfiguredRepositories(RepositorySettings));
        var written = await entries.ImportPlanAsync(tasks, cancellationToken: Cancellation);
        Assert.True(written is not (Error or Failure), (written.Value as Error?)?.Message ?? (written.Value as Failure)?.Error.Message);
    }

    /// <summary>Lays plans out the way an import does.</summary>
    private async Task ImportAsync(params PlanImportEntryDto[] entries)
    {
        var imported = await Planning.ImportPlanItemsAsync(entries, cancellationToken: Cancellation);
        Assert.IsNotType<Error>(imported.Value);
    }

    /// <summary>A plan the person placed by hand over <paramref name="start"/> to
    /// <paramref name="end"/>, gathering the tasks tagged <c>+<paramref name="tag"/></c>.</summary>
    private async Task<RoadmapItemDto> PlacedByHandAsync(string tag, DateOnly start, DateOnly end, params string[] repositories)
    {
        var added = await Planning.AddItemAsync(
            "Plan " + tag,
            start,
            end,
            repositoryAliases: repositories,
            tag: tag,
            cancellationToken: Cancellation);
        return Assert.IsType<Ok<RoadmapItemDto>>(added.Value).Value;
    }

    private async Task<RoadmapItemDto> StoredAsync(string tag) =>
        Assert.Single((await Planning.GetPlanAsync(Cancellation)).Items, item => item.Tag == tag);

    private static IRenderedComponent<RoadmapBand> OpenedOn(BunitContext context, DateOnly today)
    {
        var band = context.Render<RoadmapBand>(parameters => parameters.Add(component => component.Today, today));
        band.WaitForElement("[data-testid='roadmap-timeline']");
        return band;
    }

    private static IRenderedComponent<RoadmapTimeline> Timeline(IRenderedComponent<RoadmapBand> band) =>
        band.FindComponent<RoadmapTimeline>();

    /// <summary>The one bar of <paramref name="item"/> in <paramref name="alias"/>'s band.</summary>
    private static RoadmapBar BarIn(IRenderedComponent<RoadmapBand> band, Guid item, string alias) =>
        Assert.Single(
            Timeline(band).Instance.Bars,
            bar => RoadmapPlanView.NodeIdOf(bar.Id) == item && bar.RowId.StartsWith($"{alias}::", StringComparison.Ordinal));

    private static IReadOnlyList<RoadmapBar> BarsOf(IRenderedComponent<RoadmapBand> band, Guid item) =>
        [.. Timeline(band).Instance.Bars.Where(bar => RoadmapPlanView.NodeIdOf(bar.Id) == item)];

    /// <summary>The bar as drawn: its outer element, which carries its style classes.</summary>
    private static AngleSharp.Dom.IElement Drawn(IRenderedComponent<RoadmapBand> band, RoadmapBar bar) =>
        band.FindAll("[data-roadmap-bar]").Single(element => element.GetAttribute("data-roadmap-bar") == bar.Id);

    private static bool DrawnDone(IRenderedComponent<RoadmapBand> band, RoadmapBar bar) =>
        Drawn(band, bar).ClassList.Contains("roadmap-bar--done");

    /// <summary>A pointer gesture on a bar as the timeline's script reports it: taken hold
    /// of by <paramref name="grip"/>, carried <paramref name="steps"/> columns, let go.</summary>
    private static async Task DragAsync(IRenderedComponent<RoadmapBand> band, RoadmapBar bar, string grip, int steps)
    {
        var timeline = Timeline(band);
        await band.InvokeAsync(() =>
        {
            timeline.Instance.DragBegin(bar.Id, grip);
            timeline.Instance.DragPreview(steps, 0);
        });
        await band.InvokeAsync(timeline.Instance.DragCommit);
    }

    // --- Looking back at finished plans -------------------------------------------------

    [Fact]
    public async Task A_plan_that_finished_early()
    {
        // Given a plan planned to end on Friday 30 October whose tasks ran from Monday 5 to
        // Thursday 8 October
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("early", October(5), October(30), "app");
        await TasksAsync(
            "# One\n`task` `+early` `effort:3` `repo:app` `!done` `started:2026-10-05` `completed:2026-10-06`\n\n"
            + "# Two\n`task` `+early` `effort:3` `repo:app` `!done` `started:2026-10-06` `completed:2026-10-08`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then its bar runs from Monday 5 to Thursday 8 October
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, plan.Id, "app");
            Assert.Equal((October(5), October(8)), (bar.Start, bar.End));
        });
    }

    [Fact]
    public async Task No_completion_is_known()
    {
        // Given a plan planned to end on Friday 30 October, whose tasks were all done with
        // no completion day recorded
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("unticked", October(5), October(30), "app");
        await TasksAsync(
            "# One\n`task` `+unticked` `effort:3` `repo:app` `!done` `started:2026-10-05`\n\n"
            + "# Two\n`task` `+unticked` `effort:3` `repo:app` `!done` `started:2026-10-06`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then its bar ends on Monday 12 October
        band.WaitForAssertion(() => Assert.Equal(Monday12, BarIn(band, plan.Id, "app").End));
    }

    [Fact]
    public async Task Dragging_a_finished_plan()
    {
        // Given a plan whose tasks are all done
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("finished", October(5), October(30), "app");
        await TasksAsync("# One\n`task` `+finished` `effort:3` `repo:app` `!done` `started:2026-10-05` `completed:2026-10-08`\n");

        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() => Assert.Equal(October(8), BarIn(band, plan.Id, "app").End));

        // When the person drags its bar
        await DragAsync(band, BarIn(band, plan.Id, "app"), "move", 1);

        // Then the bar stays where its work ran
        var bar = BarIn(band, plan.Id, "app");
        Assert.Equal((October(5), October(8)), (bar.Start, bar.End));
        var stored = await StoredAsync("finished");
        Assert.Equal((October(5), October(30)), (stored.Start, stored.End));
    }

    [Fact]
    public async Task Opening_a_plan_in_flight()
    {
        // Given a plan some of whose tasks are done and some open
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("flight", October(5), October(30), "app");
        await TasksAsync(
            "# One\n`task` `+flight` `effort:3` `repo:app` `!done` `started:2026-10-05` `completed:2026-10-06`\n\n"
            + "# Two\n`task` `+flight` `effort:3` `repo:app` `!in-progress` `started:2026-10-07`\n");

        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() => Assert.True(BarIn(band, plan.Id, "app").Locked));

        // When the person opens it and changes its title
        Drawn(band, BarIn(band, plan.Id, "app")).QuerySelector(".roadmap-bar__body")!.Click();
        band.WaitForElement("[data-testid=\"roadmap-editor-title\"] input").Input("Renamed in flight");
        band.Find("[data-testid=\"roadmap-editor-save\"]").Click();
        band.WaitForAssertion(() => Assert.Empty(band.FindAll("[data-testid=\"roadmap-editor\"]")));

        // Then the stored item carries the new title
        Assert.Equal("Renamed in flight", (await StoredAsync("flight")).Title);
    }

    // --- Forecasting work in flight -----------------------------------------------------

    /// <summary>A plan under <c>finance</c> and <c>fincent</c>: an own task in each, and
    /// three 2-point tasks filed under both, open.</summary>
    private async Task<RoadmapItemDto> SharedPlanAsync(string financeOwn, string fincentOwn)
    {
        Configure("JSdotNet/Finance", "JSdotNet/Fincent");
        await TasksAsync(
            $"# Finance own\n`task` `+shared` `effort:2` `repo:finance` {financeOwn}\n\n"
            + $"# Fincent own\n`task` `+shared` `effort:6` `repo:fincent` {fincentOwn}\n\n"
            + "# Shared one\n`task` `+shared` `effort:2` `repo:finance` `repo:fincent`\n\n"
            + "# Shared two\n`task` `+shared` `effort:2` `repo:finance` `repo:fincent`\n\n"
            + "# Shared three\n`task` `+shared` `effort:2` `repo:finance` `repo:fincent`\n");
        await ImportAsync(new PlanImportEntryDto("Shared plan", "shared", RepositoryAliases: ["finance", "fincent"]));
        return await StoredAsync("shared");
    }

    private const string RanFifthToSixth = "`!done` `started:2026-10-05` `completed:2026-10-06`";

    [Fact]
    public async Task A_finished_plan_looking_back()
    {
        // Given a plan whose tasks were all done by Friday 9 October
        Configure("JSdotNet/App", "JSdotNet/Site");
        var plan = await PlacedByHandAsync("looked-back", October(5), October(9), "app", "site");
        await TasksAsync(
            "# One\n`task` `+looked-back` `effort:3` `repo:app` `!done` `started:2026-10-05` `completed:2026-10-07`\n\n"
            + "# Two\n`task` `+looked-back` `effort:3` `repo:site` `!done` `started:2026-10-07` `completed:2026-10-09`\n");

        // When the person scrolls the roadmap back to that week
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then each of its bars is drawn in the done style
        band.WaitForAssertion(() =>
        {
            var bars = BarsOf(band, plan.Id);
            Assert.Equal(2, bars.Count);
            Assert.All(bars, bar => Assert.True(DrawnDone(band, bar)));
        });
    }

    [Fact]
    public async Task A_repository_holding_none_of_the_plan_s_tasks()
    {
        // Given a plan filed under app and docs whose one task is filed under app alone and
        // is open
        Configure("JSdotNet/App", "JSdotNet/Docs");
        await TasksAsync("# One\n`task` `+app-docs` `effort:3` `repo:app`\n");
        await ImportAsync(new PlanImportEntryDto("App and docs", "app-docs", RepositoryAliases: ["app", "docs"]));
        var plan = await StoredAsync("app-docs");

        // When the roadmap draws the plan on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then neither app's bar nor docs's is drawn in the done style
        band.WaitForAssertion(() =>
        {
            Assert.False(DrawnDone(band, BarIn(band, plan.Id, "app")));
            Assert.False(DrawnDone(band, BarIn(band, plan.Id, "docs")));
        });
    }

    [Fact]
    public async Task Work_begun_before_a_hand_placed_window()
    {
        // Given a plan placed by hand from Monday 19 October, whose task in app was started
        // on Wednesday 7 October and is still open
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("early-start", October(19), October(23), "app");
        await TasksAsync("# One\n`task` `+early-start` `effort:3` `repo:app` `!in-progress` `started:2026-10-07`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then app's part starts on Wednesday 7 October
        band.WaitForAssertion(() => Assert.Equal(October(7), BarIn(band, plan.Id, "app").Start));
    }

    [Fact]
    public async Task Two_unsized_tasks()
    {
        // Given a part whose two open tasks registered no estimate, its repository at 2
        // points a week, nothing begun
        Configure("JSdotNet/App");
        Assert.Null(PaceFile.SetOwn(2m, "app"));
        await TasksAsync("# One\n`task` `+unsized` `repo:app`\n\n# Two\n`task` `+unsized` `repo:app`\n");
        await ImportAsync(new PlanImportEntryDto("Unsized", "unsized", RepositoryAliases: ["app"]));
        var plan = await StoredAsync("unsized");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then the part ends on Friday 16 October
        band.WaitForAssertion(() => Assert.Equal(October(16), BarIn(band, plan.Id, "app").End));
    }

    /// <summary>A plan in flight: its 7-point task in <c>app</c> begun today, and its
    /// 7-point task in <c>site</c> waiting on it, both at 7 points a week — forecast to end
    /// on Friday 16 October in <c>app</c> and Friday 23 October in <c>site</c>.</summary>
    private async Task<RoadmapItemDto> TwoPartsInFlightAsync()
    {
        Configure("JSdotNet/App", "JSdotNet/Site");
        await TasksAsync(
            "# One\n`task` `+two-parts` `id:one` `effort:7` `repo:app` `!in-progress` `started:2026-10-12`\n\n"
            + "# Two\n`task` `+two-parts` `id:two` `after:one` `effort:7` `repo:site`\n");
        await ImportAsync(new PlanImportEntryDto("Two parts", "two-parts", RepositoryAliases: ["app", "site"]));
        return await StoredAsync("two-parts");
    }

    [Fact]
    public async Task Pinning_a_plan_of_two_parts()
    {
        // Given a plan in flight forecast to end on Friday 16 October in app and Friday 23
        // in site
        var plan = await TwoPartsInFlightAsync();
        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() =>
        {
            Assert.Equal(October(16), BarIn(band, plan.Id, "app").End);
            Assert.Equal(October(23), BarIn(band, plan.Id, "site").End);
        });

        // When the person pins its end on Friday 30 October
        Assert.IsNotType<Error>((await Planning.PinItemEndAsync(plan.Id, October(30), Cancellation)).Value);

        // Then site's part ends on Friday 30 October
        // And app's still ends on Friday 16
        band.WaitForAssertion(() =>
        {
            Assert.Equal(October(30), BarIn(band, plan.Id, "site").End);
            Assert.Equal(October(16), BarIn(band, plan.Id, "app").End);
        });
    }

    [Fact]
    public async Task Pulling_the_first_part()
    {
        // Given the unpinned plan of the previous scenario
        var plan = await TwoPartsInFlightAsync();
        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() => Assert.Equal(October(23), BarIn(band, plan.Id, "site").End));

        // When the person pulls app's end from Friday 16 to Tuesday 20 October
        await DragAsync(band, BarIn(band, plan.Id, "app"), "end", 4);

        // Then the plan's end is pinned on Tuesday 27 October
        // And site's detail still shows its forecast end of Friday 23 October
        var stored = await StoredAsync("two-parts");
        Assert.True(stored.EndPinned);
        Assert.Equal(October(27), stored.End);
        band.WaitForAssertion(() =>
        {
            var site = BarIn(band, plan.Id, "site");
            Assert.Equal(October(27), site.End);
            Assert.Contains("Forecast: 23 Oct 2026", site.Detail, StringComparison.Ordinal);
        });
    }

    // --- Placing a plan in time ---------------------------------------------------------

    [Fact]
    public async Task A_task_filed_under_two_repositories_counts_in_both()
    {
        // Given one 8-point task is filed under app and site
        // And app is placed at 8 points a week and site at 4
        Configure("JSdotNet/App", "JSdotNet/Site");
        Assert.Null(PaceFile.SetOwn(8m, "app"));
        Assert.Null(PaceFile.SetOwn(4m, "site"));
        await TasksAsync("# One\n`task` `+both` `effort:8` `repo:app` `repo:site`\n");
        await ImportAsync(new PlanImportEntryDto("Both", "both", RepositoryAliases: ["app", "site"]));
        var plan = await StoredAsync("both");

        // When the roadmap lays the plan out
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then app's part runs 12 to 16 October
        // And site's runs 12 to 23 October
        band.WaitForAssertion(() =>
        {
            var app = BarIn(band, plan.Id, "app");
            var site = BarIn(band, plan.Id, "site");
            Assert.Equal((October(12), October(16)), (app.Start, app.End));
            Assert.Equal((October(12), October(23)), (site.Start, site.End));
        });
    }

    [Fact]
    public async Task A_finished_part_beside_an_open_one()
    {
        // Given a plan's own task in finance is done and in fincent is open
        // And shared tasks filed under both are still open
        Assert.Null(PaceFile.SetOwn(6m, "fincent"));
        var plan = await SharedPlanAsync(RanFifthToSixth, string.Empty);

        // When the roadmap draws the plan
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then only finance's bar is drawn in the done style
        // And both are locked
        band.WaitForAssertion(() =>
        {
            var finance = BarIn(band, plan.Id, "finance");
            var fincent = BarIn(band, plan.Id, "fincent");
            Assert.True(DrawnDone(band, finance));
            Assert.False(DrawnDone(band, fincent));
            Assert.True(finance.Locked);
            Assert.True(fincent.Locked);
        });
    }

    [Fact]
    public async Task A_band_whose_own_task_is_done_draws_finished_while_shared_tasks_stay_open()
    {
        // Given a plan's own finance task ran 5 to 6 October and is done
        // And its own fincent task and the shared tasks under both are open
        Assert.Null(PaceFile.SetOwn(6m, "fincent"));
        var plan = await SharedPlanAsync(RanFifthToSixth, string.Empty);

        // When the roadmap lays the plan out
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then finance's part is drawn finished over 5 to 6 October
        band.WaitForAssertion(() =>
        {
            var finance = BarIn(band, plan.Id, "finance");
            Assert.Equal((October(5), October(6)), (finance.Start, finance.End));
            Assert.True(DrawnDone(band, finance));
        });
    }

    [Fact]
    public async Task Shared_tasks_left_alone_count_where_own_work_ended_last()
    {
        // Given the plan of the previous scenario
        // And fincent's own task ran 7 to 8 October and is done
        Assert.Null(PaceFile.SetOwn(6m, "fincent"));
        var plan = await SharedPlanAsync(RanFifthToSixth, "`!done` `started:2026-10-07` `completed:2026-10-08`");

        // When the roadmap lays the plan out
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then fincent's band carries the 6 shared points from 7 to 16 October
        // And finance's part stays finished
        band.WaitForAssertion(() =>
        {
            var fincent = BarIn(band, plan.Id, "fincent");
            var finance = BarIn(band, plan.Id, "finance");
            Assert.Equal((October(7), October(16)), (fincent.Start, fincent.End));
            Assert.False(DrawnDone(band, fincent));
            Assert.Equal((October(5), October(6)), (finance.Start, finance.End));
            Assert.True(DrawnDone(band, finance));
        });
    }

    [Fact]
    public async Task Open_shared_tasks_count_where_own_work_is_still_open()
    {
        // Given that plan with fincent at 6 points a week
        // And fincent's own task is 6 points and its three shared tasks 2 each
        Assert.Null(PaceFile.SetOwn(6m, "fincent"));
        var plan = await SharedPlanAsync(RanFifthToSixth, string.Empty);

        // When the roadmap lays the plan out
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then fincent's band draws 12 points from Monday 12 to Friday 23 October
        band.WaitForAssertion(() =>
        {
            var fincent = BarIn(band, plan.Id, "fincent");
            Assert.Equal(12, fincent.TotalEffort);
            Assert.Equal((October(12), October(23)), (fincent.Start, fincent.End));
        });
    }

    [Fact]
    public async Task Waiting_on_a_plan_that_ends_on_a_Friday()
    {
        // Given a plan of 7 points at 7 points a week that waits on a plan ending on Friday
        // 9 October
        Configure("JSdotNet/App");
        await TasksAsync("# One\n`task` `+waiting` `effort:7` `repo:app`\n");
        await ImportAsync(
            new PlanImportEntryDto("First", "first", "first", ["app"], Start: October(5), Due: October(9)),
            new PlanImportEntryDto("Waiting", "waiting", "waiting", ["app"], After: ["first"]));
        var plan = await StoredAsync("waiting");

        // When the roadmap lays it out
        using var context = Context();
        var band = OpenedOn(context, October(5));

        // Then it runs from Monday 12 to Friday 16 October
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, plan.Id, "app");
            Assert.Equal((October(12), October(16)), (bar.Start, bar.End));
        });
    }

    [Fact]
    public async Task Documentation_named_no_task_filed()
    {
        // Given a plan filed under app and docs, running from Monday 12 to Friday 16
        // October, whose tasks are all filed under app
        Configure("JSdotNet/App", "JSdotNet/Docs");
        await TasksAsync("# One\n`task` `+named` `effort:7` `repo:app`\n");
        await ImportAsync(new PlanImportEntryDto("Named", "named", RepositoryAliases: ["app", "docs"]));
        var plan = await StoredAsync("named");

        // When the roadmap draws it
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then docs's band draws it from Monday 12 to Friday 16 October
        band.WaitForAssertion(() =>
        {
            Assert.Equal((October(12), October(16)), (BarIn(band, plan.Id, "app").Start, BarIn(band, plan.Id, "app").End));
            var docs = BarIn(band, plan.Id, "docs");
            Assert.Equal((October(12), October(16)), (docs.Start, docs.End));
        });
    }

    /// <summary>A plan running <paramref name="start"/> to <paramref name="end"/>, and an
    /// unstarted plan of 7 points sized by its effort that waits on it.</summary>
    private async Task<(RoadmapItemDto First, RoadmapItemDto Waiting)> WaitingOnAPlanAsync(DateOnly start, DateOnly end)
    {
        Configure("JSdotNet/App");
        await TasksAsync("# One\n`task` `+follows` `effort:7` `repo:app`\n");
        await ImportAsync(
            new PlanImportEntryDto("Leads", "leads", "leads", ["app"], Start: start, Due: end),
            new PlanImportEntryDto("Follows", "follows", "follows", ["app"], After: ["leads"]));
        return (await StoredAsync("leads"), await StoredAsync("follows"));
    }

    [Fact]
    public async Task The_plan_it_waits_on_moves_later()
    {
        // Given an unstarted plan of 7 points sized by its effort that waits on a plan
        // ending on Friday 16 October
        var (first, waiting) = await WaitingOnAPlanAsync(October(12), October(16));
        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() => Assert.Equal(October(16), BarIn(band, first.Id, "app").End));

        // When the person moves that plan to end on Friday 23 October
        await DragAsync(band, BarIn(band, first.Id, "app"), "move", 1);
        Assert.Equal(October(23), (await StoredAsync("leads")).End);

        // Then the waiting plan runs from Monday 26 to Friday 30 October
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, waiting.Id, "app");
            Assert.Equal((October(26), October(30)), (bar.Start, bar.End));
        });
    }

    [Fact]
    public async Task Waiting_work_placed_by_hand()
    {
        // Given the waiting plan was moved by hand to Monday 19 to Friday 23 October
        var (first, waiting) = await WaitingOnAPlanAsync(October(5), October(9));
        Assert.IsNotType<Error>((await Planning.RescheduleItemAsync(waiting.Id, October(19), October(23), cancellationToken: Cancellation)).Value);
        using var context = Context();
        var band = OpenedOn(context, Monday12);
        band.WaitForAssertion(() => Assert.Equal(October(9), BarIn(band, first.Id, "app").End));

        // When the plan it waits on moves to end on Friday 23 October
        await DragAsync(band, BarIn(band, first.Id, "app"), "move", 2);
        Assert.Equal(October(23), (await StoredAsync("leads")).End);

        // Then it keeps its dates
        // And the roadmap reports the contradiction
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, waiting.Id, "app");
            Assert.Equal((October(19), October(23)), (bar.Start, bar.End));
            Assert.Contains("starts before what it waits for has finished", bar.Detail, StringComparison.Ordinal);
        });
    }

    // --- Reading and rescheduling on a timeline -----------------------------------------

    [Fact]
    public async Task A_plan_left_open_past_its_window()
    {
        // Given a plan from Monday 5 to Friday 9 October with one open task
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("left-open", October(5), October(9), "app");
        await TasksAsync("# One\n`task` `+left-open` `effort:3` `repo:app`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then its bar has an error-red outline and a "!" chip
        // And its detail opens with "Overdue: ended 9 Oct 2026"
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, plan.Id, "app");
            var drawn = Drawn(band, bar);
            Assert.Contains("roadmap-bar--overdue", drawn.ClassList);
            Assert.Equal("!", drawn.QuerySelector(".roadmap-bar__overdue")?.TextContent);
            Assert.StartsWith("Overdue: ended 9 Oct 2026", bar.Detail, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_plan_whose_tasks_are_all_done()
    {
        // Given a plan placed by hand from Monday 5 to Friday 9 October whose one task was
        // done on Thursday 8 October
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("all-done", October(5), October(9), "app");
        await TasksAsync("# One\n`task` `+all-done` `effort:3` `repo:app` `!done` `started:2026-10-05` `completed:2026-10-08`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then its bar carries no overdue alert
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, plan.Id, "app");
            Assert.True(DrawnDone(band, bar));
            AssertNoOverdueAlert(band, bar);
        });
    }

    [Fact]
    public async Task A_plan_still_inside_its_window()
    {
        // Given a plan placed by hand from Monday 12 to Friday 16 October with one open task
        Configure("JSdotNet/App");
        var plan = await PlacedByHandAsync("inside", October(12), October(16), "app");
        await TasksAsync("# One\n`task` `+inside` `effort:3` `repo:app`\n");

        // When the roadmap draws it on Monday 12 October
        using var context = Context();
        var band = OpenedOn(context, Monday12);

        // Then its bar carries no overdue alert
        band.WaitForAssertion(() =>
        {
            var bar = BarIn(band, plan.Id, "app");
            Assert.True(bar.HasSteps);
            AssertNoOverdueAlert(band, bar);
        });
    }

    private static void AssertNoOverdueAlert(IRenderedComponent<RoadmapBand> band, RoadmapBar bar)
    {
        var drawn = Drawn(band, bar);
        Assert.DoesNotContain("roadmap-bar--overdue", drawn.ClassList);
        Assert.Null(drawn.QuerySelector(".roadmap-bar__overdue"));
        Assert.DoesNotContain("Overdue", bar.Detail ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>The configured repositories as the Tasks side resolves a <c>repo:</c> value
    /// against them: by alias or full name, to the <c>owner/name</c> id an entry stores.</summary>
    private sealed class ConfiguredRepositories(GitHubSettingsStore configured) : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories =>
            [.. configured.Current.Repositories.Select(repository => new TasksRepositoryRef(repository.Alias, repository.Owner, repository.Name))];

        public TasksRepositoryRef? Resolve(string name) =>
            Repositories.FirstOrDefault(repository =>
                string.Equals(repository.Alias, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(repository.Id, name, StringComparison.OrdinalIgnoreCase));

        public Result<TasksRepositoryRef> Register(string name) => new TasksRepositoryRef(name, name, name);
    }
}
