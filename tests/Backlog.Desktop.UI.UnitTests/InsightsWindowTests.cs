using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.Modules.Insights.UI;
using Backlog.Modules.Insights.UI.Extensions;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.UI;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The one Insights window as it is registered: its repository chips, the tab it is asked for and
/// the ways into and out of it. The real pane is drawn, over figures that differ by repository.
/// </summary>
/// <remarks>Rules: .devbook/domain/insights/requirements.md#personal-productivity-dashboard</remarks>
public sealed class InsightsWindowTests
{
    private const string WindowKey = "window-1";

    private static readonly MouseEventArgs WithCtrl = new() { CtrlKey = true };

    /// <summary>.devbook/domain/insights/requirements.md#requirement-there-is-one-insights-window</summary>
    [Fact]
    public async Task Insights_is_asked_for_again()
    {
        using var host = await Host.CreateAsync();
        var window = host.Render();
        Tab(window, "cost").Click();
        Chip(window, "docs").Click();

        await host.AskAsync(window, from: null);

        Assert.Equal(["insights"], host.Windows.Focused);
        Assert.Equal("cost", SelectedTab(window));
        Assert.Equal(["docs"], PressedChips(window));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-insights-window-has-repository-chips-of-its-own</summary>
    [Fact]
    public async Task A_chip_pressed_in_the_Insights_window()
    {
        using var host = await Host.CreateAsync(mainScope: ["backlog"]);
        var window = host.Render();
        window.WaitForAssertion(() => Assert.Equal("30", MergedPullRequests(window)));

        Chip(window, "docs").Click();

        window.WaitForAssertion(() => Assert.Equal("7", MergedPullRequests(window)));
        Assert.Equal(["docs"], PressedChips(window));
        Assert.Equal(["backlog"], host.MainScope);
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-insights-window-has-repository-chips-of-its-own</summary>
    [Fact]
    public async Task A_second_repository_added_with_Ctrl()
    {
        using var host = await Host.CreateAsync(mainScope: ["docs"]);
        var window = host.Render();

        Chip(window, "backlog").Click(WithCtrl);

        window.WaitForAssertion(() => Assert.Equal("37", MergedPullRequests(window)));
        Assert.Equal(["backlog", "docs"], PressedChips(window));
        Assert.Equal(["docs"], host.MainScope);
    }

    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-insights-window-has-repository-chips-of-its-own</remarks>
    [Fact]
    public async Task The_only_chip_let_go_of_shows_the_figures_of_every_repository()
    {
        using var host = await Host.CreateAsync(mainScope: ["docs"]);
        var window = host.Render();

        Chip(window, "docs").Click();

        window.WaitForAssertion(() => Assert.Equal("99", MergedPullRequests(window)));
    }

    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-insights-window-has-repository-chips-of-its-own</remarks>
    [Fact]
    public async Task The_brain_chip_narrows_the_insights_window_to_the_brain()
    {
        using var host = await Host.CreateAsync(mainScope: ["backlog"]);
        var window = host.Render();

        BrainChip(window).Click();

        window.WaitForAssertion(() => Assert.Equal("5", MergedPullRequests(window)));
        Assert.Equal("true", BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal(["backlog"], host.MainScope);
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-a-remembered-insights-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task The_main_window_is_on_another_scope()
    {
        // Given: two chips pressed in the window, and what it said of them last.
        IReadOnlyDictionary<string, string> remembered;
        using (var before = await Host.CreateAsync())
        {
            var closing = before.Render();
            Chip(closing, "docs").Click();
            Chip(closing, "backlog").Click(WithCtrl);
            remembered = before.Windows.Reports[^1];
        }

        // When: the app starts again, its main window on Brain.
        using var host = await Host.CreateAsync(mainScope: [BrainScope.Value]);
        var window = host.Render(remembered);

        // Then
        Assert.Equal(["backlog", "docs"], PressedChips(window));
        Assert.Equal("false", BrainChip(window).GetAttribute("aria-pressed"));
        Assert.Equal([BrainScope.Value], host.MainScope);
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-a-remembered-insights-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task The_Insights_window_was_left_with_no_chip_pressed()
    {
        // Given: the one chip pressed in the window let go of.
        IReadOnlyDictionary<string, string> remembered;
        using (var before = await Host.CreateAsync(mainScope: ["docs"]))
        {
            var closing = before.Render();
            Chip(closing, "docs").Click();
            remembered = before.Windows.Reports[^1];
        }

        // When: the app starts again, its main window on docs.
        using var host = await Host.CreateAsync(mainScope: ["docs"]);
        var window = host.Render(remembered);

        // Then
        Assert.Empty(PressedChips(window));
        Assert.Equal("false", BrainChip(window).GetAttribute("aria-pressed"));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-a-remembered-insights-window-reopens-on-its-own-chips</summary>
    [Fact]
    public async Task An_Insights_window_that_is_not_remembered()
    {
        using var host = await Host.CreateAsync(mainScope: ["docs"]);

        var window = host.Render();

        Assert.Equal(["docs"], PressedChips(window));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-see-usage-opens-the-insights-window-on-its-sessions-tab</summary>
    [Fact]
    public async Task No_Insights_window_is_open()
    {
        using var host = await Host.CreateAsync();

        await host.SeeUsageAsync();

        var (surfaceId, query) = Assert.Single(host.Windows.Opened);
        Assert.Equal("insights", surfaceId);
        Assert.Equal("sessions", SelectedTab(host.Render(query)));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-see-usage-opens-the-insights-window-on-its-sessions-tab</summary>
    [Fact]
    public async Task The_Insights_window_is_on_another_tab()
    {
        using var host = await Host.CreateAsync();
        var window = host.Render();
        Tab(window, "cost").Click();
        Assert.Equal("cost", SelectedTab(window));

        await host.SeeUsageAsync(window);

        window.WaitForAssertion(() => Assert.Equal("sessions", SelectedTab(window)));
        Assert.Equal(["insights"], host.Windows.Focused);
    }

    /// <summary>A press on a chip between the two asks draws the pane again, which is no ask.</summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-see-usage-opens-the-insights-window-on-its-sessions-tab</remarks>
    [Fact]
    public async Task See_usage_pressed_again_after_another_tab_was_picked()
    {
        using var host = await Host.CreateAsync();
        var window = host.Render();
        await host.SeeUsageAsync(window);
        window.WaitForAssertion(() => Assert.Equal("sessions", SelectedTab(window)));
        Tab(window, "cost").Click();
        Chip(window, "docs").Click();
        Assert.Equal("cost", SelectedTab(window));

        await host.SeeUsageAsync(window);

        window.WaitForAssertion(() => Assert.Equal("sessions", SelectedTab(window)));
        Assert.Equal(["docs"], PressedChips(window));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-see-usage-opens-the-insights-window-on-its-sessions-tab</summary>
    [Fact]
    public async Task The_weekly_brief_is_shown()
    {
        using var host = await Host.CreateAsync();
        var window = host.Render();
        await host.SeeUsageAsync(window);
        window.WaitForElement("[data-testid='dashboard-brief-link']").Click();
        window.WaitForAssertion(() => Assert.Empty(window.FindAll("[data-testid='dashboard-tablist']")));

        await host.SeeUsageAsync(window);

        window.WaitForAssertion(() => Assert.Equal("sessions", SelectedTab(window)));
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-all-sessions-opens-sessions-in-the-main-window</summary>
    [Fact]
    public async Task All_sessions_pressed_on_the_Sessions_tab()
    {
        using var host = await Host.CreateAsync();
        var window = host.Render(OnSessions);

        window.WaitForElement("[data-testid='dashboard-sessions-all']").Click();

        window.WaitForAssertion(() => Assert.Equal(1, host.Windows.Activations));
        Assert.Equal("sessions", Assert.Single(host.AskedOfMain).SurfaceId);
        Assert.Equal("sessions", SelectedTab(window));
        Assert.Empty(host.Windows.Opened);
    }

    /// <summary>.devbook/domain/insights/requirements.md#requirement-the-pane-opens-on-the-overview</summary>
    [Fact]
    public async Task A_remembered_window_that_See_usage_opened()
    {
        IReadOnlyDictionary<string, string> remembered;
        using (var before = await Host.CreateAsync())
        {
            var closing = before.Render(OnSessions);
            Assert.Equal("sessions", SelectedTab(closing));
            remembered = before.Windows.Reports[^1];
        }

        using var host = await Host.CreateAsync();

        Assert.Equal("overview", SelectedTab(host.Render(remembered)));
    }

    /// <summary>What See usage in Sessions asks for.</summary>
    private static readonly Dictionary<string, string> OnSessions = new(StringComparer.Ordinal) { ["tab"] = "sessions" };

    private static AngleSharp.Dom.IElement Tab(IRenderedComponent<SurfaceWindow> window, string tab) =>
        window.Find($"[data-testid='dashboard-tab-{tab}']");

    private static string SelectedTab(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='dashboard-tablist'] [aria-selected='true']").GetAttribute("data-testid")!["dashboard-tab-".Length..];

    private static AngleSharp.Dom.IElement Chip(IRenderedComponent<SurfaceWindow> window, string alias) =>
        window.FindAll("[data-testid='surface-window-scope-option']").Single(chip => chip.TextContent.Trim() == alias);

    private static AngleSharp.Dom.IElement BrainChip(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='surface-window-brain-scope-option']");

    private static string[] PressedChips(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='surface-window-scope-option'][aria-pressed='true']").Select(chip => chip.TextContent.Trim()).Order(StringComparer.Ordinal)];

    private static string MergedPullRequests(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='dashboard-overview-tile-pulls'] .dashboard-overview-tile__value").FirstChild!.TextContent.Trim();

    private sealed class Host : IDisposable
    {
        private readonly TasksPaneHost _pane;
        private readonly ShellNavigationStore _navigation;

        private Host(TasksPaneHost pane, string[] mainScope)
        {
            _pane = pane;
            _navigation = new ShellNavigationStore(Path.Combine(pane.StorageRoot, "shell", "shell-navigation.json"));
            _navigation.SetRepositoryScope(mainScope);

            var main = new MainWindowSurfaces();
            main.Attach(request =>
            {
                AskedOfMain.Add(request);
                return Task.FromResult(true);
            });

            pane.Context.JSInterop.Mode = JSRuntimeMode.Loose;
            _ = pane.Features.SetEnabled(SessionFeatures.Sessions, true);
            var services = pane.Context.Services;
            services.AddSingleton(_navigation);
            services.AddSingleton<IShellNavigation>(_navigation);
            services.AddSingleton<IShellWindows>(Windows);
            services.AddSingleton(main);
            services.AddSingleton<ISurfaceCatalog, SurfaceCatalog>();
            services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
            services.AddInsightsSurface();
            services.AddSessionsSurface();
            services.AddShellSurfaceWiring(ServiceLifetime.Scoped);
            services.AddInsightsUseCases();
            _ = services.AddUnavailableInsights("backlog", "docs");
            services.AddSingleton<IProductivityInsights>(new FiguresByRepository());
            services.AddSingleton<ISessionInsights>(new OneSession());
        }

        public static async Task<Host> CreateAsync(params string[] mainScope) => new(
            await TasksPaneHost.CreateAsync(roadmapTags: null, ["backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs"]),
            mainScope);

        public RecordingShellWindows Windows { get; } = new() { CanRemember = true };

        /// <summary>What the main window was asked to show.</summary>
        public List<SurfaceRequest> AskedOfMain { get; } = [];

        public string[] MainScope => [.. _navigation.RepositoryScope];

        /// <summary>The window as the head opens it on <paramref name="query"/>.</summary>
        public IRenderedComponent<SurfaceWindow> Render(IReadOnlyDictionary<string, string>? query = null)
        {
            _pane.Context.Services.GetRequiredService<NavigationManager>()
                .NavigateTo(SurfaceWindowRoute.PathFor("insights", query ?? new Dictionary<string, string>()));
            return _pane.Context.Render<SurfaceWindow>(parameters =>
            {
                parameters.Add(window => window.SurfaceId, "insights");
                parameters.AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, WindowKey);
            });
        }

        /// <summary>See usage pressed in the main window's Sessions.</summary>
        public Task SeeUsageAsync(IRenderedComponent<SurfaceWindow>? window = null) => AskAsync(window, "sessions", OnSessions);

        /// <summary>Asks for Insights as the shell does. An open <paramref name="window"/> is handed
        /// the query only where there is one, as each head does.</summary>
        public async Task AskAsync(IRenderedComponent<SurfaceWindow>? window, string? from, Dictionary<string, string>? query = null)
        {
            var jump = await new ShellWindowJumps(_pane.Context.Services)
                .FollowAsync(new SurfaceRequest("insights", query ?? new Dictionary<string, string>()), from);
            Assert.Equal(ShellWindowJump.Elsewhere, jump);

            var (surfaceId, asked) = Windows.Opened[^1];
            if (window is not null && asked.Count > 0) await Windows.Attached[WindowKey](new SurfaceRequest(surfaceId, asked));
        }

        public void Dispose() => _pane.Dispose();
    }

    /// <summary>Merged pull requests of the repositories in focus: 30 in backlog, 7 in docs, 5 with
    /// the Brain and 99 with none in focus.</summary>
    private sealed class FiguresByRepository : IProductivityInsights
    {
        public Task<InsightResult<ProductivityHeadline>> GetHeadlineAsync(InsightsScope scope, CancellationToken cancellationToken = default)
        {
            var merged = scope.IsAllRepositories ? 99 : scope.Repositories.Aliases.Sum(alias => alias switch
            {
                "backlog" => 30,
                "docs" => 7,
                _ => 5,
            });
            return Task.FromResult(InsightResult<ProductivityHeadline>.Ready(
                new ProductivityHeadline(merged, 0, 0m, TimeSpan.Zero, [], [], [])));
        }

        public Task<InsightResult<ProductivityScoreInsight>> GetScoreAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<ProductivityScoreInsight>.Unavailable(InsightsTestHost.UnavailableReason));

        public Task<InsightResult<ReworkInsight>> GetReworkAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<ReworkInsight>.Unavailable(InsightsTestHost.UnavailableReason));

        public void Invalidate(InsightsScope scope)
        {
        }
    }

    /// <summary>One session, so the Sessions tab lists it above its link to all of them.</summary>
    private sealed class OneSession : ISessionInsights
    {
        public Task<InsightResult<AssistantSessionsInsight>> GetSessionsAsync(InsightsScope scope, CancellationToken cancellationToken = default) =>
            Task.FromResult(InsightResult<AssistantSessionsInsight>.Ready(
                new AssistantSessionsInsight(1, TimeSpan.FromHours(2), DateTimeOffset.UnixEpoch, 0, false, [], [])
                {
                    LongestSessions = [new LongestSession("a", "Token store", "backlog", "opus", 31, TimeSpan.FromHours(2), DateTimeOffset.UnixEpoch)],
                }));

        public void Invalidate()
        {
        }
    }
}
