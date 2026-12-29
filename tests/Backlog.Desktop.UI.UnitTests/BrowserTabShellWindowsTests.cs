using System.Diagnostics.CodeAnalysis;

using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.Events.UI;
using Backlog.Modules.Insights.UI.Extensions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A surface served as a web page (local ADR 0098 §10): its pop-out opens a new browser
/// tab on <c>/window/{surfaceId}</c>, its window title is its tab's, and the page reads
/// the surface id off its own address.
/// </summary>
public sealed class BrowserTabShellWindowsTests
{
    [Fact]
    public void Open_opens_the_surface_route_in_a_new_tab()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        windows.Open("devbook", new Dictionary<string, string> { ["chapter"] = "arc42/adr/0040.md", ["scope"] = "JSdotNet/Backlog" });

        var call = Assert.Single(context.JSInterop.Invocations);
        Assert.Equal("backlogShellWindow.open", call.Identifier);
        Assert.Equal(["/window/devbook?chapter=arc42%2Fadr%2F0040.md&scope=JSdotNet%2FBacklog"], call.Arguments);
    }

    /// <summary>OpenAsync answers what the browser did: true for a tab it opened, false
    /// for a pop-up it blocked.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenAsync_answers_whether_the_browser_opened_the_tab(bool opened)
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.open", _ => true).SetResult(opened);
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        Assert.Equal(opened, await windows.OpenAsync("tasks"));
    }

    /// <summary>The Brain has one tab, found by name, so a second ask names the same one. The
    /// last argument says whether the tab must show what was asked for or may stay as it is.</summary>
    [Theory]
    [InlineData("brain", null, "/window/brain", false)]
    [InlineData("brain", "work/plan.md", "/window/brain?chapter=work%2Fplan.md", true)]
    [InlineData("devbook", null, "/window/brain", false)]
    [InlineData("devbook", "work/plan.md", "/window/brain?chapter=work%2Fplan.md", true)]
    public async Task The_brain_opens_in_its_one_named_tab(string surfaceId, string? chapter, string path, bool asksForANote)
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.openNamed", _ => true).SetResult(true);
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));
        var query = new Dictionary<string, string>();
        if (chapter is not null) query["chapter"] = chapter;
        if (surfaceId == "devbook") query["scope"] = "brain";

        Assert.True(await windows.OpenAsync(surfaceId, query));

        var call = Assert.Single(context.JSInterop.Invocations);
        Assert.Equal("backlogShellWindow.openNamed", call.Identifier);
        Assert.Equal([path, "backlog-brain", asksForANote], call.Arguments);
    }

    /// <summary>Asked for without an event the tab stays as it is; on one it must show it.</summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-there-is-one-events-window</remarks>
    [Theory]
    [InlineData(null, "/window/events", false)]
    [InlineData("5b0f8f0e-7d5c-4a3e-9a55-0d0f3e3c2b11", "/window/events?event=5b0f8f0e-7d5c-4a3e-9a55-0d0f3e3c2b11", true)]
    public async Task Events_opens_in_its_one_named_tab(string? @event, string path, bool asksForAnEvent)
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.openNamed", _ => true).SetResult(true);
        using var services = new ServiceCollection().AddEventsSurface().BuildServiceProvider();
        var features = new StubFeatureSettings(true);
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, new SurfaceCatalog(services.GetServices<ShellSurface>(), features));
        var query = new Dictionary<string, string>();
        if (@event is not null) query["event"] = @event;

        Assert.True(await windows.OpenAsync("events", query));

        var call = Assert.Single(context.JSInterop.Invocations);
        Assert.Equal("backlogShellWindow.openNamed", call.Identifier);
        Assert.Equal([path, "backlog-events", asksForAnEvent], call.Arguments);
    }

    /// <summary>.devbook/domain/calendar/requirements.md#requirement-there-is-one-calendar-window</summary>
    [Fact]
    public async Task The_calendar_opens_in_its_one_named_tab()
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.openNamed", _ => true).SetResult(true);
        using var services = new ServiceCollection().AddCalendarSurface().BuildServiceProvider();
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, new SurfaceCatalog(services.GetServices<ShellSurface>(), new StubFeatureSettings(true)));

        Assert.True(await windows.OpenAsync("calendar"));

        var call = Assert.Single(context.JSInterop.Invocations);
        Assert.Equal("backlogShellWindow.openNamed", call.Identifier);
        Assert.Equal(["/window/calendar", "backlog-calendar", false], call.Arguments);
    }

    /// <summary>Asked for without a tab the browser's one stays as it is; on one it must show it.</summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-there-is-one-insights-window</remarks>
    [Theory]
    [InlineData(null, "/window/insights", false)]
    [InlineData("sessions", "/window/insights?tab=sessions", true)]
    public async Task Insights_opens_in_its_one_named_tab(string? tab, string path, bool asksForATab)
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.openNamed", _ => true).SetResult(true);
        using var services = new ServiceCollection().AddInsightsSurface().BuildServiceProvider();
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, new SurfaceCatalog(services.GetServices<ShellSurface>(), new StubFeatureSettings(true)));
        var query = new Dictionary<string, string>();
        if (tab is not null) query["tab"] = tab;

        Assert.True(await windows.OpenAsync("insights", query));

        var call = Assert.Single(context.JSInterop.Invocations);
        Assert.Equal("backlogShellWindow.openNamed", call.Identifier);
        Assert.Equal([path, "backlog-insights", asksForATab], call.Arguments);
    }

    [Fact]
    public void A_title_is_the_tabs_and_close_closes_the_tab()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        windows.SetTitle("tab", "Devbook");
        windows.Close("tab");
        windows.ActivateMainWindow();

        Assert.Equal(
            ["backlogShellWindow.setTitle", "backlogShellWindow.close"],
            context.JSInterop.Invocations.Select(call => call.Identifier));
        Assert.Equal(["Devbook - Backlog"], Assert.Single(context.JSInterop.Invocations["backlogShellWindow.setTitle"]).Arguments);
    }

    [Fact]
    public void A_refused_or_disconnected_open_is_never_thrown_into_the_renderer()
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.open", _ => true).SetException(new JSDisconnectedException("The circuit went."));
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        windows.Open("devbook");

        Assert.Equal(["/window/devbook"], Assert.Single(context.JSInterop.Invocations).Arguments);
    }

    [Fact]
    public async Task A_disconnected_open_answers_not_opened()
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.open", _ => true).SetException(new JSDisconnectedException("The circuit went."));
        var windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        Assert.False(await windows.OpenAsync("devbook"));
    }

    /// <summary>Scenario: Atlas already open on another scope — in browser tabs. The name finds
    /// the tab the last ask opened, and the last argument says whether it
    /// turns to what was asked or keeps what it shows.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Any_tab_of_a_surface_is_found_by_its_name(bool show)
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<bool>("backlogShellWindow.openNamed", _ => true).SetResult(true);
        IShellWindows windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        Assert.True(await windows.FocusAnyOrOpenAsync("atlas", new Dictionary<string, string> { ["scope"] = "brain" }, show));

        Assert.Equal(["/window/atlas?scope=brain", "backlog-atlas", show], Assert.Single(context.JSInterop.Invocations).Arguments);
        Assert.False(windows.CanActivateMainWindow);
    }

    /// <summary>Scenario: The Brain window opens, and The Brain window closes — in browser tabs.</summary>
    [Fact]
    public void A_tab_that_opens_turns_or_goes_is_seen_by_the_others()
    {
        using var context = new BunitContext();
        var tabs = new SingleSurfaceWindows();
        IShellWindows main = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true), tabs);
        IShellWindows first = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true), tabs);
        IShellWindows second = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true), tabs);
        var seen = new List<bool>();
        void See() => seen.Add(main.IsOpen("brain"));
        main.OpenChanged += See;

        first.ReportShowing(string.Empty, "brain", new Dictionary<string, string>());
        second.ReportShowing(string.Empty, "devbook", new Dictionary<string, string>());
        second.ReportGone(string.Empty);
        first.ReportGone(string.Empty);
        main.OpenChanged -= See;
        first.ReportShowing(string.Empty, "brain", new Dictionary<string, string>());

        Assert.Equal([true, true, true, false], seen);
    }

    [Fact]
    public void A_tab_whose_connection_is_lost_is_closed_for_the_others()
    {
        using var context = new BunitContext();
        var (main, tab) = TwoTabs(context);
        Report(tab, "brain");
        var seen = new List<bool>();
        main.OpenChanged += () => seen.Add(main.IsOpen("brain"));

        tab.ConnectionLost();

        Assert.Equal([false], seen);
    }

    [Fact]
    public void A_tab_whose_connection_is_back_is_open_on_the_surface_it_last_showed()
    {
        using var context = new BunitContext();
        var (main, tab) = TwoTabs(context);
        Report(tab, "devbook");
        Report(tab, "brain");
        tab.ConnectionLost();
        var seen = new List<bool>();
        main.OpenChanged += () => seen.Add(main.IsOpen("brain"));

        tab.ConnectionBack();

        Assert.Equal([true], seen);
        Assert.False(main.IsOpen("devbook"));
    }

    [Fact]
    public void What_a_tab_turns_to_while_its_connection_is_lost_shows_only_once_it_is_back()
    {
        using var context = new BunitContext();
        var (main, tab) = TwoTabs(context);
        tab.ConnectionLost();

        Report(tab, "brain");
        var whileLost = main.IsOpen("brain");
        tab.ConnectionBack();

        Assert.False(whileLost);
        Assert.True(main.IsOpen("brain"));
    }

    [Fact]
    public void A_tab_gone_while_its_connection_is_lost_stays_gone()
    {
        using var context = new BunitContext();
        var (main, tab) = TwoTabs(context);
        Report(tab, "brain");
        tab.ConnectionLost();

        tab.ReportGone(string.Empty);
        tab.ConnectionBack();

        Assert.False(main.IsOpen("brain"));
    }

    [Fact]
    public void A_connection_that_is_back_before_any_report_opens_nothing()
    {
        using var context = new BunitContext();
        var (main, tab) = TwoTabs(context);
        var changes = 0;
        tab.ConnectionLost();
        main.OpenChanged += () => changes++;

        tab.ConnectionBack();

        Assert.Equal(0, changes);
    }

    private static (IShellWindows Main, BrowserTabShellWindows Tab) TwoTabs(BunitContext context)
    {
        var tabs = new SingleSurfaceWindows();
        var catalog = DevbookAndBrainCatalog.With(factoryOn: true);
        return (new BrowserTabShellWindows(context.JSInterop.JSRuntime, catalog, tabs), new BrowserTabShellWindows(context.JSInterop.JSRuntime, catalog, tabs));
    }

    private static void Report(BrowserTabShellWindows tab, string surfaceId) =>
        tab.ReportShowing(string.Empty, surfaceId, new Dictionary<string, string>());

    /// <summary>A tab is not a window the app reopens at start (local ADR 0098 §7), so
    /// a page served this way draws no pin and remembers nothing.</summary>
    [Fact]
    public void A_tab_cannot_be_remembered()
    {
        using var context = new BunitContext();
        IShellWindows windows = new BrowserTabShellWindows(context.JSInterop.JSRuntime, DevbookAndBrainCatalog.With(factoryOn: true));

        windows.SetRemembered("window-1", true);

        Assert.False(windows.CanRemember);
        Assert.False(windows.IsRemembered("window-1"));
        Assert.Empty(context.JSInterop.Invocations);
    }

    [Theory]
    [InlineData("window/devbook", "devbook")]
    [InlineData("window/devbook?chapter=a.md", "devbook")]
    [InlineData("window/devbook#top", "devbook")]
    [InlineData("Window/pull%20requests/extra", "pull requests")]
    [InlineData("", "")]
    [InlineData("settings", "")]
    public void The_page_reads_its_surface_off_the_address(string baseRelativePath, string surfaceId) =>
        Assert.Equal(surfaceId, SurfaceWindowHost.SurfaceIdOf(baseRelativePath));
}
