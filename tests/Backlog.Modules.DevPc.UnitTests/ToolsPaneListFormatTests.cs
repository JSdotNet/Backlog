using Backlog.Modules.DevPc.UI;
using Bunit;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// What the pane shows of the maintained tool list's format (plan +dev-pcs-app, item
/// list-format): a chip per host with the hosts the list leaves off marked off, herdr as
/// a host, command-line tools as a tab of their own, and the new fields under a row.
/// </summary>
public sealed class ToolsPaneListFormatTests
{
    [Fact]
    public void A_host_the_list_leaves_off_reads_off_on_the_rows_chip()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:split", "split") with
            {
                Hosts = DevToolHosts.Copilot | DevToolHosts.Claude,
                EnabledOn = DevToolHosts.Claude
            }));
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();

        var chips = pane.FindAll("[data-tool-key='plugin:split'] [data-testid='tools-row-host']");

        Assert.Equal(["Copilot off", "Claude"], chips.Select(chip => chip.TextContent.Trim()));
        Assert.Equal(["false", "true"], chips.Select(chip => chip.GetAttribute("data-on")));
    }

    [Fact]
    public void A_herdr_host_gets_a_chip_whose_tooltip_is_what_herdr_answered()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:herdr-only", "herdr-only") with
            {
                Hosts = DevToolHosts.Herdr,
                HostStates = [new DevToolHostState(DevToolHosts.Herdr, false, "not installed", DevToolOutput.NoVersion, "herdr has no account folders set on this PC")]
            }));
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();

        var chip = pane.Find("[data-tool-key='plugin:herdr-only'] [data-testid='tools-row-host']");

        Assert.Equal("herdr", chip.TextContent.Trim());
        Assert.Equal("herdr has no account folders set on this PC", chip.GetAttribute("title"));
    }

    [Fact]
    public void Command_line_tools_are_a_tab_of_their_own()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:one", "one"),
            new DevToolInfo("cli:gh", DevToolKind.CliTool, "gh", "gh", ConfiguredEnabled: true, Installed: true,
                DevToolOutput.Unknown, DevToolOutput.Unknown, "Not checked: this app does not install command-line tools yet")));
        var pane = context.Render<ToolsPane>();

        pane.Find("[data-testid='tools-tab-cli-tools']").Click();

        Assert.Equal(["cli:gh"], pane.FindAll("[data-testid='tools-cli-tools'] [data-tool-key]").Select(row => row.GetAttribute("data-tool-key")));
    }

    [Fact]
    public void A_rows_setup_fields_claude_rules_and_earlier_names_show_under_it()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:full", "full") with
            {
                Setup = new DevToolSetupStep(["plugin:base"], NeedsAdmin: true, NeedsRestart: true, "setup/full.ps1",
                    new DevToolCommandSpec("full", ["--version"]), "Full"),
                ClaudePermissions = new DevToolClaudePermissions(["Bash(full:*)", "Read"], ["Bash(rm:*)"]),
                PreviousNames = ["old-full"]
            }));
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();

        var fields = pane.FindAll("[data-tool-key='plugin:full'] [data-testid='tools-row-list-field']")
            .ToDictionary(field => field.GetAttribute("data-field")!, field => field.TextContent.Trim());

        Assert.Contains("plugin:base", fields["Needs first"], StringComparison.Ordinal);
        Assert.Contains("needed", fields["Administrator"], StringComparison.Ordinal);
        Assert.Contains("needed", fields["Restart"], StringComparison.Ordinal);
        Assert.Contains("setup/full.ps1", fields["Script"], StringComparison.Ordinal);
        Assert.Contains("full --version", fields["Check"], StringComparison.Ordinal);
        Assert.Contains("Full", fields["Setup guide"], StringComparison.Ordinal);
        Assert.Contains("2 allow · 1 deny", fields["Claude rules"], StringComparison.Ordinal);
        Assert.Contains("old-full", fields["Previously"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_whose_list_says_nothing_new_shows_no_list_fields()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:plain", "plain")));
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();

        Assert.Empty(pane.FindAll("[data-testid='tools-row-list-fields']"));
    }
}
