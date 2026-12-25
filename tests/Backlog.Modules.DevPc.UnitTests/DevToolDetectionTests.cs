using System.ComponentModel;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// What a listing says is on this PC when a tool got there another way than its list entry names:
/// on PATH, as another package, inside a Claude plugin, or through npm.
/// </summary>
public sealed class DevToolDetectionTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-tool-detection-tests");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task A_program_that_answers_on_path_is_installed_though_winget_does_not_list_it()
    {
        var row = await RowAsync(
            """{ "applications": [ { "id": "Node.LTS", "name": "Node.js", "provider": "winget", "probe": { "command": "node", "args": [ "--version" ] }, "enabled": true } ] }""",
            new Answers { ["node --version"] = "v24.4.1" });

        Assert.True(row.Installed);
        Assert.Equal("24.4.1", row.InstalledVersion);
        Assert.False(row.CanInstall);
        Assert.False(DevToolStates.IsOutstanding(DevToolStates.Of(row)));
    }

    [Theory]
    [InlineData("v24.4.1", true)]
    [InlineData("v22.0.0", true)]
    [InlineData("v18.20.0", false)]
    [InlineData("no version", false)]
    public async Task A_version_on_path_below_the_one_asked_for_is_not_installed(string answer, bool installed)
    {
        var row = await RowAsync(
            """{ "applications": [ { "id": "Node.LTS", "name": "Node.js", "provider": "winget", "probe": { "command": "node", "args": [ "--version" ] }, "probeAtLeast": "22", "enabled": true } ] }""",
            new Answers { ["node --version"] = answer });

        Assert.Equal(installed, row.Installed);
        Assert.Equal(!installed, row.CanInstall);
    }

    [Theory]
    [InlineData("10.0.302 [C:\\dotnet\\sdk]", true)]
    [InlineData("9.0.100 [C:\\dotnet\\sdk]", false)]
    public async Task A_probe_that_expects_a_text_finds_the_program_by_it(string answer, bool installed)
    {
        var row = await RowAsync(
            """{ "applications": [ { "id": "Sdk.10", "name": "SDK 10", "provider": "winget", "probe": { "command": "dotnet", "args": [ "--list-sdks" ], "expect": "10.0." }, "enabled": true } ] }""",
            new Answers { ["dotnet --list-sdks"] = answer });

        Assert.Equal(installed, row.Installed);
        Assert.Equal(installed ? DevToolOutput.Installed : DevToolOutput.NotInstalled, row.InstalledVersion);
    }

    [Theory]
    [InlineData("""{ "error": { "code": "EACCES" } }""", true)]
    [InlineData("""{ "name": "global" }""", false)]
    public async Task An_npm_error_leaves_its_tools_unknown(string answer, bool unknown)
    {
        var row = await RowAsync(
            """{ "cliTools": [ { "name": "cli", "npmPackage": "@owner/cli", "enabled": true } ] }""",
            new Answers { ["cmd.exe /c npm ls --global --depth=0 --json"] = answer });

        Assert.Equal(unknown ? DevToolState.Unknown : DevToolState.Missing, DevToolStates.Of(row));
    }

    [Theory]
    [InlineData("user", true)]
    [InlineData("project", false)]
    public void Only_a_plugin_on_for_every_project_brings_its_servers(string scope, bool brings) =>
        Assert.Equal(brings ? 1 : 0, DevToolOutput.ParseClaudePluginFolders($$"""[ { "id": "tester@market", "scope": "{{scope}}", "installPath": "C:/x" } ]""").Count);

    /// <summary>The apply side: what an Update really runs for a plugin that is off.</summary>
    [Theory]
    [InlineData("Owner/One", "user", true, true)]
    [InlineData("Stranger/One", "project", false, false)]
    public async Task Taking_a_plugin_off_leaves_what_came_from_elsewhere(string repository, string scope, bool copilot, bool claude)
    {
        var answers = new Answers
        {
            ["claude.cmd --version"] = "2.1.0",
            ["claude.cmd plugin list --json"] = $$"""[ { "id": "qa@market", "version": "1.0.0", "scope": "{{scope}}" } ]""",
            ["claude.cmd plugin uninstall"] = "ok",
            ["copilot --version"] = "1.0.0",
            ["copilot plugin list"] = "  • qa (v0.4.0)",
            ["copilot plugin uninstall"] = "ok"
        };
        var config = _temp.Combine("copilot.json");
        await File.WriteAllTextAsync(config, $$"""{ "installedPlugins": [ { "name": "qa", "marketplace": "", "source": { "repo": "{{repository}}", "path": "plugins/qa" } } ] }""", Ct);
        var runner = new AnsweringRunner(answers);
        var service = await ServiceAsync("""{ "plugins": [ { "name": "qa", "source": "Owner/One:plugins/qa", "claudeMarketplace": "market", "enabled": false } ] }""", runner, config);

        var result = await service.UpdateAsync("plugin:qa", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(copilot, runner.Ran.Any(line => line.Contains("copilot", StringComparison.Ordinal) && line.EndsWith("plugin uninstall qa", StringComparison.Ordinal)));
        Assert.Equal(claude, runner.Ran.Any(line => line.Contains("plugin uninstall qa@market", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Studio.Insiders", true)]
    [InlineData("Studio.Preview", false)]
    public async Task A_program_installed_as_a_package_the_entry_names_is_installed(string listed, bool installed)
    {
        var row = await RowAsync(
            """{ "applications": [ { "id": "Studio.Release", "name": "Studio", "provider": "winget", "alsoInstalledAs": [ "Studio.Insiders" ], "enabled": true } ] }""",
            new Answers { ["winget list"] = WingetRow(listed, "18.0.1") });

        Assert.Equal(installed, row.Installed);
        Assert.Equal(!installed, row.CanInstall);
    }

    [Fact]
    public async Task A_trailing_star_matches_the_rest_of_a_package_id()
    {
        var row = await RowAsync(
            """{ "applications": [ { "id": "Owner.Office", "name": "Office", "provider": "winget", "detectOnly": true, "alsoInstalledAs": [ "ARP\\Machine\\X64\\O365*" ], "enabled": true } ] }""",
            new Answers { ["winget list"] = WingetRow(@"ARP\Machine\X64\O365HomePremRetail", "16.0.1") });

        Assert.True(row.Installed);
        Assert.Equal("16.0.1", row.InstalledVersion);
    }

    [Theory]
    [InlineData(".claude-plugin/plugin.json", """{ "name": "tester", "mcpServers": { "probe": { "command": "probe" } } }""", true, true)]
    [InlineData(".mcp.json", """{ "mcpServers": { "probe": { "command": "probe" } } }""", true, true)]
    [InlineData(".mcp.json", """{ "probe": { "command": "probe" } }""", true, true)]
    [InlineData(".mcp.json", """{ "mcpServers": { "other": { "command": "other" } } }""", true, false)]
    [InlineData(".mcp.json", """{ "mcpServers": { "probe": { "command": "probe" } } }""", false, false)]
    [InlineData(".mcp.json", "not json", true, false)]
    public async Task An_mcp_server_an_enabled_claude_plugin_brings_is_installed(string file, string content, bool enabled, bool installed)
    {
        var folder = _temp.Combine("tester");
        var path = Path.Combine(folder, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, Ct);
        var plugins = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = "tester@market", version = "1.0.0", enabled, installPath = folder } });

        var row = await RowAsync(
            """{ "mcpServers": [ { "name": "probe", "command": "probe", "enabled": true } ] }""",
            new Answers { ["claude.cmd --version"] = "2.1.0", ["claude.cmd plugin list --json"] = plugins });

        Assert.Equal(installed, row.Installed);
        Assert.Equal(installed, row.HostStates.Any(state => state.Status.Contains("tester plugin", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("""{ "name": "cli", "npmPackage": "@owner/cli", "enabled": true }""", true, "2.4.2")]
    [InlineData("""{ "name": "cli", "npmPackage": "@owner/absent", "enabled": true }""", false, DevToolOutput.NotInstalled)]
    [InlineData("""{ "name": "cli", "dotnetTool": "Owner.Cli", "enabled": true }""", true, "3.1.0")]
    [InlineData("""{ "name": "cli", "command": "some-cli", "enabled": true }""", true, "17.0.2")]
    [InlineData("""{ "name": "cli", "command": "absent-cli", "enabled": true }""", false, DevToolOutput.NotInstalled)]
    public async Task A_command_line_tool_is_looked_up_where_it_installs(string entry, bool installed, string version)
    {
        var row = await RowAsync($$"""{ "cliTools": [ {{entry}} ] }""", new Answers
        {
            ["cmd.exe /c npm ls --global --depth=0 --json"] = """{ "dependencies": { "@owner/cli": { "version": "2.4.2" } } }""",
            ["dotnet tool list --global"] = "Package Id      Version      Commands\n---------------------------------------\nowner.cli       3.1.0        some\n",
            ["some-cli --version"] = "17.0.2+abc"
        });

        Assert.Equal(installed, row.Installed);
        Assert.Equal(version, row.InstalledVersion);
        Assert.False(row.CanInstall);
    }

    [Theory]
    [InlineData("""{ "name": "cli", "npmPackage": "@owner/cli", "enabled": true }""")]
    [InlineData("""{ "name": "cli", "dotnetTool": "Owner.Cli", "enabled": true }""")]
    [InlineData("""{ "name": "cli", "installScript": "https://example.org/install.ps1", "enabled": true }""")]
    public async Task A_command_line_tool_nothing_could_look_up_is_unknown_not_missing(string entry)
    {
        var row = await RowAsync($$"""{ "cliTools": [ {{entry}} ] }""", []);

        Assert.Equal(DevToolState.Unknown, DevToolStates.Of(row));
    }

    [Fact]
    public async Task A_command_line_tool_switched_off_here_is_not_looked_up()
    {
        var row = await RowAsync("""{ "cliTools": [ { "name": "cli", "npmPackage": "@owner/cli", "enabled": false } ] }""", []);

        Assert.Equal(DevToolState.Off, DevToolStates.Of(row));
    }

    private async Task<DevToolInfo> RowAsync(string list, Answers answers) =>
        Assert.Single((await (await ServiceAsync(list, new AnsweringRunner(answers), _temp.Combine("none.json"))).ListAsync(Ct)).Tools);

    private async Task<DevToolService> ServiceAsync(string list, AnsweringRunner runner, string copilotConfig)
    {
        var path = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc).CatalogPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, list, Ct);

        return new DevToolService(path, runner, 4, null, [_temp.Combine("none.json")]) { Pc = TestMachine.DevPc, CopilotConfigPath = copilotConfig, ClaudeFolder = _temp.Combine("claude") };
    }

    private static string WingetRow(string id, string version)
    {
        var width = id.Length + 1;
        return $"Name {"Id".PadRight(width)}Version Source\n{new string('-', width + 20)}\nTool {id.PadRight(width)}{version}  winget\n";
    }

    /// <summary>What each command line prints; one that is not here is not on this PC.</summary>
    private sealed class Answers : Dictionary<string, string>;

    private sealed class AnsweringRunner(Answers answers) : IDevToolProcessRunner
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Ran { get; } = new();

        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            var line = string.Join(' ', [launch.FileName, .. launch.Arguments]);
            Ran.Enqueue(line);
            if (answers.FirstOrDefault(answer => line == answer.Key || line.StartsWith(answer.Key + " ", StringComparison.Ordinal)) is { Value: { } output })
            {
                return Task.FromResult(new DevToolProcessResult(0, output, string.Empty));
            }

            // winget is on every PC here; it lists nothing unless the test says so.
            return launch.FileName is "winget" or "cmd.exe" or "claude.cmd"
                ? Task.FromResult(new DevToolProcessResult(launch.Arguments[0] == "--version" && launch.FileName == "winget" ? 0 : 1, string.Empty, "No MCP server named probe found."))
                : throw new Win32Exception(2, $"No '{launch.FileName}' here.");
        }
    }
}
