using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using static Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests;
using static Backlog.Modules.DevPc.UnitTests.DevToolPluginGroupTests;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>The Overview's list: what needs the person or everything, by type, with the plugins by
/// repository (.devbook/domain/dev-pc-management/features.md#overview-list).</summary>
public sealed class DevPcsOverviewTests
{
    [Fact]
    public void A_repositorys_plugins_show_what_is_on_and_what_is_off()
    {
        using var context = OverviewContext(FakeDevToolService.With(
            Plugin("behind", DevToolHosts.Claude, claude: "0.9.0"),
            Plugin("current", DevToolHosts.Claude, claude: "1.0.0"),
            Plugin("leftover", DevToolHosts.None, copilot: "1.0.0"),
            Plugin("off", DevToolHosts.None)));
        var overview = context.Render<DevPcsOverviewScreen>();

        string Row(string name) => overview.Find($"[data-testid='devpcs-plugin-plugin:{name}']").TextContent;

        Assert.Matches(@"On\s+Claude\s+Claude has 0\.9\.0, newest is 1\.0\.0\.", Row("behind"));
        Assert.Matches(@"On\s+Claude\s+Version 1\.0\.0\.", Row("current"));
        Assert.Matches(@"Off\s+Still in Copilot; Update removes it there\.", Row("leftover"));
        Assert.Matches(@"Off\s+Not on this PC\.", Row("off"));
        Assert.Equal("2 on, 2 off. Update updates 1 and removes 1.", overview.Find("[data-testid='devpcs-plugins-line']").TextContent);
        Assert.Equal("Two things need you", overview.Find("[data-testid='devpcs-overview-heading']").TextContent);
    }

    [Fact]
    public void A_repositorys_update_runs_its_plugins_and_is_the_last_run()
    {
        var service = FakeDevToolService.With(
            Plugin("behind", DevToolHosts.Claude, claude: "0.9.0"),
            Plugin("leftover", DevToolHosts.None, claude: "1.0.0"));
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-plugins-Owner/One-update']").Click();

        overview.WaitForAssertion(() => Assert.Equal(2, Assert.Single(service.SavedRuns).Steps.Count));
        Assert.Equal(["plugin:behind", "plugin:leftover"], service.Updated);
    }

    [Fact]
    public void A_repository_that_matches_the_list_shows_in_the_whole_list_without_an_update()
    {
        using var context = OverviewContext(FakeDevToolService.With(Plugin("current", DevToolHosts.Claude, claude: "1.0.0")));
        var overview = context.Render<DevPcsOverviewScreen>();
        Assert.Empty(overview.FindAll("[data-testid='devpcs-plugins-Owner/One']"));

        overview.Find("[data-testid='devpcs-overview-scope-all']").Click();

        Assert.NotNull(overview.Find("[data-testid='devpcs-plugins-Owner/One']"));
        Assert.Empty(overview.FindAll("[data-testid='devpcs-plugins-Owner/One-update']"));
    }

    [Fact]
    public void The_type_filter_shows_one_type_and_an_extension_is_a_type_of_its_own()
    {
        using var context = OverviewContext(FakeDevToolService.With(
            Missing("app:program", "winget"),
            Missing("app:extension", "vscode-extension"),
            Plugin("behind", DevToolHosts.Claude, claude: "0.9.0")));
        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.NotNull(overview.Find("[data-testid='devpcs-overview-extensions'] [data-testid='devpcs-need-app:extension']"));
        Assert.NotNull(overview.Find("[data-testid='devpcs-overview-applications'] [data-testid='devpcs-need-app:program']"));

        overview.Find("[data-testid='devpcs-type-extensions']").Click();

        Assert.NotNull(overview.Find("[data-testid='devpcs-need-app:extension']"));
        Assert.Empty(overview.FindAll("[data-testid='devpcs-need-app:program']"));
        Assert.Empty(overview.FindAll("[data-testid='devpcs-overview-plugins']"));
    }

