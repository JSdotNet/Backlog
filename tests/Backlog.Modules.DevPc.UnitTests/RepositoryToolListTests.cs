using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.Setup;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The tool list this repository ships under <c>.tools/</c>, read the way the app reads it: it
/// loads, and every script and guide heading a row names is there beside it (local ADR 0103).
/// </summary>
public sealed class RepositoryToolListTests
{
    private static readonly string ToolsFolder = RepositoryRoot.Directory(".tools");

    private static JsonObject ReadList()
    {
        var json = File.ReadAllText(RepositoryRoot.File(".tools", "ai-tools.json"));
        Assert.True(DevToolConfiguration.TryReadCatalog(json, out var root, out var error), error);
        return root;
    }

    private static IEnumerable<JsonObject> Rows(JsonObject root) =>
        new[] { "plugins", "mcpServers", "applications", "cliTools" }
            .SelectMany(name => root[name] as JsonArray ?? [])
            .Concat(DevToolConfiguration.MarketplaceEntries(root))
            .OfType<JsonObject>();

    [Fact]
    public void The_list_states_the_current_format_and_nothing_refuses_it()
    {
        var root = ReadList();

        Assert.Equal(DevToolListFormat.Current, DevToolListFormat.Of(root));
        Assert.Null(DevToolConfiguration.ListRefusal(root, "read"));
    }

