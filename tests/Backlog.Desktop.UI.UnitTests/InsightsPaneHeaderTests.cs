using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.UI;
using Backlog.Modules.Insights.UI.Parts;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The pane's header and shell (board Main; AC1–AC5): the tab's eyebrow and sentence, the
/// four-window radio group beside the ✕, the tabs whose figures the window and machine
/// do not reach, and the layout guards the harness measures at phone width.
/// </summary>
public sealed class InsightsPaneHeaderTests
{
    /// <summary>Monday 12 October 2026, ISO week 42.</summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_window_is_one_choice_of_four_weeks()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        var group = pane.Find("[data-testid='dashboard-window-filter']");

        Assert.Equal("radiogroup", group.GetAttribute("role"));
        Assert.Equal(
            ["4 weeks", "8 weeks", "12 weeks", "26 weeks"],
            group.QuerySelectorAll("[role='radio']").Select(radio => radio.TextContent.Trim()));
        Assert.Equal("true", pane.Find("[data-testid='dashboard-window-12']").GetAttribute("aria-checked"));
    }

    [Fact]
    public void Choosing_twenty_six_weeks_moves_every_part_to_it()
    {
        var productivity = new Scopes();
        using var context = Context(services => services.AddSingleton<IProductivityInsights>(productivity));

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-window-26']").Click();

        pane.WaitForAssertion(() => Assert.Contains(InsightsPeriod.TwentySixWeeks, productivity.Asked.Select(scope => scope.Period)));
        Assert.Equal("true", pane.Find("[data-testid='dashboard-window-26']").GetAttribute("aria-checked"));
    }

    [Fact]
    public void The_overview_header_names_the_week_the_repositories_and_the_window()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();

        Assert.Equal("Insights · Overview", pane.Find(".dashboard-panel__eyebrow").TextContent.Trim());
        pane.WaitForAssertion(() =>
            Assert.Equal("Week 42 · 2 repositories, last 12 weeks", pane.Find("#dashboard-title").TextContent.Trim()));
    }

    /// <summary>A tab whose insight cannot answer names the tab rather than going blank;
    /// the eyebrow always names it.</summary>
    [Fact]
    public void A_tab_whose_insight_cannot_answer_is_named_instead()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-productivity']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Insights · Productivity", pane.Find(".dashboard-panel__eyebrow").TextContent.Trim());
            Assert.Equal("Productivity", pane.Find("#dashboard-title").TextContent.Trim());
        });
    }

    [Fact]
    public void A_tab_whose_insight_answers_leads_with_its_sentence()
    {
        using var context = Context(services =>
            services.AddSingleton<IProductivityInsights>(new Scopes(new ProductivityHeadline(143, 0, 0.17m, null, [], [], []))));

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-productivity']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("143 pull requests merged, 17% came back", pane.Find("#dashboard-title").TextContent.Trim()));
    }

    /// <summary>A part's refresh moves the header too: it never keeps a sentence the tab
    /// under it no longer shows (review, Batch B).</summary>
    [Fact]
    public void Refreshing_a_part_moves_the_headline()
    {
        var productivity = new Scopes(new ProductivityHeadline(143, 0, 0.17m, null, [], [], []));
        using var context = Context(services => services.AddSingleton<IProductivityInsights>(productivity));

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-productivity']").Click();
        pane.WaitForAssertion(() =>
            Assert.Equal("143 pull requests merged, 17% came back", pane.Find("#dashboard-title").TextContent.Trim()));

        productivity.Headline = new ProductivityHeadline(150, 0, 0.2m, null, [], [], []);
        pane.Find("[data-testid='dashboard-headline-refresh']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("150 pull requests merged, 20% came back", pane.Find("#dashboard-title").TextContent.Trim()));
    }

    [Fact]
    public void A_header_that_fell_back_to_the_tab_name_reads_again_when_a_part_refreshes()
    {
        var productivity = new Scopes();
        using var context = Context(services => services.AddSingleton<IProductivityInsights>(productivity));

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-productivity']").Click();
        pane.WaitForAssertion(() => Assert.Equal("Productivity", pane.Find("#dashboard-title").TextContent.Trim()));

        productivity.Headline = new ProductivityHeadline(9, 0, 0m, null, [], [], []);
        pane.Find("[data-testid='dashboard-headline-refresh']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("9 pull requests merged, 0% came back", pane.Find("#dashboard-title").TextContent.Trim()));
    }

    /// <summary>A tab left while its sentence was still being read never takes the header
    /// of the tab chosen next: QA kept "No unit verified yet, 11 drift issues open" on the
    /// Cost tab when Devbook answered after Cost had.</summary>
    [Fact]
    public async Task A_sentence_read_for_a_tab_already_left_never_reaches_the_header()
    {
        var drift = new DeferredDrift();
        using var context = Context(services =>
        {
            services.AddSingleton<IDriftInsights>(drift);
            services.AddSingleton<ICostInsights>(new ProjectedCost());
        });

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-devbook']").Click();
        pane.Find("[data-testid='dashboard-tab-cost']").Click();
        pane.WaitForAssertion(() =>
            Assert.Equal("€212 this month, heading for €312", pane.Find("#dashboard-title").TextContent.Trim()));

        await pane.InvokeAsync(() => drift.Answer(new DriftInsight([], [new DriftIssue("backlog", 1, "[Devbook drift] x", "u", false)], null)));
        // The late read resumes on the renderer's queue, behind the answer: one more turn
        // of that queue lets it land before the header is read.
        await pane.InvokeAsync(() => { });

        Assert.Equal("Insights · Cost", pane.Find(".dashboard-panel__eyebrow").TextContent.Trim());
        Assert.Equal("€212 this month, heading for €312", pane.Find("#dashboard-title").TextContent.Trim());
    }

    /// <summary>On the Devbook tab the window and the machine reach nothing, and the
    /// header says so beside two disabled controls; on any other tab both come back
    /// (AC3).</summary>
    [Fact]
    public void The_devbook_tab_says_the_window_and_machine_do_not_apply_and_disables_them()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-devbook']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("Window and machine don't apply", pane.Find("[data-testid='dashboard-scope-note']").TextContent.Trim()));
        Assert.All(pane.FindAll("[data-testid='dashboard-window-filter'] button"), button => Assert.True(button.HasAttribute("disabled")));
        Assert.True(pane.Find("[data-testid='dashboard-machine-filter'] select").HasAttribute("disabled"));

        pane.Find("[data-testid='dashboard-tab-overview']").Click();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='dashboard-scope-note']")));
        Assert.All(pane.FindAll("[data-testid='dashboard-window-filter'] button"), button => Assert.False(button.HasAttribute("disabled")));
        Assert.False(pane.Find("[data-testid='dashboard-machine-filter'] select").HasAttribute("disabled"));
    }

    /// <summary>The Cost tab reads the calendar month, so it names the month where the
    /// window would be, and disables the two controls (decision Q7).</summary>
    [Fact]
    public void The_cost_tab_names_the_month_and_disables_the_window_and_machine()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-cost']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("October", pane.Find("[data-testid='dashboard-scope-note']").TextContent.Trim()));
        Assert.All(pane.FindAll("[data-testid='dashboard-window-filter'] button"), button => Assert.True(button.HasAttribute("disabled")));
        Assert.True(pane.Find("[data-testid='dashboard-machine-filter'] select").HasAttribute("disabled"));
    }

    /// <summary>The pane can redraw while its window closes, when the window's services can no longer
    /// be asked for anything. It still names the month it is.</summary>
    [Fact]
    public async Task The_cost_tab_still_names_the_month_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(Now);
        using var context = Context(services => window.Add<TimeProvider>(services, clock));
        var pane = context.Render<InsightsPane>();
        pane.Find("[data-testid='dashboard-tab-cost']").Click();
        pane.WaitForAssertion(() =>
            Assert.Equal("October", pane.Find("[data-testid='dashboard-scope-note']").TextContent.Trim()));

        window.Close();
        clock.SetUtcNow(Now.AddMonths(1));
        pane.Render();

        Assert.Equal("November", pane.Find("[data-testid='dashboard-scope-note']").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    /// <summary>The header can be drawn again while its window closes, when the window's services can
    /// no longer be asked for anything. It still says its sentence, for the week it is.</summary>
    [Fact]
    public async Task The_overview_header_still_says_its_sentence_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(Now);
        using var context = Context(services => window.Add<TimeProvider>(services, clock));
        var header = context.Render<InsightsTabHeader>(parameters => parameters
            .Add(shown => shown.Tab, "dashboard-overview")
            .Add(shown => shown.Scope, InsightsScope.Default));
        Assert.Equal("Week 42 · 2 repositories, last 12 weeks", header.Find("#dashboard-title").TextContent.Trim());

        window.Close();
        clock.Advance(TimeSpan.FromDays(7));
        header.Render(parameters => parameters.Add(shown => shown.Scope, InsightsScope.Default with { Period = InsightsPeriod.TwentySixWeeks }));

        Assert.Equal("Week 43 · 2 repositories, last 26 weeks", header.Find("#dashboard-title").TextContent.Trim());
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    /// <summary>
    /// AC5's guards bUnit can hold: the tab strip keeps its tablist in one row that
    /// scrolls sideways rather than wrapping, and the Tasks split never asks a column for
    /// more than the panel has. The widths themselves are measured in the harness.
    /// </summary>
    [Fact]
    public void At_phone_width_the_strip_scrolls_in_one_row_and_the_tasks_split_does_not_clip()
    {
        var css = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");

        var strip = Block(css, ".dashboard-tabs__strip {");
        Assert.Contains("overflow-x: auto;", strip, StringComparison.Ordinal);

        var list = Block(css, ".dashboard-tabs__strip > .tabs__list {");
        Assert.Contains("flex-wrap: nowrap;", list, StringComparison.Ordinal);

        var split = Block(css, ".dashboard-section__split {");
        Assert.Contains("minmax(min(22rem, 100%), 1fr)", split, StringComparison.Ordinal);

        Assert.DoesNotContain(".dashboard-panel__filters", css, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verify measured the page itself scrolling 110 px sideways at 390 and 375: the
    /// Devbook tab's screen-reader badge text is absolutely positioned, and with no
    /// positioned ancestor inside the strip it escaped the strip's scroll box to the
    /// page's. The strip is its containing block, so the text scrolls with the tabs.
    /// </summary>
    [Fact]
    public void The_tab_strip_contains_its_absolutely_positioned_screen_reader_text()
    {
        var css = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");

        var strip = Block(css, ".dashboard-tabs__strip {");
        Assert.Contains("position: relative;", strip, StringComparison.Ordinal);
    }

    /// <summary>
    /// AC33: the brief's own narrative sentence is its visible title, and "Weekly brief"
    /// stays only as the pane's accessible name. Verify read it as a visible headline
    /// above the narrative title.
    /// </summary>
    [Fact]
    public void In_the_brief_the_pane_title_is_the_accessible_name_only()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        Assert.DoesNotContain("sr-only", pane.Find("#dashboard-title").ClassName ?? string.Empty, StringComparison.Ordinal);

        pane.Find("[data-testid='dashboard-brief-link']").Click();

        pane.WaitForAssertion(() =>
        {
            var title = pane.Find("#dashboard-title");
            Assert.Equal("Weekly brief", title.TextContent.Trim());
            Assert.Contains("sr-only", title.ClassList);
        });
    }

    /// <summary>
    /// Verify round 2 measured the Sessions body scrolling 41 px sideways at 390 and 375:
    /// the heatmap's longest legend entry and the "More: tokens, pull requests, peaks and
    /// machines" fold title did not wrap. Both may now break onto a second line.
    /// </summary>
    [Fact]
    public void The_heatmap_legend_and_the_more_fold_title_wrap_at_phone_width()
    {
        var dashboard = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");
        var components = File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");

        var item = Block(components, ".metric-heatmap__legend-item {");
        Assert.DoesNotContain("white-space: nowrap;", item, StringComparison.Ordinal);
        Assert.Contains("min-width: 0;", item, StringComparison.Ordinal);

        var title = Block(dashboard, ".dashboard-section__more-title {");
        Assert.Contains("overflow-wrap: anywhere;", title, StringComparison.Ordinal);
        Assert.Contains("min-width: 0;", title, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verify round 3: the "More: tokens, pull requests, peaks and machines" fold button
    /// still overflowed by 41-56 px, because the library's fold label never wraps. The
    /// dashboard's fold, under its own base class, lets its label wrap. The library
    /// default is unchanged for every other host. The render checks that the selector
    /// reaches the label the fold actually draws.
    /// </summary>
    [Fact]
    public void The_dashboard_more_fold_label_wraps_and_other_folds_keep_theirs()
    {
        var dashboard = File.ReadAllText(RepositoryRoot.File("src", "Modules", "Insights", "Backlog.Modules.Insights.UI", "wwwroot", "dashboard.css")).Replace("\r\n", "\n");
        var components = File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.css")).Replace("\r\n", "\n");

        var label = Block(dashboard, ".dashboard-section__more .fold__label {");
        Assert.Contains("white-space: normal;", label, StringComparison.Ordinal);
        Assert.Contains("overflow-wrap: anywhere;", label, StringComparison.Ordinal);
        Assert.Contains("max-width: 100%;", Block(dashboard, ".dashboard-section__more .fold__trigger {"), StringComparison.Ordinal);

        Assert.Contains("white-space: nowrap;", Block(components, ".fold__label {\n    min-width: 0;\n    overflow: hidden;"), StringComparison.Ordinal);

        using var context = new BunitContext();

        context.Services.AddInsightsUseCases();
        var fold = context.Render<Backlog.UI.Components.Layout.FoldControl>(parameters => parameters
            .Add(p => p.Label, "More: tokens, pull requests, peaks and machines")
            .Add(p => p.BaseClass, "dashboard-section__more"));

        Assert.NotNull(fold.Find(".dashboard-section__more .fold__trigger .fold__label"));
    }

    [Fact]
    public void The_tab_strip_keeps_its_tablist_inside_the_scrolling_row()
    {
        using var context = Context();

        var pane = context.Render<InsightsPane>();
        var list = pane.Find("[data-testid='dashboard-tablist']");

        Assert.Equal("tablist", list.GetAttribute("role"));
        Assert.Contains("dashboard-tabs__strip", list.ParentElement!.ClassList);
    }

    private static BunitContext Context(Action<IServiceCollection>? configure = null)
    {
        var context = new BunitContext();
        context.Services.AddInsightsUseCases();
        _ = context.Services.AddUnavailableInsights("backlog", "backlog-ide");
        var clock = new FakeTimeProvider(Now);
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        context.Services.AddSingleton<TimeProvider>(clock);
        configure?.Invoke(context.Services);
        return context;
    }

    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");

        var end = css.IndexOf('}', start);
        return css[start..(end + 1)];
    }

    /// <summary>A drift read that answers only when the test says so, the way a slow
    /// devbook read does in the harness.</summary>
    private sealed class DeferredDrift : IDriftInsights
    {
        private readonly TaskCompletionSource<InsightResult<DriftInsight>> _answer = new();

        public Task<InsightResult<DriftInsight>> GetDriftAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            _answer.Task;

        public void Answer(DriftInsight drift) => _answer.SetResult(InsightResult<DriftInsight>.Ready(drift));

        public void Invalidate()
        {
        }
    }

    /// <summary>One provider's projection, read at once; every other cost figure is
    /// unavailable, which the Cost tab's parts say for themselves.</summary>
    private sealed class ProjectedCost : ICostInsights
    {
        public Task<InsightResult<SpendProjectionInsight>> GetProjectionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<SpendProjectionInsight>.Ready(new SpendProjectionInsight(
            [
                new SpendProjection(
                    SpendProvider.Copilot,
                    new InsightsMoney(212m, "EUR"),
                    new InsightsMoney(1m, "EUR"),
                    new InsightsMoney(312m, "EUR"),
                    null,
                    new DateOnly(2026, 10, 12),
                    19,
                    IsEstimate: false)
            ])));

        public Task<InsightResult<SpendThisMonthInsight>> GetThisMonthAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<SpendThisMonthInsight>.Unavailable("Not configured."));

        public Task<InsightResult<SpendByModelInsight>> GetByModelAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<SpendByModelInsight>.Unavailable("Not configured."));

        public Task<InsightResult<SpendByDayInsight>> GetByDayAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<SpendByDayInsight>.Unavailable("Not configured."));

        public Task<InsightResult<SpendByWeekInsight>> GetByWeekAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<SpendByWeekInsight>.Unavailable("Not configured."));

        public void Invalidate()
        {
        }
    }

    private sealed class Scopes(ProductivityHeadline? headline = null) : IProductivityInsights
    {
        public ProductivityHeadline? Headline { get; set; } = headline;

        public List<InsightsScope> Asked { get; } = [];

        public Task<InsightResult<ProductivityHeadline>> GetHeadlineAsync(InsightsScope scope, CancellationToken cancellationToken = default)
        {
            Asked.Add(scope);
            return Task.FromResult(Headline is null
                ? InsightResult<ProductivityHeadline>.Unavailable("Not configured.")
                : InsightResult<ProductivityHeadline>.Ready(Headline));
        }

        public Task<InsightResult<ProductivityScoreInsight>> GetScoreAsync(InsightsScope scope, CancellationToken cancellationToken = default)
        {
            Asked.Add(scope);
            return Task.FromResult(InsightResult<ProductivityScoreInsight>.Unavailable("Not configured."));
        }

        public Task<InsightResult<ReworkInsight>> GetReworkAsync(InsightsScope scope, CancellationToken cancellationToken = default)
        {
            Asked.Add(scope);
            return Task.FromResult(InsightResult<ReworkInsight>.Unavailable("Not configured."));
        }

        public void Invalidate(InsightsScope scope)
        {
        }
    }
}
