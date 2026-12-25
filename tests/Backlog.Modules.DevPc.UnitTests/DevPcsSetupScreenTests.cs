using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Setup;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The setup run's screens (.devbook/domain/dev-pc-management/features.md#setup-run) over the run the
/// harness composes, with its steps simulated: the Review groups and the winget check, and a run that
/// ends on what is done, what failed and the checklist by hand. The setup guide in the app
/// (.devbook/domain/dev-pc-management/features.md#setup-guide-in-the-app) shows its part at a step by hand and
/// its troubleshooting at a failed step.
/// </summary>
public sealed class DevPcsSetupScreenTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-setup-screen");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_review_groups_the_steps_and_counts_what_the_app_can_do()
    {
        using var context = Context(wingetAvailable: true);
        var screen = context.Render<DevPcsSetupScreen>();

        screen.WaitForAssertion(() =>
            Assert.Equal("Dev PCs can do 3 of the 4 steps", screen.Find("[data-testid=devpcs-setup-review-heading]").TextContent.Trim()));
        Assert.Contains("Installs by itself: 2", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("Needs an administrator: 1", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("You do this yourself: 1", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("After Windows features for WSL 2", screen.Find("[data-testid='devpcs-setup-pick-app:wsl']").TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid=devpcs-setup-winget]"));
    }

    [Fact]
    public void Without_winget_the_review_links_to_it_and_starts_nothing()
    {
        using var context = Context(wingetAvailable: false);
        var screen = context.Render<DevPcsSetupScreen>();

        screen.WaitForElement("[data-testid=devpcs-setup-winget]");
        Assert.Equal(SetupReview.WingetDownload, screen.Find("[data-testid=devpcs-setup-winget] a").GetAttribute("href"));
        Assert.True(screen.Find("[data-testid=devpcs-setup-start]").HasAttribute("disabled"));
    }

    [Fact]
    public void A_run_with_a_failure_ends_on_what_is_done_what_failed_and_the_checklist()
    {
        using var context = Context(wingetAvailable: true, failing: ["features"]);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        screen.WaitForElement("[data-testid=devpcs-setup-done-heading]", TimeSpan.FromSeconds(10));

        Assert.Equal("One thing is left for you", screen.Find("[data-testid=devpcs-setup-done-heading]").TextContent.Trim());
        Assert.Contains("Waits for Windows features for WSL 2, which failed.", screen.Find("[data-testid=devpcs-setup-held]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(screen.Find("[data-testid='devpcs-setup-retry-app:features']"));
        Assert.Contains("Git", screen.Find("[data-testid=devpcs-setup-done-list]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(screen.Find("[data-testid='devpcs-setup-hand-app:dev-drive']"));
    }

    [Fact]
    public void The_review_shows_the_scripts_to_read_and_starts_only_once_they_are_read()
    {
        var folders = WriteScript("set-worktreefolders.ps1", "New-Item D:\\worktrees\\claude");
        using var context = Context(wingetAvailable: true, extra: [Scripted("worktree-folders", "Worktree folders", "set-worktreefolders.ps1", check: new DevToolCommandSpec("powershell", ["-Command", "Test-Path D:\\worktrees"]))], catalogPath: folders);
        var screen = context.Render<DevPcsSetupScreen>();

        screen.WaitForElement("[data-testid=devpcs-setup-scripts]");
        Assert.Contains("New", screen.Find("[data-testid='devpcs-setup-script-set-worktreefolders.ps1']").TextContent, StringComparison.Ordinal);
        Assert.True(screen.Find("[data-testid=devpcs-setup-start]").HasAttribute("disabled"));

        screen.Find("[data-testid='devpcs-setup-script-show-set-worktreefolders.ps1']").Click();
        Assert.Contains("worktrees", screen.Find("[data-testid='devpcs-setup-script-text-set-worktreefolders.ps1']").TextContent, StringComparison.Ordinal);

        screen.Find("[data-testid=devpcs-setup-scripts-read] input").Change(true);
        Assert.False(screen.Find("[data-testid=devpcs-setup-start]").HasAttribute("disabled"));
    }

    [Fact]
    public void A_script_step_without_a_check_waits_for_the_person_to_tick_it()
    {
        var folders = WriteScript("setup-claude-instance.ps1", "# second instance");
        using var context = Context(wingetAvailable: true, extra: [Scripted("claude-second-instance", "Second Claude instance", "setup-claude-instance.ps1")], catalogPath: folders);
        var screen = context.Render<DevPcsSetupScreen>();

        var pick = screen.WaitForElement("[data-testid='devpcs-setup-pick-app:claude-second-instance']");

        Assert.False(pick.QuerySelector("input")!.HasAttribute("checked"));
        Assert.True(screen.Find("[data-testid='devpcs-setup-pick-app:Git.Git'] input").HasAttribute("checked"));
        Assert.Contains("It has no check, so Dev PCs cannot tell whether it is done", pick.TextContent, StringComparison.Ordinal);
    }

    private string WriteScript(string name, string content)
    {
        var catalog = _temp.Combine("list", "ai-tools.json");
        Directory.CreateDirectory(_temp.Combine("list", "scripts"));
        File.WriteAllText(_temp.Combine("list", "scripts", name), content);
        return catalog;
    }

    private const string Guide = """
        # Setup

        ### Create a Dev Drive

        Open Disks & volumes and create the Dev Drive.

        ### Turn on the Windows features for WSL 2

        Run the script as administrator.

        When it fails, see [WSL reports that virtualization is off](#wsl-reports-that-virtualization-is-off).

        ### Install Git

        Install Git.

        ## Problems

        ### WSL reports that virtualization is off

        Turn on virtualization in the BIOS and restart.
        """;

    [Fact]
    public void How_to_do_this_shows_the_guides_part_for_a_step_by_hand()
    {
        using var context = Context(wingetAvailable: true, guide: Guide);
        var screen = context.Render<DevPcsSetupScreen>();

        var text = screen.WaitForElement("[data-testid='devpcs-setup-how-text-app:dev-drive']");

        Assert.Contains("Open Disks & volumes and create the Dev Drive.", text.TextContent, StringComparison.Ordinal);
        Assert.Contains("Read more in your guide", text.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_by_hand_whose_heading_is_gone_links_to_the_whole_guide()
    {
        using var context = Context(wingetAvailable: true, guide: Guide, devDriveHeading: "Make a Dev Drive");
        string? opened = "not opened";
        var screen = context.Render<DevPcsSetupScreen>(parameters => parameters.Add(p => p.OpenGuide, (string? heading) => opened = heading));

        var whole = screen.WaitForElement("[data-testid='devpcs-setup-how-text-app:dev-drive-whole']");
        Assert.Contains("Your guide has no part called “Make a Dev Drive”.", whole.TextContent, StringComparison.Ordinal);

        screen.Find("[data-testid='devpcs-setup-how-text-app:dev-drive-open']").Click();
        Assert.Null(opened);
    }

    [Fact]
    public void A_failed_step_shows_the_guides_troubleshooting_and_keeps_the_output_behind_a_button()
    {
        using var context = Context(wingetAvailable: true, failing: ["features"], guide: Guide);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        var help = screen.WaitForElement("[data-testid='devpcs-setup-help-app:features']", TimeSpan.FromSeconds(10));

        Assert.Contains("WSL reports that virtualization is off", help.TextContent, StringComparison.Ordinal);
        Assert.Contains("Turn on virtualization in the BIOS and restart.", help.TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid='devpcs-setup-output-text-app:features']"));
        Assert.NotNull(screen.Find("[data-testid='devpcs-setup-output-app:features']"));
    }

    [Fact]
    public void The_review_says_what_an_ai_tools_step_installs_and_what_it_takes_off()
    {
        using var context = Context(wingetAvailable: true, extra: AiTools());
        var screen = context.Render<DevPcsSetupScreen>();

        var plugins = screen.WaitForElement("[data-testid='devpcs-setup-pick-plugins:JSdotNet/Backlog']").TextContent;

        Assert.Contains("Plugins from JSdotNet/Backlog", plugins, StringComparison.Ordinal);
        Assert.Contains("Installs or updates 1 marketplace and 2 plugins. Takes old off Claude. After Git", plugins, StringComparison.Ordinal);
        Assert.Contains("Installs or updates openspec and playwright-cli", screen.Find("[data-testid='devpcs-setup-pick-cli-tools']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_ai_tools_step_shows_its_part_of_the_guide()
    {
        using var context = Context(
            wingetAvailable: true,
            failing: ["plugins:JSdotNet/Backlog"],
            extra: AiTools(),
            guide: """
                # Setup

                ### Install the plugins

                When it fails, see [A plugin is not installed](#a-plugin-is-not-installed).

                ### A plugin is not installed

                Install Claude Code first.
                """);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        var help = screen.WaitForElement("[data-testid='devpcs-setup-help-plugins:JSdotNet/Backlog']", TimeSpan.FromSeconds(10));

        Assert.Contains("Install Claude Code first.", help.TextContent, StringComparison.Ordinal);
        Assert.Contains(
            "1 of 4 failed. jsdotnet-backlog: The harness was told this step fails. No other step needs it",
            screen.Find("[data-testid='devpcs-setup-failed-plugins:JSdotNet/Backlog']").TextContent,
            StringComparison.Ordinal);
    }

    /// <summary>A repository with a marketplace and two plugins to install and one to take off, and two command-line tools.</summary>
    private static IReadOnlyList<DevToolInfo> AiTools()
    {
        return
        [
            Tool("marketplace:jsdotnet-backlog", DevToolKind.Marketplace, "jsdotnet-backlog", "JSdotNet/Backlog") with
            {
                Setup = new DevToolSetupStep(["Git.Git"], false, false, null, null, "Install the plugins")
            },
            Tool("plugin:backlog-tools", DevToolKind.Plugin, "backlog-tools", "JSdotNet/Backlog:plugins/backlog-tools"),
            Tool("plugin:backlog-desktop", DevToolKind.Plugin, "backlog-desktop", "JSdotNet/Backlog:plugins/backlog-desktop"),
            Tool("plugin:old", DevToolKind.Plugin, "old", "JSdotNet/Backlog:plugins/old") with
            {
                ConfiguredEnabled = false,
                HostStates = [new(DevToolHosts.Claude, true, "1.0", "1.0", "")]
            },
            Tool("cli:openspec", DevToolKind.CliTool, "openspec", "openspec"),
            Tool("cli:playwright-cli", DevToolKind.CliTool, "playwright-cli", "playwright-cli")
        ];

        static DevToolInfo Tool(string key, DevToolKind kind, string name, string source) =>
            new(key, kind, name, source, ConfiguredEnabled: true, Installed: false, "not installed", "1.0", "Not installed") { Hosts = DevToolHosts.Claude };
    }

    [Fact]
    public void A_failed_step_the_guide_has_no_troubleshooting_for_shows_only_the_output()
    {
        using var context = Context(wingetAvailable: true, failing: ["Git.Git"], guide: Guide);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        var output = screen.WaitForElement("[data-testid='devpcs-setup-output-text-app:Git.Git']", TimeSpan.FromSeconds(10));

        Assert.Contains("The harness was told this step fails.", output.TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid='devpcs-setup-help-app:Git.Git']"));
        Assert.Empty(screen.FindAll("[data-testid='devpcs-setup-output-app:Git.Git']"));
    }

    private BunitContext Context(
        bool wingetAvailable,
        IReadOnlyList<string>? failing = null,
        IReadOnlyList<DevToolInfo>? extra = null,
        string? catalogPath = null,
        string? guide = null,
        string devDriveHeading = "Create a Dev Drive")
    {
        var tools = ToolsPaneTests.FakeDevToolService.With(
        [
            Row("Git.Git", "Git", heading: "Install Git"),
            Row("features", "Windows features for WSL 2", admin: true, heading: "Turn on the Windows features for WSL 2"),
            Row("wsl", "Windows Subsystem for Linux", needs: ["features"]),
            Row("dev-drive", "Create the Dev Drive", heading: devDriveHeading) with { ConfirmedByHand = true, Installable = false },
            .. extra ?? []
        ]);

        var simulated = new SimulatedSetupSteps(TimeProvider.System, TimeSpan.Zero, failing, wingetAvailable);
        var scripts = new SetupScripts(() => catalogPath, _temp.Combine("scripts-read.json"));
        var run = new SetupRunCoordinator(tools, new SetupRunStore(_temp.Combine("setup-run.json")), simulated, simulated, simulated, scripts, TimeProvider.System);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<ISetupRun>(run);
        context.Services.AddSingleton<ISetupGuideSource>(new FixedGuide(guide is null ? null : SetupGuide.Parse(guide)));

        return context;
    }

    private static DevToolInfo Scripted(string id, string name, string script, DevToolCommandSpec? check = null) =>
        Row(id, name) with { Setup = new DevToolSetupStep([], false, false, script, check, null) };

    private static DevToolInfo Row(string id, string name, bool admin = false, IReadOnlyList<string>? needs = null, string? heading = null) =>
        new($"app:{id}", DevToolKind.Application, name, "winget", ConfiguredEnabled: true, Installed: false, "not installed", "1.0", "Not installed")
        {
            Hosts = DevToolHosts.None,
            Setup = new DevToolSetupStep(needs ?? [], admin, NeedsRestart: false, null, null, heading)
        };
}