    /// <summary>A PC set up through winget would otherwise keep showing a second row as missing.</summary>
    [Fact]
    public void The_aspire_cli_is_listed_once_and_winget_installs_it()
    {
        var root = ReadList();

        Assert.DoesNotContain(DevToolConfiguration.ReadCliTools(root), tool => $"{tool.Name} {tool.Source} {tool.Command}".Contains("aspire", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(DevToolProvider.Winget, Assert.Single(DevToolConfiguration.ReadApplications(root), row => row.Name == "Aspire CLI").Provider);
    }

    [Fact]
    public void Every_script_a_row_names_is_in_the_scripts_folder()
    {
        var scripts = Rows(ReadList())
            .Select(DevToolConfiguration.ReadSetupStep)
            .Select(step => step?.Script)
            .OfType<string>()
            .ToArray();

        Assert.NotEmpty(scripts);
        Assert.All(scripts, script => Assert.True(
            File.Exists(Path.Combine(ToolsFolder, DevToolConfiguration.ScriptsFolderName, script)),
            $"The list names the script {script}, which is not in .tools/scripts."));
    }

    /// <summary>The disk-space feature runs only the worktree script the list names (local ADR 0103 §3).</summary>
    [Fact]
    public void The_worktree_script_the_list_names_is_in_the_scripts_folder()
    {
        var script = DevToolConfiguration.ReadWorktreeScript(ReadList());

        Assert.NotNull(script);
        Assert.True(File.Exists(Path.Combine(ToolsFolder, DevToolConfiguration.ScriptsFolderName, script)), $"The list names the worktree script {script}, which is not in .tools/scripts.");
    }

    [Fact]
    public void Every_script_a_check_runs_is_in_the_scripts_folder()
    {
        var scripts = Rows(ReadList())
            .Select(DevToolConfiguration.ReadSetupStep)
            .SelectMany(step => DevToolSetupStep.ScriptsOf(step?.Check))
            .Distinct()
            .ToArray();

        Assert.Contains("test-developerlaptopsetup.ps1", scripts);
        Assert.All(scripts, script => Assert.True(
            File.Exists(Path.Combine(ToolsFolder, DevToolConfiguration.ScriptsFolderName, script)),
            $"A check runs the script {script}, which is not in .tools/scripts."));
    }

    /// <summary>herdr installs its mods from a Backlog checkout, which a step of its own makes; npm's
    /// cache is set once Node.js is there.</summary>
    [Theory]
    [InlineData("herdr", "backlog-checkout")]
    [InlineData("package-caches-on-dev-drive", "OpenJS.NodeJS.LTS")]
    public void A_script_step_needs_the_row_its_script_relies_on(string id, string need)
    {
        var row = Rows(ReadList()).Single(row => (string?)row["id"] == id);

        Assert.Contains(need, DevToolConfiguration.ReadSetupStep(row)!.Needs);
    }

    [Fact]
    public void The_backlog_checkout_is_a_step_that_runs_its_script()
    {
        var step = DevToolConfiguration.ReadSetupStep(Rows(ReadList()).Single(row => (string?)row["id"] == "backlog-checkout"))!;

        Assert.Equal("new-backlogcheckout.ps1", step.Script);
        Assert.NotNull(step.Check);
    }

    /// <summary>The list runs small scripts for what a plugin row does not do. The AI tools script would
    /// make the plugin rows read-only. Closing programs has no check, so it runs only when ticked.</summary>
    [Fact]
    public void Each_part_of_the_ai_tools_is_a_step_of_its_own_and_the_ai_tools_script_is_none()
    {
        var steps = Rows(ReadList())
            .Select(DevToolConfiguration.ReadSetupStep)
            .Where(step => step?.Script is not null)
            .ToDictionary(step => step!.Script!, step => step!.Check is not null);

        Assert.DoesNotContain(DevToolSetupStep.AiToolsScript, steps.Keys);
        Assert.False(steps["stop-pluginprocesses.ps1"]);
        Assert.All(
            (string[])["update-renamedmarketplaces.ps1", "update-herdrplugins.ps1", "merge-claudepermissions.ps1", "remove-duplicateprojectplugins.ps1"],
            script => Assert.True(steps[script], $"{script} has no check."));
    }

    [Fact]
    public void Every_guide_heading_a_row_names_is_a_heading_of_the_guide()
    {
        var headings = File.ReadAllLines(RepositoryRoot.File(".tools", "developer-pc-guide.md"))
            .Where(line => line.StartsWith('#'))
            .Select(line => line.TrimStart('#').Trim())
            .ToHashSet(StringComparer.Ordinal);

        var named = Rows(ReadList())
            .Select(DevToolConfiguration.ReadSetupStep)
            .Select(step => step?.GuideHeading)
            .OfType<string>()
            .Distinct()
            .ToArray();

        Assert.NotEmpty(named);
        Assert.All(named, heading => Assert.True(headings.Contains(heading), $"The guide has no heading \"{heading}\"."));
    }

    [Fact]
    public void Every_row_a_row_needs_is_in_the_list()
    {
        var root = ReadList();
        var ids = Rows(root)
            .Select(row => (string?)row["id"] ?? (string?)row["name"])
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        var needs = Rows(root)
            .Select(DevToolConfiguration.ReadSetupStep)
            .SelectMany(step => step?.Needs ?? [])
            .Distinct()
            .ToArray();

        Assert.NotEmpty(needs);
        Assert.All(needs, need => Assert.Contains(need, ids));
    }

    /// <summary>The setup run and the Applications tab both keep the list's order, so the list is written
    /// in the order the rows are installed.</summary>
    [Fact]
    public void Every_application_comes_after_the_rows_it_needs()
    {
        var applications = (ReadList()["applications"] as JsonArray ?? []).OfType<JsonObject>().ToArray();
        var ids = applications.Select(row => (string)row["id"]!).ToList();

        Assert.All(applications, row => Assert.All(
            DevToolConfiguration.ReadSetupStep(row)?.Needs ?? [],
            need => Assert.True(ids.IndexOf(need) < ids.IndexOf((string)row["id"]!), $"{row["id"]} is listed before {need}, which it needs.")));
    }

    /// <summary>The check of a new PC over this list: no program is there yet.</summary>
    private static async Task<SetupReview> ReviewOfANewPcAsync()
    {
        using var folder = new TemporaryDirectory("devpcs-repository-list");
        var list = folder.Combine("ai-tools.json");
        File.Copy(RepositoryRoot.File(".tools", "ai-tools.json"), list);
        var listed = await DevToolService.CatalogOnly(list, new PcFolder("pc-1", "NEW-PC"), folder.Combine("this-pc.json")).ListAsync(TestContext.Current.CancellationToken);

        return SetupPlan.Review(listed.Tools, wingetAvailable: true);
    }

    [Fact]
    public async Task On_a_new_pc_each_ai_tools_step_of_the_list_needs_its_program()
    {
        var steps = (await ReviewOfANewPcAsync()).Steps.Where(step => step.Rows.Count > 0).ToDictionary(step => step.Key);

        Assert.Equal(
            new HashSet<string>
            {
                "plugins:JSdotNet/ai-plugins", "plugins:JSdotNet/devbook", "plugins:JSdotNet/herdr-ide", "plugins:JSdotNet/Backlog",
                "plugins:JSdotNet/app-defaults", "plugins:bradautomates/claude-video", "mcp-servers", "cli-tools"
            },
            steps.Keys.ToHashSet());
        Assert.Equal(["app:OpenJS.NodeJS.LTS"], steps["cli-tools"].Needs);
        Assert.Equal(["app:Anthropic.ClaudeCode"], steps["mcp-servers"].Needs);
        Assert.All(steps.Values.Where(step => step.Key.StartsWith("plugins:", StringComparison.Ordinal)), step => Assert.Equal(["app:Anthropic.ClaudeCode", "app:Git.Git"], step.Needs));
    }

    [Fact]
    public async Task The_rules_step_of_the_list_comes_after_the_step_that_brings_backlog_tools()
    {
        var steps = (await ReviewOfANewPcAsync()).Steps.ToList();
        var plugins = steps.Single(step => step.Key == "plugins:JSdotNet/Backlog");
        var rules = steps.Single(step => step.Key == "app:claude-permissions");

        Assert.Contains("plugin:backlog-tools", plugins.Rows.Select(row => row.Key));
        Assert.DoesNotContain("plugin:backlog-herdr", plugins.Rows.Select(row => row.Key));
        Assert.Contains(plugins.Key, rules.Needs);
        Assert.True(steps.IndexOf(plugins) < steps.IndexOf(rules));
        Assert.True(steps.FindIndex(step => step.Key == "app:renamed-marketplaces") < steps.IndexOf(plugins));
    }

    [Fact]
    public async Task Each_ai_tools_step_of_the_list_names_a_part_of_the_guide_with_what_to_try_when_it_fails()
    {
        var guide = SetupGuide.Parse(File.ReadAllText(RepositoryRoot.File(".tools", SetupGuide.FileName)));
        var steps = (await ReviewOfANewPcAsync()).Steps.Where(step => step.Rows.Count > 0).ToList();

        Assert.NotEmpty(steps);
        Assert.All(steps, step => Assert.NotEmpty(guide.ProblemsFor(step.GuideHeading)));
    }

    /// <summary>A group whose rows are apart would draw as one card at its first row's place.</summary>
    [Fact]
    public void The_application_groups_are_whole_and_in_the_order_they_are_installed()
    {
        var groups = DevToolConfiguration.ReadApplications(ReadList()).Select(row => row.Group).ToArray();
        var runs = groups.Where((group, index) => index == 0 || groups[index - 1] != group);

        Assert.Equal(
            [
                "Windows", "Developer Configurations baseline", "Microsoft 365 and productivity", "Visual Studio Code",
                "Visual Studio family", "Team developer tools", "Container workflow", "Dev Drive and package caches",
                "Git configuration", "AI tools", "Manual verification"
            ],
            runs);
    }

    [Theory]
    [InlineData("dev-drive", true)]
    [InlineData("package-caches-on-dev-drive", true)]
    [InlineData("git-pull-rebase", true)]
    [InlineData("herdr", false)]
    [InlineData("Docker.DockerDesktop", false)]
    public void The_list_marks_the_rows_that_set_up_the_pc(string id, bool setting) =>
        Assert.Equal(setting, DevToolConfiguration.ReadApplications(ReadList()).Single(row => row.Id == id).IsSetting);

    /// <summary>The repository is public: herdr's account folders are a setting on each PC,
    /// and Backlog registers its own server from its Settings.</summary>
    [Fact]
    public void The_list_names_no_herdr_folders_and_no_backlog_server()
    {
        var root = ReadList();

        Assert.Null(root["herdr"]);
        Assert.DoesNotContain(DevToolConfiguration.ReadMcpServers(root), server => server.Id == "backlog");
    }
}
