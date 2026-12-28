using Backlog.Modules.DevPc.Cli;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Setup;
using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.Modules.DevPc.UnitTests.Setup;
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

    [Fact]
    public void A_step_in_place_that_was_not_checked_yet_says_its_check_runs_first()
    {
        var folders = WriteScript("test-pc.ps1", "Test-Path D:\\worktrees");
        using var context = Context(wingetAvailable: true, extra: [InPlace("worktree-folders", "Worktree folders", checkScript: "test-pc.ps1")], catalogPath: folders);
        var screen = context.Render<DevPcsSetupScreen>();

        var pick = screen.WaitForElement("[data-testid='devpcs-setup-pick-app:worktree-folders']");

        Assert.Contains(
            "Already on this PC, not checked yet. Its check runs first, and its script only if something is left to do",
            pick.TextContent,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_review_names_the_steps_in_place_whose_check_could_not_run()
    {
        var folders = WriteScript("other.ps1", "# another script");
        using var context = Context(wingetAvailable: true, extra: [InPlace("docker", "Docker Desktop", checkScript: "gone.ps1")], catalogPath: folders);
        var screen = context.Render<DevPcsSetupScreen>();

        Assert.Equal(
            "Already on this PC: 1 of your list's steps. Not checked: Docker Desktop.",
            screen.WaitForElement("[data-testid=devpcs-setup-already]").TextContent.Trim());
    }

    [Fact]
    public void The_done_screen_names_a_step_that_ended_without_an_answer_from_its_check_as_not_checked()
    {
        var review = new SetupReview(true, [Step("Git"), Step("Docker Desktop") with { InPlace = true }], [], [], string.Empty);
        var state = SetupRunEngine.Start(review, [], DateTimeOffset.UnixEpoch);
        state = SetupRunEngine.Complete(state, "app:Git", new SetupStepOutcome(SetupStepResult.Done, "Done"), DateTimeOffset.UnixEpoch);
        state = SetupRunEngine.Complete(state, "app:Docker Desktop", new SetupStepOutcome(SetupStepResult.Done, "Done, not checked") { AlreadyDone = true, NotChecked = true }, DateTimeOffset.UnixEpoch);
        using var context = Context(new ShownRun(state, running: false));

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.Equal("Git", screen.Find("[data-testid=devpcs-setup-done-list]").TextContent.Trim());
        Assert.StartsWith("Docker Desktop.", screen.Find("[data-testid=devpcs-setup-not-checked]").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal("Dev PCs finished 1 of its 2 steps. 1 not checked.", screen.Find("[data-testid=devpcs-setup-done-summary]").TextContent.Trim());
    }

    [Fact]
    public void The_done_screen_names_a_step_the_review_could_not_check_as_not_checked()
    {
        var folders = WriteScript("other.ps1", "# another script");
        using var context = Context(wingetAvailable: true, extra: [InPlace("docker", "Docker Desktop", checkScript: "gone.ps1")], catalogPath: folders);
        var screen = context.Render<DevPcsSetupScreen>();
        screen.WaitForElement("[data-testid=devpcs-setup-start]").Click();

        screen.WaitForElement("[data-testid=devpcs-setup-done-heading]", TimeSpan.FromSeconds(10));

        Assert.DoesNotContain("Docker Desktop", screen.Find("[data-testid=devpcs-setup-done-list]").TextContent, StringComparison.Ordinal);
        Assert.StartsWith("Docker Desktop.", screen.Find("[data-testid=devpcs-setup-not-checked]").TextContent.Trim(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Dev PCs finished 1 of its 2 steps. 3 not checked.")]
    [InlineData(false, "Dev PCs finished 1 of its 1 steps. 2 not checked.")]
    public void The_done_screen_counts_every_step_it_names_as_not_checked(bool stepEndedUnchecked, string summary)
    {
        var git = Step("Git") with { Status = SetupStepStatus.Done };
        var wsl = Step("WSL") with { Status = SetupStepStatus.Done, InPlace = true };
        var state = new SetupRunState(DateTimeOffset.UnixEpoch, stepEndedUnchecked ? [git, wsl] : [git], [], ["Docker Desktop", "herdr"])
        {
            NotChecked = ["Docker Desktop", "herdr"],
            Finished = true
        };
        using var context = Context(new ShownRun(state, running: false));

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.Equal(summary, screen.Find("[data-testid=devpcs-setup-done-summary]").TextContent.Trim());
    }

    [Fact]
    public void A_step_by_hand_holds_up_a_step_in_place_only_if_its_check_finds_something_left_to_do()
    {
        var folders = WriteScript("test-pc.ps1", "Test-Path D:\\worktrees");
        var inPlace = InPlace("caches", "Package caches", checkScript: "test-pc.ps1");
        using var context = Context(
            wingetAvailable: true,
            extra: [Row("folders", "Folders", needs: ["dev-drive"]), inPlace with { Setup = inPlace.Setup! with { Needs = ["dev-drive"] } }],
            catalogPath: folders);

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.Contains(
            "Folders, Package caches (only if its check finds something left to do) wait until it is done.",
            screen.WaitForElement("[data-testid='devpcs-setup-first-app:dev-drive']").TextContent,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Restarts this PC once if its script runs")]
    [InlineData(false, "Restarts this PC once")]
    public void The_restart_of_a_step_whose_check_runs_first_is_only_possible(bool inPlace, string note)
    {
        var folders = WriteScript("test-pc.ps1", "Test-Path D:\\worktrees");
        var row = inPlace ? InPlace("wsl2", "WSL 2", checkScript: "test-pc.ps1") : Scripted("wsl2", "WSL 2", "wsl2.ps1", new DevToolCommandSpec("check", []));
        using var context = Context(wingetAvailable: true, extra: [row with { Setup = row.Setup! with { NeedsRestart = true } }], catalogPath: folders);

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.EndsWith(note, screen.WaitForElement("[data-testid='devpcs-setup-pick-app:wsl2'] small").TextContent.Trim(), StringComparison.Ordinal);
    }

    private static DevToolInfo InPlace(string id, string name, string checkScript) =>
        Scripted(id, name, $"{id}.ps1", new DevToolCommandSpec("powershell", ["-File", checkScript])) with { Installed = true, InstalledVersion = "1.0" };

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

    [Fact]
    public void A_step_not_installed_before_the_restart_reads_as_not_installed_yet_and_is_not_counted_as_done()
    {
        using var context = Context(ShownRun.Of(running: true, Step("Git") with { Status = SetupStepStatus.Done }, NotInstalledYet("Runtime")));

        var screen = context.Render<DevPcsSetupScreen>();

        var word = screen.Find("[data-testid='devpcs-setup-step-app:Runtime'] .devpcs-setup__word");
        Assert.Equal("Runtime is not installed yet. Restart this PC, then try again.", word.TextContent.Trim());
        Assert.DoesNotContain("devpcs-setup__word--done", word.ClassList);
        Assert.StartsWith("1 of 2 done.", screen.Find("[data-testid=devpcs-setup-run-summary]").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal("1", screen.Find("[role=progressbar]").GetAttribute("aria-valuenow"));
        Assert.Single(screen.FindAll(".devpcs-setup__seg--done"));
    }

    [Fact]
    public void The_restart_says_which_step_is_not_installed_yet()
    {
        using var context = Context(ShownRun.Of(running: false, NotInstalledYet("Runtime")));

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.Equal("Runtime is not installed yet. It runs again after the restart.", screen.Find("[data-testid=devpcs-setup-runs-again]").TextContent.Trim());
        Assert.Contains("0 of 1 done.", screen.Markup, StringComparison.Ordinal);
        Assert.Contains("Dev PCs opens and continues with Runtime.", screen.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("to finish Runtime", screen.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_without_a_list_says_why_and_continues_once_there_is_one()
    {
        using var pc = new SavedRunOnThisPc();
        var (run, list) = pc.OpenApp();
        using var context = Context(run, list);
        var screen = context.Render<DevPcsSetupScreen>();

        var problem = screen.WaitForElement("[data-testid=devpcs-setup-list-problem]", TimeSpan.FromSeconds(10));
        Assert.Contains("There is no folder", problem.TextContent, StringComparison.Ordinal);
        Assert.Contains("No copy of the list was kept on this PC yet.", problem.TextContent, StringComparison.Ordinal);
        Assert.Empty(screen.FindAll("[data-testid^=devpcs-setup-failed-]"));

        pc.WriteList();
        screen.Find("[data-testid=devpcs-setup-continue]").Click();

        screen.WaitForElement("[data-testid=devpcs-setup-done-heading]", TimeSpan.FromSeconds(10));
        Assert.Equal("Worktree folders", screen.Find("[data-testid=devpcs-setup-done-list]").TextContent.Trim());
    }

    [Fact]
    public void Steps_that_wait_for_a_restart_put_off_leave_the_run_at_its_end()
    {
        var features = Step("Features") with { Status = SetupStepStatus.RestartNeeded };
        using var context = Context(ShownRun.Of(running: false, deferred: true, features, Step("Docker") with { Needs = [features.Key] }));

        var screen = context.Render<DevPcsSetupScreen>();

        Assert.NotNull(screen.Find("[data-testid=devpcs-setup-done-restart]"));
    }

    private static SetupStepRecord Step(string id) => new($"app:{id}", id, SetupStepGroup.Installs, [], null, "winget");

    /// <summary>A step winget could not install before a restart, as the tools service words it.</summary>
    private static SetupStepRecord NotInstalledYet(string id) => Step(id) with
    {
        Status = SetupStepStatus.RestartNeeded,
        RunsAgainAfterRestart = true,
        Message = $"{id} is not installed yet. Restart this PC, then try again."
    };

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
        context.Services.AddSingleton<IDevPcsToolList>(new NoToolList());
        context.Services.AddSingleton<ISetupGuideSource>(new FixedGuide(guide is null ? null : SetupGuide.Parse(guide)));

        return context;
    }

    private static BunitContext Context(ISetupRun run, IDevPcsToolList? list = null)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(run);
        context.Services.AddSingleton(list ?? new NoToolList());
        context.Services.AddSingleton<ISetupGuideSource>(new FixedGuide(null));

        return context;
    }

    /// <summary>A run that only stands where it is told to.</summary>
    private sealed class ShownRun(SetupRunState state, bool running) : ISetupRun
    {
        public SetupRunState? Current => state;

        public bool IsRunning => running;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        /// <summary>A run of <paramref name="steps"/>, with a restart asked for when a step waits for one.</summary>
        public static ShownRun Of(bool running, params SetupStepRecord[] steps) => Of(running, deferred: false, steps);

        /// <inheritdoc cref="Of(bool, SetupStepRecord[])"/>
        public static ShownRun Of(bool running, bool deferred, params SetupStepRecord[] steps) =>
            new(
                new SetupRunState(DateTimeOffset.UnixEpoch, steps, [], [])
                {
                    RestartRequestedAt = steps.Any(step => step.Status is SetupStepStatus.RestartNeeded) ? DateTimeOffset.UnixEpoch : null,
                    RestartDeferred = deferred
                },
                running);

        public Task<bool> ResumeAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<SetupReview> ReviewAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task StartAsync(SetupReview review, IReadOnlyCollection<string> leftOut, CancellationToken ct = default) => throw new NotSupportedException();

        public Task RetryAsync(string key, CancellationToken ct = default) => throw new NotSupportedException();

        public void RequestStop() => throw new NotSupportedException();

        public Task<(bool Restarting, string Message)> RestartNowAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task RestartLaterAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task SetHandDoneAsync(string key, bool done, CancellationToken ct = default) => throw new NotSupportedException();

        public Task DiscardAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    /// <summary>A tool list never read.</summary>
    private sealed class NoToolList : IDevPcsToolList
    {
        public ToolListReading? Current => null;

        public event Action? Reloaded
        {
            add { }
            remove { }
        }

        public Task<ToolListReading> ReloadAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<DevToolCatalog> PeekAsync(CancellationToken ct = default) => throw new NotSupportedException();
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