    [Fact]
    public void The_whole_list_also_shows_what_is_fine_and_what_is_off()
    {
        using var context = OverviewContext(FakeDevToolService.With(
            Missing("app:missing", "winget"),
            Missing("app:fine", "winget") with { Installed = true, InstalledVersion = "1.0.0" },
            Missing("app:off", "winget") with { ConfiguredEnabled = false }));
        var overview = context.Render<DevPcsOverviewScreen>();
        Assert.Single(overview.FindAll("[data-testid='devpcs-overview-applications'] .devpcs-row"));

        overview.Find("[data-testid='devpcs-overview-scope-all']").Click();

        Assert.Equal(3, overview.FindAll("[data-testid='devpcs-overview-applications'] .devpcs-row").Count);
        Assert.Contains("Switched off", overview.Find("[data-testid='devpcs-need-app:off']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_the_app_cannot_install_leads_to_the_setup_run_or_the_guide()
    {
        var byHand = Missing("app:by-hand", "winget") with { Installable = false, Setup = Step(guide: "Install it") };
        var byStep = Missing("app:by-step", "command") with { Installable = false, Setup = Step(script: "step.ps1", check: true) };
        using var context = OverviewContext(FakeDevToolService.With(byHand, byStep));
        var setups = 0;
        string? heading = null;
        var overview = context.Render<DevPcsOverviewScreen>(parameters => parameters
            .Add(p => p.OpenSetup, () => setups++)
            .Add(p => p.OpenGuide, value => heading = value));

        overview.Find("[data-testid='devpcs-need-app:by-hand-act']").Click();
        overview.Find("[data-testid='devpcs-need-app:by-step-act']").Click();

        Assert.Equal("Install it", heading);
        Assert.Equal(1, setups);
    }

    [Theory]
    [InlineData(null, DevToolOutput.Unknown, false, "Install")]
    [InlineData("1.0.0", "1.1.0", false, "Update")]
    [InlineData("1.0.0", DevToolOutput.Unknown, true, "Update")]
    [InlineData("1.0.0", DevToolOutput.Unknown, false, null)]
    [InlineData("1.0.0", "1.0.0", false, null)]
    public void A_command_line_tool_offers_what_can_be_done_with_it(string? installed, string newest, bool updatesItself, string? label)
    {
        var service = FakeDevToolService.With(new DevToolInfo("cli:tool", DevToolKind.CliTool, "tool", "tool", ConfiguredEnabled: true,
            Installed: installed is not null, installed ?? DevToolOutput.NotInstalled, newest, "Read") { Hosts = DevToolHosts.None, UpdatesItself = updatesItself });
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-overview-scope-all']").Click();

        Assert.Equal(label, overview.FindAll("[data-testid='devpcs-need-cli:tool-act']").SingleOrDefault()?.TextContent.Trim());
    }

    [Theory]
    [InlineData(DevToolKind.CliTool, "How to")]
    [InlineData(DevToolKind.McpServer, "Add")]
    [InlineData(DevToolKind.Application, "How to")]
    public void Every_missing_row_has_a_button(DevToolKind kind, string label)
    {
        using var context = OverviewContext(FakeDevToolService.With(Missing("app:gone", "winget") with { Kind = kind, Installable = false }));

        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.Equal(label, overview.Find("[data-testid='devpcs-need-app:gone-act']").TextContent.Trim());
    }

    [Theory]
    [InlineData(true, false, false, "Switched off in Claude; Update switches it on.")]
    [InlineData(false, true, false, "Also in Claude from somewhere else; Update leaves it.")]
    [InlineData(false, false, true, "Still in Claude; Set up this PC removes it there.")]
    public void A_plugin_row_says_what_an_update_does_not_show_in_versions(bool switchedOff, bool foreign, bool readOnly, string line)
    {
        var plugin = Plugin("alpha", switchedOff ? DevToolHosts.Claude : DevToolHosts.None, claude: "1.0.0");
        var row = plugin with { HostStates = [.. plugin.HostStates.Select(state => state with { SwitchedOff = switchedOff && state.Installed, Removable = !foreign, Runnable = !readOnly })] };

        Assert.EndsWith(line, OverviewRows.PluginLineOf(row), StringComparison.Ordinal);
    }

    [Fact]
    public void A_moved_marketplace_names_both_sources_and_its_group_says_it_is_followed()
    {
        var row = Marketplace("market-one", "https://new.invalid/one.git") with
        {
            InstalledVersion = "configured",
            AvailableVersion = DevToolOutput.NoVersion,
            MarketplaceMoved = true,
            Status = "Moved marketplace · Registered from https://old.invalid/one.git, the list has https://new.invalid/one.git"
        };

        Assert.Equal("Registered from https://old.invalid/one.git, the list has https://new.invalid/one.git.", OverviewRows.LineOf(row));
        Assert.Equal("0 on, 0 off. Update follows the moved marketplace.", OverviewRows.GroupLineOf(new DevToolPluginGroup("Owner/One", [row], [])));
    }

    [Fact]
    public void A_step_without_a_check_does_not_need_the_person()
    {
        using var context = OverviewContext(FakeDevToolService.With(
            Missing("app:closed", "command") with { Installable = false, Setup = Step(script: "close.ps1") }));

        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.Equal("Nothing needs you", overview.Find("[data-testid='devpcs-overview-heading']").TextContent);
    }

    private static DevToolInfo Missing(string key, string provider) => Tool(key, key["app:".Length..]) with
    {
        Kind = DevToolKind.Application,
        Source = provider,
        Hosts = DevToolHosts.None,
        Installed = false,
        InstalledVersion = DevToolOutput.NotInstalled
    };

    private static DevToolSetupStep Step(string? script = null, bool check = false, string? guide = null) =>
        new([], NeedsAdmin: false, NeedsRestart: false, script, check ? new DevToolCommandSpec("powershell", []) : null, guide);
}
