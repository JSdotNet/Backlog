using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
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

    // ------------------------------------------------------------ the last run

    [Fact]
    public void A_finished_update_is_kept_as_the_last_run()
    {
        var service = FakeDevToolService.With(Behind("Git.Git", "Git")) with
        {
            Commands = [new DevToolCommand("winget upgrade Git.Git", 0, "Updated.")]
        };
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").Click();

        overview.WaitForAssertion(() => Assert.Single(service.SavedRuns));
        var run = service.SavedRuns.Single();
        Assert.Equal(DevToolRunKind.Update, run.Kind);
        Assert.Equal(DevToolRunOutcome.Succeeded, run.Outcome);
        Assert.Equal([new DevToolRunStep("Git", "1.0.0", "1.1.0", DevToolRunOutcome.Succeeded, run.Steps[0].Duration)], run.Steps);
        Assert.Contains("winget upgrade Git.Git", run.Transcript, StringComparison.Ordinal);
        Assert.EndsWith("Done.", run.Transcript, StringComparison.Ordinal);
    }

    /// <summary>A run's start and finish are read from the injected clock (app-defaults
    /// ADR 0007), so a pinned clock gives a pinned run.</summary>
    [Fact]
    public void A_run_is_stamped_from_the_injected_clock()
    {
        var service = FakeDevToolService.With(Behind("Git.Git", "Git"));
        using var context = OverviewContext(service);
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").Click();

        overview.WaitForAssertion(() => Assert.Single(service.SavedRuns));
        var run = service.SavedRuns.Single();
        Assert.Equal(Now, run.StartedAt);
        Assert.Equal(Now, run.FinishedAt);
    }

    [Fact]
    public void A_failed_install_is_kept_as_a_failed_install()
    {
        var service = FakeDevToolService.With(Missing("app:Git.Git", "winget") with { AvailableVersion = "1.1.0" }) with { Succeeds = false };
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").Click();

        overview.WaitForAssertion(() => Assert.Single(service.SavedRuns));
        var run = service.SavedRuns.Single();
        Assert.Equal(DevToolRunKind.Install, run.Kind);
        Assert.Equal(DevToolRunOutcome.Failed, run.Outcome);
        Assert.Null(run.Steps.Single().FromVersion);
        Assert.Contains(FakeDevToolService.RefusalMessage, run.Transcript, StringComparison.Ordinal);
    }

    [Fact]
    public void Update_all_is_kept_as_the_last_run()
    {
        var service = FakeDevToolService.With(Behind("Git.Git", "Git"));
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        overview.Find("[data-testid='devpcs-overview-update-all']").Click();

        overview.WaitForAssertion(() => Assert.Equal(DevToolRunKind.UpdateAll, Assert.Single(service.SavedRuns).Kind));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-the-overview-shows-the-last-runs-output</remarks>
    [Fact]
    public void The_last_run_line_says_when_the_run_finished_and_how_it_ended()
    {
        var service = FakeDevToolService.With(Behind("Git.Git", "Git"));
        service.SavedRuns.Add(new DevToolLastRun(
            DevToolRunKind.UpdateAll,
            Now.AddSeconds(-72),
            Now,
            DevToolRunOutcome.PartlyFailed,
            [
                new DevToolRunStep("Git", "1.0.0", "1.1.0", DevToolRunOutcome.Succeeded, TimeSpan.FromSeconds(30)),
                new DevToolRunStep("PowerShell", "7.4.0", "7.5.0", DevToolRunOutcome.Failed, TimeSpan.FromSeconds(40))
            ],
            "$ winget upgrade Git.Git\nupdated"));
        using var context = OverviewContext(service);

        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.StartsWith(
            $"Last run: {Now.ToLocalTime():d MMMM}, 1 of 2 updated.",
            overview.Find("[data-testid='devpcs-overview-last-run']").TextContent.Trim(),
            StringComparison.Ordinal);
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-the-overview-shows-the-last-runs-output</remarks>
    [Fact]
    public void Without_a_record_the_overview_says_no_run_and_offers_no_output()
    {
        using var context = OverviewContext(FakeDevToolService.With(Behind("Git.Git", "Git")));

        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.Equal("No run on this PC yet.", overview.Find("[data-testid='devpcs-overview-last-run']").TextContent.Trim());
        Assert.Empty(overview.FindAll("[data-testid='devpcs-overview-last-run-output']"));
    }

    // ------------------------------------------------------------ the check and the run

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-the-overview-says-when-this-pc-was-last-checked</remarks>
    [Fact]
    public void The_overview_says_when_this_pc_was_last_checked()
    {
        var clock = new FakeTimeProvider(Now);
        using var context = OverviewContext(FakeDevToolService.With(Behind("Git.Git", "Git")));
        context.Services.AddSingleton<TimeProvider>(clock);
        var overview = context.Render<DevPcsOverviewScreen>();

        Assert.EndsWith(" Checked just now.", overview.Find("[data-testid='devpcs-overview-summary']").TextContent, StringComparison.Ordinal);

        clock.Advance(TimeSpan.FromMinutes(12));
        overview.Find("[data-testid='devpcs-overview-scope-all']").Click();

        Assert.EndsWith(" Checked 12 minutes ago.", overview.Find("[data-testid='devpcs-overview-summary']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The Overview can redraw while its window closes, when the window's services can no
    /// longer be asked for anything. How long ago the check was still counts up.</summary>
    [Fact]
    public async Task The_last_check_still_ages_once_the_windows_services_are_gone()
    {
        var window = new ClosingWindow();
        var clock = new FakeTimeProvider(Now);
        using var context = OverviewContext(FakeDevToolService.With(Behind("Git.Git", "Git")));
        window.Add<TimeProvider>(context.Services, clock);
        var overview = context.Render<DevPcsOverviewScreen>();
        Assert.EndsWith(" Checked just now.", overview.Find("[data-testid='devpcs-overview-summary']").TextContent, StringComparison.Ordinal);

        window.Close();
        clock.Advance(TimeSpan.FromMinutes(12));
        overview.Render();

        Assert.EndsWith(" Checked 12 minutes ago.", overview.Find("[data-testid='devpcs-overview-summary']").TextContent, StringComparison.Ordinal);
        await ClosingWindow.AssertNoRedrawFailedAsync(context);
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-running-update-all-locks-update-all-and-the-row-buttons</remarks>
    [Fact]
    public void A_running_update_all_locks_update_all_and_the_row_buttons()
    {
        var gate = new TaskCompletionSource<DevToolActionResult>();
        using var context = OverviewContext(FakeDevToolService.With(Behind("Git.Git", "Git")) with { UpdateAllRun = _ => gate.Task });
        var overview = context.Render<DevPcsOverviewScreen>();
        Assert.False(overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").HasAttribute("disabled"));

        overview.Find("[data-testid='devpcs-overview-update-all']").Click();

        overview.WaitForAssertion(() => Assert.True(overview.Find("[data-testid='devpcs-overview-update-all']").HasAttribute("disabled")));
        Assert.True(overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").HasAttribute("disabled"));

        gate.SetResult(DevToolActionResult.Ok("Updated."));
        overview.WaitForAssertion(() => Assert.False(overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").HasAttribute("disabled")));
    }

    // ------------------------------------------------------------ a version nothing could compare

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-tool-is-not-called-up-to-date-without-a-version-to-compare</remarks>
    [Fact]
    public void A_version_with_no_newest_to_compare_says_the_newest_is_not_known() =>
        Assert.Equal(
            "Version 1.0.0. The newest version is not known.",
            OverviewRows.LineOf(Application("Git.Git", "Git", availableVersion: "unknown")));

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-tool-is-not-called-up-to-date-without-a-version-to-compare</remarks>
    [Theory]
    [InlineData(DevToolOutput.Installed, "On this PC.")]
    [InlineData("unknown", "Dev PCs could not check this.")]
    public void A_row_without_an_installed_version_says_only_what_is_known(string installed, string line) =>
        Assert.Equal(line, OverviewRows.LineOf(Application("Git.Git", "Git", installedVersion: installed, availableVersion: "unknown")));

    private static readonly DateTimeOffset Now = new(2026, 10, 15, 9, 30, 0, TimeSpan.Zero);

    private static DevToolInfo Behind(string id, string name) => Application(id, name, availableVersion: "1.1.0");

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
