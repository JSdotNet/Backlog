using Backlog.Modules.DevPc.UI;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;
using Backlog.Modules.DevPc.FileSystem;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The pane's header and kind tabs: the host filter that narrows the rows and the
/// headline's count, the Checklist split off the applications, the name filter, the
/// toolbar, and the tab and filter remembered per machine.
/// </summary>
public sealed class ToolsPaneTabsTests
{
    /// <summary>The kinds that name hosts are narrowed; an application and a checklist row
    /// name none, so the filter leaves them.</summary>
    [Fact]
    public void The_claude_filter_shows_claude_code_and_claude_desktop_rows_and_leaves_the_hostless_kinds()
    {
        using var context = Context(HostMix());
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-host-claude']").Click();

        Assert.NotNull(pane.Find("[data-tool-key='plugin:both']"));
        Assert.NotNull(pane.Find("[data-tool-key='plugin:claude']"));
        Assert.NotNull(pane.Find("[data-tool-key='mcp:desktop']"));
        Assert.Empty(pane.FindAll("[data-tool-key='plugin:copilot']"));
        Assert.NotNull(pane.Find("[data-tool-key='app:Git.Git']"));
        Assert.NotNull(pane.Find("[data-tool-key='app:office-signed-in']"));
    }

    [Fact]
    public void The_copilot_filter_shows_only_copilot_rows_of_the_kinds_that_name_hosts()
    {
        using var context = Context(HostMix());
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-host-copilot']").Click();

        Assert.Equal(
            ["plugin:both", "plugin:copilot"],
            pane.FindAll("[data-testid='tools-plugins'] [data-tool-key], [data-testid='tools-mcp-servers'] [data-tool-key]").Select(row => row.GetAttribute("data-tool-key")).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void All_hosts_is_the_default_and_shows_every_row()
    {
        using var context = Context(HostMix());
        var pane = context.Render<ToolsPane>();

        Assert.Equal("true", pane.Find("[data-testid='tools-host-all']").GetAttribute("aria-checked"));
        Assert.Equal(6, pane.FindAll("[data-tool-key]").Count);
    }

    /// <summary>The filter narrows the headline's count as well as the rows.</summary>
    [Fact]
    public void The_host_filter_narrows_the_headline_count()
    {
        using var context = Context(FakeDevToolService.With(
            Plugin("plugin:one", DevToolHosts.Copilot),
            Plugin("plugin:two", DevToolHosts.Claude),
            Plugin("plugin:three", DevToolHosts.Claude)));
        var pane = context.Render<ToolsPane>();

        Assert.Equal("Three plugins in the list", pane.Find("#installed-tools-title").TextContent.Trim());

        pane.Find("[data-testid='tools-host-copilot']").Click();

        Assert.Equal("One plugin in the list", pane.Find("#installed-tools-title").TextContent.Trim());
    }

    /// <summary>The rows confirmed by hand are a checklist somebody walks, so they
    /// have a tab of their own; the applications tab holds the rest.</summary>
    [Fact]
    public void The_rows_confirmed_by_hand_are_the_checklist_and_the_rest_are_applications()
    {
        using var context = Context(FakeDevToolService.With(
            Application("Git.Git", "Git"),
            ManualApplication(acknowledged: true)));
        var pane = context.Render<ToolsPane>();

        var applications = pane.Find("[data-testid='tools-applications']");
        var checklist = pane.Find("[data-testid='tools-checklist']");

        Assert.NotNull(applications.QuerySelector("[data-tool-key='app:Git.Git']"));
        Assert.Null(applications.QuerySelector("[data-tool-key='app:office-signed-in']"));
        Assert.NotNull(checklist.QuerySelector("[data-tool-key='app:office-signed-in']"));
        Assert.Null(checklist.QuerySelector("[data-tool-key='app:Git.Git']"));
    }

    [Fact]
    public void The_name_filter_narrows_the_tab_by_name()
    {
        using var context = Context(FakeDevToolService.With(
            Plugin("plugin:architecture", DevToolHosts.Default),
            Plugin("plugin:delivery", DevToolHosts.Default)));
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-name-filter'] input").Input("ARCH");

        Assert.Equal(["plugin:architecture"], pane.FindAll("[data-testid='tools-plugins'] [data-tool-key]").Select(row => row.GetAttribute("data-tool-key")));
    }

    /// <summary>The tab and the host filter are remembered on this machine, in Dev PC
    /// Management's own settings file, and the next pane opens on them.</summary>
    [Fact]
    public void The_tab_and_the_host_filter_are_remembered_on_this_machine()
    {
        using var temp = new TemporaryDirectory("tools-pane-tests");
        var file = temp.Combine("DevPCs", "settings.json");
        using (var first = Context(HostMix()))
        {
            first.Services.AddSingleton<IToolsViewPreferences>(new ToolsViewPreferences(file));
            var pane = first.Render<ToolsPane>();

            pane.Find("[data-testid='tools-host-copilot']").Click();
            pane.Find("[data-testid='tools-tab-checklist']").Click();
        }

        var store = new ToolsViewPreferences(file);
        Assert.Equal("checklist", store.Tab);
        Assert.Equal("copilot", store.HostFilter);

        using var second = Context(HostMix());
        second.Services.AddSingleton<IToolsViewPreferences>(store);
        var reopened = second.Render<ToolsPane>();

        Assert.Equal("true", reopened.Find("[data-testid='tools-tab-checklist']").GetAttribute("aria-selected"));

        // The checklist names no hosts, so its toolbar has no filter to show the choice on.
        reopened.Find("[data-testid='tools-tab-plugins']").Click();
        Assert.Equal("true", reopened.Find("[data-testid='tools-host-copilot']").GetAttribute("aria-checked"));
    }

    /// <summary>A remembered value this build does not know opens on the first kind and
    /// every host rather than on a tab with nothing behind it.</summary>
    [Fact]
    public void A_remembered_value_this_build_does_not_know_opens_on_the_defaults()
    {
        using var context = Context(HostMix());
        var preferences = new ToolsViewPreferences(null);
        preferences.SetTab("someday");
        preferences.SetHostFilter("gemini");
        context.Services.AddSingleton<IToolsViewPreferences>(preferences);

        var pane = context.Render<ToolsPane>();

        Assert.Equal("true", pane.Find("[data-testid='tools-tab-plugins']").GetAttribute("aria-selected"));
        Assert.Equal("true", pane.Find("[data-testid='tools-host-all']").GetAttribute("aria-checked"));
    }

    /// <summary>Every panel is drawn, but the toolbar only in the one on show, so each
    /// of its controls exists once.</summary>
    [Fact]
    public void The_toolbar_exists_once_on_the_tab_on_show()
    {
        using var context = Context(HostMix());
        var pane = context.Render<ToolsPane>();

        Assert.NotNull(pane.Find("[data-testid='tools-plugins'] [data-testid='tools-kind-toolbar']"));

        pane.Find("[data-testid='tools-tab-mcp-servers']").Click();

        Assert.Single(pane.FindAll("[data-testid='tools-kind-toolbar']"));
        var toolbar = pane.Find("[data-testid='tools-mcp-servers'] [data-testid='tools-kind-toolbar']");
        Assert.NotNull(toolbar.QuerySelector("[data-testid='tools-add-open']"));
        Assert.NotNull(toolbar.QuerySelector("[data-testid='tools-import-open']"));
        Assert.Single(pane.FindAll("[data-testid='tools-add-open']"));
        Assert.Single(pane.FindAll("[data-testid='tools-import-open']"));
    }

    /// <summary>A tab the host filter has emptied says so, rather than claiming the
    /// list holds none.</summary>
    [Fact]
    public void A_tab_the_filter_empties_says_so_in_the_headline()
    {
        using var context = Context(FakeDevToolService.With(Plugin("plugin:copilot", DevToolHosts.Copilot)));
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-host-claude']").Click();

        Assert.Equal("No plugins for these hosts", pane.Find("#installed-tools-title").TextContent.Trim());
    }

    /// <summary>Two plugins for each single host and both, an MCP server for Claude
    /// Desktop alone, and an application and a checklist row with no host.</summary>
    private static FakeDevToolService HostMix() => FakeDevToolService.With(
        Plugin("plugin:both", DevToolHosts.Default),
        Plugin("plugin:claude", DevToolHosts.Claude),
        Plugin("plugin:copilot", DevToolHosts.Copilot),
        Tool("mcp:desktop", "desktop") with { Hosts = DevToolHosts.ClaudeDesktop },
        Application("Git.Git", "Git"),
        ManualApplication(acknowledged: true));

    private static DevToolInfo Plugin(string key, DevToolHosts hosts) =>
        Tool(key, key["plugin:".Length..]) with { Hosts = hosts };
}
