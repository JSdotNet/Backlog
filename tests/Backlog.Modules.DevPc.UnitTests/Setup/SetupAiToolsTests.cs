using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Setup;
using Microsoft.Extensions.Time.Testing;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The AI tools in a setup run (.devbook/domain/dev-pc-management/requirements.md#setup-run): which rows the
/// check takes, the few steps they become, where those run, and how a failure ends.
/// </summary>
public sealed class SetupAiToolsTests : IDisposable
{
    private const string Backlog = "plugins:JSdotNet/Backlog";

    private readonly TemporaryDirectory _temp = new("devpcs-setup-ai-tools");

    public void Dispose() => _temp.Dispose();

    // ---- The rows taken -------------------------------------------------------------------------

    [Fact]
    public void An_outstanding_tool_is_installed_and_one_that_is_off_here_is_not()
    {
        var review = Review(
            Marketplace("jsdotnet-backlog", known: false),
            Plugin("backlog-tools", version: null),
            Plugin("current", version: "1.0.0"),
            Off(Plugin("not-wanted", version: null)),
            Server("aspire", registered: false),
            Server("registered", registered: true),
            Off(Server("server-off", registered: false)),
            Cli("openspec", installed: false),
            Off(Cli("cli-off", installed: false)));

        Assert.Equal(["marketplace:jsdotnet-backlog", "plugin:backlog-tools"], Rows(review, Backlog));
        Assert.Equal(["mcp:aspire"], Rows(review, "mcp-servers"));
        Assert.Equal(["cli:openspec"], Rows(review, "cli-tools"));
    }

    [Fact]
    public void A_plugin_that_is_off_here_and_still_there_is_taken_off()
    {
        var row = Assert.Single(Step(Review(Marketplace("jsdotnet-backlog", known: true), Off(Plugin("old", version: "1.0.0"))), Backlog).Rows);

        Assert.Equal("old", row.Name);
        Assert.False(row.Installs);
        Assert.Equal(DevToolHosts.Claude, row.TakenOff);
    }

    [Fact]
    public void A_marketplace_that_moved_is_taken_though_its_plugins_are_in_place()
    {
        var review = Review(
            Marketplace("jsdotnet-backlog", known: true) with { MarketplaceMoved = true },
            Plugin("backlog-tools", version: "1.0.0"));

        Assert.Equal(["marketplace:jsdotnet-backlog"], Rows(review, Backlog));
    }

    [Fact]
    public void A_plugin_that_is_on_for_herdr_alone_is_left_to_the_herdr_step()
    {
        var review = Review(
            App("Anthropic.ClaudeCode"),
            Marketplace("jsdotnet-backlog", known: false),
            NotLookedUp(Plugin("backlog-herdr", version: null)) with
            {
                Hosts = DevToolHosts.Claude | DevToolHosts.Herdr,
                EnabledOn = DevToolHosts.Herdr
            });

        Assert.Equal(["marketplace:jsdotnet-backlog"], Rows(review, Backlog));
    }

    [Fact]
    public void A_plugin_that_is_on_for_herdr_alone_is_taken_off_claude_where_it_is_still_there()
    {
        var plugin = Plugin("backlog-herdr", version: "1.0.0") with
        {
            Hosts = DevToolHosts.Claude | DevToolHosts.Herdr,
            EnabledOn = DevToolHosts.Herdr
        };

        var row = Assert.Single(Step(Review(Marketplace("jsdotnet-backlog", known: true), plugin), Backlog).Rows);

        Assert.False(row.Installs);
        Assert.Equal(DevToolHosts.Claude, row.TakenOff);
    }

    [Fact]
    public void Plugins_the_ai_tools_script_manages_give_no_step()
    {
        var review = Review(
            App("Anthropic.ClaudeCode"),
            Marketplace("jsdotnet-backlog", known: false),
            Plugin("backlog-tools", version: null) with { Installable = false, ManagedByScript = DevToolSetupStep.AiToolsScript });

        Assert.Equal(["app:Anthropic.ClaudeCode"], review.Steps.Select(step => step.Key));
    }

    // ---- A program still to come ----------------------------------------------------------------

    /// <summary>With no Claude and no npm to ask, a listing reads a plugin and a server as there and a
    /// command-line tool as unknown.</summary>
    [Fact]
    public void On_a_new_pc_every_tool_that_is_on_is_a_step_after_its_program()
    {
        var review = Review(
            NotLookedUp(Plugin("backlog-tools", version: null)),
            Off(NotLookedUp(Plugin("not-wanted", version: null))),
            Marketplace("jsdotnet-backlog", known: false),
            NotLookedUp(Server("aspire", registered: false)),
            NotLookedUp(Cli("openspec", installed: true)),
            App("OpenJS.NodeJS.LTS"),
            App("Git.Git"),
            App("Anthropic.ClaudeCode"));

        Assert.Equal(["marketplace:jsdotnet-backlog", "plugin:backlog-tools"], Rows(review, Backlog));
        Assert.Equal(["mcp:aspire"], Rows(review, "mcp-servers"));
        Assert.Equal(["cli:openspec"], Rows(review, "cli-tools"));
        Assert.Equal(["app:Anthropic.ClaudeCode", "app:Git.Git"], Step(review, Backlog).Needs);
        Assert.Equal(["app:Anthropic.ClaudeCode"], Step(review, "mcp-servers").Needs);
        Assert.Equal(["app:OpenJS.NodeJS.LTS"], Step(review, "cli-tools").Needs);
        Assert.Equal(["app:OpenJS.NodeJS.LTS", "app:Git.Git", "app:Anthropic.ClaudeCode", Backlog, "mcp-servers", "cli-tools"], review.Steps.Select(step => step.Key));
    }

    [Fact]
    public void A_program_that_only_has_an_update_leaves_the_tools_that_are_in_place_alone()
    {
        var review = Review(
            Behind("Anthropic.ClaudeCode"),
            Behind("Git.Git"),
            Behind("OpenJS.NodeJS.LTS"),
            Marketplace("jsdotnet-backlog", known: true),
            Plugin("backlog-tools", version: "1.0.0"),
            Server("aspire", registered: true),
            Cli("openspec", installed: true));

        Assert.Equal(["app:Anthropic.ClaudeCode", "app:Git.Git", "app:OpenJS.NodeJS.LTS"], review.Steps.Select(step => step.Key));
        Assert.Equal(["Plugins from JSdotNet/Backlog", "MCP servers", "Command-line tools"], review.AlreadyDone);
    }

    [Fact]
    public void A_missing_tool_still_waits_for_the_update_of_its_program()
    {
        var step = Step(Review(Behind("OpenJS.NodeJS.LTS"), Cli("openspec", installed: false), Cli("current", installed: true)), "cli-tools");

        Assert.Equal(["cli:openspec"], step.Rows.Select(row => row.Key));
        Assert.Equal(["app:OpenJS.NodeJS.LTS"], step.Needs);
    }

    [Fact]
    public void A_command_line_tool_the_list_names_no_way_to_install_is_neither_offered_nor_called_done()
    {
        var review = Review(Cli("by-hand", installed: false) with { Installable = false }, Cli("openspec", installed: true));

        Assert.Empty(review.Steps);
        Assert.Empty(review.AlreadyDone);
    }

    // ---- A few steps ----------------------------------------------------------------------------

    [Fact]
    public void Each_plugin_repository_is_one_step_with_its_marketplace_first()
    {
        var review = Review(
            Plugin("backlog-tools", version: null),
            Plugin("delivery", version: "0.9.0", repository: "JSdotNet/devbook"),
            Marketplace("jsdotnet-backlog", known: false),
            Server("aspire", registered: false),
            Server("app-defaults", registered: false),
            Cli("openspec", installed: false));

        Assert.Equal([Backlog, "plugins:JSdotNet/devbook", "mcp-servers", "cli-tools"], review.Steps.Select(step => step.Key));
        Assert.Equal(["Plugins from JSdotNet/Backlog", "Plugins from JSdotNet/devbook", "MCP servers", "Command-line tools"], review.Steps.Select(step => step.Name));
        Assert.Equal(["marketplace:jsdotnet-backlog", "plugin:backlog-tools"], Rows(review, Backlog));
        Assert.Equal(["mcp:aspire", "mcp:app-defaults"], Rows(review, "mcp-servers"));
        Assert.All(review.Steps, step => Assert.Equal(SetupStepGroup.Installs, step.Group));
    }

    [Fact]
    public void A_step_with_nothing_to_do_is_not_offered()
    {
        var review = Review(
            Marketplace("jsdotnet-backlog", known: true),
            Plugin("backlog-tools", version: "1.0.0"),
            Server("aspire", registered: true),
            Cli("openspec", installed: true));

        Assert.Empty(review.Steps);
        Assert.Equal(["Plugins from JSdotNet/Backlog", "MCP servers", "Command-line tools"], review.AlreadyDone);
    }

    [Fact]
    public void A_tool_that_could_not_be_looked_up_is_not_called_done()
    {
        var review = Review(NotLookedUp(Server("aspire", registered: true)) with { Setup = null }, NotLookedUp(Cli("openspec", installed: true)) with { Setup = null });

        Assert.Empty(review.Steps);
        Assert.Empty(review.AlreadyDone);
    }

    // ---- Claude's rules -------------------------------------------------------------------------

    [Fact]
    public void The_rules_step_runs_after_the_step_that_holds_its_plugin()
    {
        var review = Review(Marketplace("jsdotnet-backlog", known: false), Plugin("backlog-tools", version: null), App("stop-programs"), Rules(), App("last"));

        Assert.Equal([Backlog], Step(review, "app:claude-permissions").Needs);
        Assert.Equal(["app:stop-programs", Backlog, "app:claude-permissions", "app:last"], review.Steps.Select(step => step.Key));
    }

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData(null, false)]
    [InlineData("1.0.0", false)]
    public void A_plugin_that_is_installed_or_off_here_holds_back_no_rules(string? version, bool on)
    {
        var plugin = Plugin("backlog-tools", version);
        var review = Review(Marketplace("jsdotnet-backlog", known: false), on ? plugin : Off(plugin), Rules());

        Assert.Empty(Step(review, "app:claude-permissions").Needs);
    }

    /// <summary>The step still acts on the plugin, for a reason the rules do not depend on.</summary>
    [Theory]
    [InlineData("behind")]
    [InlineData("left in Copilot")]
    [InlineData("switched off")]
    [InlineData("Git still to come")]
    public void A_plugin_claude_has_already_holds_back_no_rules_whatever_its_step_still_does(string why)
    {
        var current = Plugin("backlog-tools", version: "1.0.0");
        var plugin = why switch
        {
            "behind" => Plugin("backlog-tools", version: "0.9.0"),
            "left in Copilot" => current with
            {
                Hosts = DevToolHosts.Default,
                EnabledOn = DevToolHosts.Claude,
                HostStates = [.. current.HostStates, new(DevToolHosts.Copilot, true, "1.0.0", "1.0.0", "")]
            },
            "switched off" => current with { HostStates = [current.HostStates[0] with { SwitchedOff = true }] },
            _ => current
        };

        var review = why == "Git still to come"
            ? Review(App("Git.Git"), Marketplace("jsdotnet-backlog", known: true), plugin, Rules())
            : Review(Marketplace("jsdotnet-backlog", known: true), plugin, Rules());

        Assert.Contains("plugin:backlog-tools", Rows(review, Backlog));
        Assert.Empty(Step(review, "app:claude-permissions").Needs);
    }

    [Fact]
    public void The_rules_step_waits_for_a_plugin_nobody_could_look_up_yet()
    {
        var review = Review(App("Anthropic.ClaudeCode"), Marketplace("jsdotnet-backlog", known: false), NotLookedUp(Plugin("backlog-tools", version: null)), Rules());

        Assert.Equal([Backlog], Step(review, "app:claude-permissions").Needs);
    }

    [Fact]
    public void A_need_names_an_application_before_a_plugin_of_the_same_name()
    {
        var review = Review(Plugin("herdr", version: null), App("herdr"), App("after", "herdr"));

        Assert.Equal(["app:herdr"], Step(review, "app:after").Needs);
    }

    // ---- A failure ------------------------------------------------------------------------------

    [Fact]
    public async Task A_failed_plugin_step_holds_back_only_claudes_rules_until_it_is_tried_again()
    {
        var tools = FakeDevToolService.With(Marketplace("jsdotnet-backlog", known: false), Plugin("backlog-tools", version: null), Cli("openspec", installed: false), Rules() with { Installable = true });
        tools.Refusals["plugin:backlog-tools"] = "Claude: not found.";
        var run = Coordinator(tools);

        await run.StartAsync(await run.ReviewAsync(Ct), [], Ct);
        await run.Completion;

        Assert.Equal(SetupStepStatus.Failed, run.Current!.Find(Backlog)!.Status);
        Assert.Equal(SetupStepStatus.HeldBack, run.Current.Find("app:claude-permissions")!.Status);
        Assert.Equal(SetupStepStatus.Done, run.Current.Find("cli-tools")!.Status);

        tools.Refusals.Clear();
        await run.RetryAsync(Backlog, Ct);
        await run.Completion;

        Assert.All(run.Current.Steps, step => Assert.Equal(SetupStepStatus.Done, step.Status));
    }

    [Fact]
    public async Task One_failed_tool_is_named_with_its_reason_and_does_not_stop_the_others()
    {
        var tools = FakeDevToolService.With();
        tools.Refusals["mcp:aspire"] = "aspire: The Claude CLI was not found on this machine.";
        tools.Refusals["mcp:other"] = "No answer.";

        var outcome = await Runner(tools, out _).RunAsync(StepOf("aspire", "app-defaults", "other"), Ct);

        Assert.Equal(["mcp:aspire", "mcp:app-defaults", "mcp:other"], tools.Updated);
        Assert.Equal(SetupStepResult.Failed, outcome.Result);
        Assert.Equal("2 of 3 failed. aspire: The Claude CLI was not found on this machine. other: No answer", outcome.Message);
    }

    [Fact]
    public async Task The_output_of_a_step_holds_every_command_of_its_tools()
    {
        var tools = FakeDevToolService.With() with { Commands = [new DevToolCommand("claude mcp add", 0, "Added")] };

        var outcome = await Runner(tools, out _).RunAsync(StepOf("aspire", "app-defaults"), Ct);

        Assert.Equal(SetupStepResult.Done, outcome.Result);
        Assert.Equal("Done", outcome.Message);
        Assert.Equal(2, outcome.Output.Split("> claude mcp add").Length - 1);
    }

    [Fact]
    public void The_tools_of_a_step_survive_the_saved_run_and_an_older_run_opens_without_them()
    {
        var store = new SetupRunStore(_temp.Combine("setup-run.json"));
        var review = Review(Marketplace("jsdotnet-backlog", known: true), Off(Plugin("old", version: "1.0.0")), App("git"));
        store.Save(SetupRunEngine.Start(review, [], Noon));

        Assert.Equal(new SetupStepRow("plugin:old", "old") { Installs = false, TakenOff = DevToolHosts.Claude }, Assert.Single(store.Load()!.Find(Backlog)!.Rows));

        File.WriteAllText(_temp.Combine("setup-run.json"), """
            {
              "startedAt": "2026-12-21T12:00:00+00:00",
              "steps": [ { "key": "app:git", "name": "Git", "group": "installs", "needs": [], "script": null, "provider": "winget", "status": "waiting" } ],
              "byHand": [],
              "alreadyDone": []
            }
            """);

        Assert.Empty(Assert.Single(store.Load()!.Steps).Rows);
    }

    // ---- Finding the programs -------------------------------------------------------------------

    [Fact]
    public async Task A_program_an_earlier_step_installed_is_found_without_restarting_the_app()
    {
        string? seen = null;
        FakePath? path = null;
        var tools = FakeDevToolService.With() with { OnUpdate = _ => seen = path!.Process };
        var runner = Runner(tools, out path);
        path.Process = @"C:\Windows;C:\OnlyHere";
        path.Machine = @"C:\Windows\;C:\Program Files\nodejs";
        path.User = @"C:\Users\me\WinGet\Links";

        await runner.RunAsync(StepOf("aspire"), Ct);

        Assert.Equal(@"C:\Windows\;C:\Program Files\nodejs;C:\Users\me\WinGet\Links;C:\OnlyHere", seen);
    }

    [Fact]
    public async Task A_step_that_runs_a_script_leaves_the_path_to_the_script()
    {
        var runner = Runner(FakeDevToolService.With(), out var path);
        path.Process = @"C:\Windows";
        path.Machine = @"C:\Windows;C:\New";

        await runner.RunAsync(new SetupStepRecord("app:rules", "Rules", SetupStepGroup.Installs, [], "gone.ps1", "manual"), Ct);

        Assert.Equal(@"C:\Windows", path.Process);
    }

    [Fact]
    public async Task A_program_that_is_still_missing_fails_the_step()
    {
        var tools = FakeDevToolService.With();
        tools.Refusals["mcp:aspire"] = "The Claude CLI was not found on this machine.";

        var outcome = await Runner(tools, out _).RunAsync(StepOf("aspire"), Ct);

        Assert.Equal(SetupStepResult.Failed, outcome.Result);
        Assert.Equal("1 of 1 failed. aspire: The Claude CLI was not found on this machine", outcome.Message);
    }

    // ---- The simulated run ----------------------------------------------------------------------

    [Fact]
    public async Task The_harness_fails_an_ai_tools_step_by_its_key_and_starts_nothing()
    {
        var simulated = new SimulatedSetupSteps(new FakeTimeProvider(Noon), TimeSpan.Zero, ["mcp-servers"]);

        var outcome = await simulated.RunAsync(StepOf("aspire", "app-defaults"), Ct);

        Assert.Equal(SetupStepResult.Failed, outcome.Result);
        Assert.StartsWith("1 of 2 failed. aspire: ", outcome.Message, StringComparison.Ordinal);
    }

    // ---- Helpers --------------------------------------------------------------------------------

    private static readonly DateTimeOffset Noon = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SetupReview Review(params DevToolInfo[] tools) => SetupPlan.Review(tools, wingetAvailable: true);

    private static SetupStepRecord Step(SetupReview review, string key) => Assert.Single(review.Steps, step => step.Key == key);

    private static IReadOnlyList<string> Rows(SetupReview review, string key) => [.. Step(review, key).Rows.Select(row => row.Key)];

    private static SetupStepRecord StepOf(params string[] servers) =>
        new("mcp-servers", "MCP servers", SetupStepGroup.Installs, [], null, string.Empty)
        {
            Rows = [.. servers.Select(name => new SetupStepRow($"mcp:{name}", name))]
        };

    /// <summary>A missing application row, a step of the run.</summary>
    private static DevToolInfo App(string id, params string[] needs) =>
        new($"app:{id}", DevToolKind.Application, id, "winget", ConfiguredEnabled: true, Installed: false, DevToolOutput.NotInstalled, "1.0", "Not installed")
        {
            Hosts = DevToolHosts.None,
            Setup = new DevToolSetupStep(needs, false, false, null, null, null)
        };

    /// <summary>An application that is there with a newer version to install, a step of the run too.</summary>
    private static DevToolInfo Behind(string id) => App(id) with { Installed = true, InstalledVersion = "0.9" };

    private static DevToolInfo Rules() => App("claude-permissions", "backlog-tools");

    private static DevToolInfo Marketplace(string name, bool known) =>
        new($"marketplace:{name}", DevToolKind.Marketplace, name, "https://github.com/JSdotNet/Backlog.git", ConfiguredEnabled: true, Installed: known, "", DevToolOutput.NoVersion, "")
        {
            Hosts = DevToolHosts.Claude,
            Setup = new DevToolSetupStep(["Anthropic.ClaudeCode", "Git.Git"], false, false, null, null, null)
        };

    /// <summary>A plugin on for Claude whose newest version is 1.0.0; a null version is one Claude has not got.</summary>
    private static DevToolInfo Plugin(string name, string? version, string repository = "JSdotNet/Backlog") =>
        new($"plugin:{name}", DevToolKind.Plugin, name, $"{repository}:plugins/{name}", ConfiguredEnabled: true, Installed: version is not null, version ?? DevToolOutput.NotInstalled, "1.0.0", "")
        {
            Hosts = DevToolHosts.Claude,
            HostStates = [new(DevToolHosts.Claude, version is not null, version ?? DevToolOutput.NotInstalled, "1.0.0", "")]
        };

    /// <summary>A server registered by its command, with Claude's own answer about the registration.</summary>
    private static DevToolInfo Server(string name, bool registered) =>
        new($"mcp:{name}", DevToolKind.McpServer, name, name, ConfiguredEnabled: true, Installed: registered, name, DevToolOutput.NoVersion, "")
        {
            Hosts = DevToolHosts.Claude,
            Installable = false,
            HostStates =
            [
                new(DevToolHosts.Claude, true, name, DevToolOutput.NoVersion, ""),
                new(DevToolHosts.Claude, registered, registered ? name : DevToolOutput.NotInstalled, DevToolOutput.NoVersion, "")
            ],
            Setup = new DevToolSetupStep(["Anthropic.ClaudeCode"], false, false, null, null, null)
        };

    private static DevToolInfo Cli(string name, bool installed) =>
        new($"cli:{name}", DevToolKind.CliTool, name, name, ConfiguredEnabled: true, Installed: installed, installed ? "1.0.0" : DevToolOutput.NotInstalled, installed ? "1.0.0" : DevToolOutput.Unknown, "")
        {
            Hosts = DevToolHosts.None,
            Setup = new DevToolSetupStep(["OpenJS.NodeJS.LTS"], false, false, null, null, null)
        };

    private static DevToolInfo Off(DevToolInfo tool) => tool with { ConfiguredEnabled = false };

    /// <summary>The row as a listing gives it when the program that answers for it is not on this PC.</summary>
    private static DevToolInfo NotLookedUp(DevToolInfo tool) => tool.Kind switch
    {
        DevToolKind.McpServer => tool with { Installed = true, HostStates = [tool.HostStates[0]] },
        DevToolKind.CliTool => tool with { Installed = true, InstalledVersion = DevToolOutput.Unknown, AvailableVersion = DevToolOutput.Unknown },
        _ => tool with { Installed = true, HostStates = [], InstalledVersion = DevToolOutput.Unknown, AvailableVersion = DevToolOutput.Unknown }
    };

    private WindowsSetupStepRunner Runner(FakeDevToolService tools, out FakePath path)
    {
        var fake = path = new FakePath();
        var catalog = _temp.Combine("list", "ai-tools.json");
        return new WindowsSetupStepRunner(tools, () => catalog, new ElevatedStepRunner(_temp.Combine("elevated")), DevToolProcessRunner.Instance, fake.Path);
    }

    private SetupRunCoordinator Coordinator(FakeDevToolService tools)
    {
        var simulated = new SimulatedSetupSteps(new FakeTimeProvider(Noon), TimeSpan.Zero);
        return new SetupRunCoordinator(
            tools,
            new SetupRunStore(_temp.Combine("setup-run.json")),
            Runner(tools, out _),
            simulated,
            simulated,
            new SetupScripts(() => null, _temp.Combine("scripts-read.json")),
            new FakeTimeProvider(Noon));
    }

    /// <summary>The PATH of this process, the PC and the user, held in memory.</summary>
    private sealed class FakePath
    {
        public FakePath() => Path = new ProcessPath(
            target => target switch
            {
                EnvironmentVariableTarget.Machine => Machine,
                EnvironmentVariableTarget.User => User,
                _ => Process
            },
            value => Process = value);

        public ProcessPath Path { get; }

        public string? Process { get; set; }

        public string? Machine { get; set; }

        public string? User { get; set; }
    }
}
