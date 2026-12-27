using System.Text.Json.Nodes;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.ToolList;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// A step that runs a script of the list's scripts folder (.devbook/domain/dev-pc-management/features.md#script-steps):
/// a check command that runs one of those scripts, which content of a script the person read, the copy of
/// the list that brings a check's script along, and the plugin rows left to the AI tools step.
/// </summary>
public sealed class ScriptStepTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-script-steps");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string CatalogPath => _temp.Combine("list", "ai-tools.json");

    // ---- The check -------------------------------------------------------------------------------

    [Fact]
    public async Task A_check_runs_its_script_from_the_lists_scripts_folder()
    {
        var processes = new RecordingProcesses(exitCode: 0, output: "Check passed: herdr");
        var runner = Runner(processes);

        var result = await runner.CheckAsync(new DevToolCommandSpec("powershell", ["-NoProfile", "-File", "test-developerlaptopsetup.ps1", "-Step", "herdr"]), Ct);

        Assert.Equal(SetupCheckResult.Done, result);
        var launch = Assert.Single(processes.Launches);
        Assert.Equal("powershell", launch.FileName);
        Assert.Equal(["-NoProfile", "-File", _temp.Combine("list", "scripts", "test-developerlaptopsetup.ps1"), "-Step", "herdr"], launch.Arguments);
    }

    [Fact]
    public async Task A_script_and_its_check_are_told_where_this_pcs_choices_are()
    {
        var processes = new RecordingProcesses(exitCode: 0, output: string.Empty);
        var runner = Runner(processes, thisPcPath: _temp.Combine("this-pc.json"));

        await runner.CheckAsync(new DevToolCommandSpec("powershell", ["-File", "update-herdrplugins.ps1", "-Check"]), Ct);
        await runner.RunAsync(new SetupStepRecord("app:herdr-plugins", "Plugins", SetupStepGroup.Installs, [], "update-herdrplugins.ps1", "manual"), Ct);

        Assert.Equal(2, processes.Launches.Count);
        Assert.All(processes.Launches, launch => Assert.Equal(_temp.Combine("this-pc.json"), launch.Environment!["DEVPCS_THIS_PC"]));
    }

    [Fact]
    public async Task A_check_whose_script_leaves_the_scripts_folder_does_not_run()
    {
        var processes = new RecordingProcesses(exitCode: 0, output: string.Empty);

        var result = await Runner(processes).CheckAsync(new DevToolCommandSpec("powershell", ["-File", @"..\escape.ps1"]), Ct);

        Assert.Equal(SetupCheckResult.NotRun, result);
        Assert.Empty(processes.Launches);
    }

    [Theory]
    [InlineData(0, "jsdotnet-backlog  https://github.com/JSdotNet/Backlog.git", SetupCheckResult.Done)]
    [InlineData(0, "jsdotnet-devbook", SetupCheckResult.NotDone)]
    [InlineData(1, "jsdotnet-backlog", SetupCheckResult.NotDone)]
    public async Task A_check_is_done_when_it_exits_0_and_prints_what_it_expects(int exitCode, string output, SetupCheckResult expected)
    {
        var result = await Runner(new RecordingProcesses(exitCode, output))
            .CheckAsync(new DevToolCommandSpec("claude", ["plugin", "marketplace", "list"], Expect: "jsdotnet-backlog"), Ct);

        Assert.Equal(expected, result);
    }

    // ---- What the person read --------------------------------------------------------------------

    [Fact]
    public void What_the_person_read_is_kept_by_the_scripts_content()
    {
        var scriptPath = WriteScript("set-worktreefolders.ps1", "New-Item D:\\worktrees");
        var scripts = Scripts();
        var script = scripts.Read("set-worktreefolders.ps1")!;

        scripts.MarkRead([script]);
        File.WriteAllText(scriptPath, "Remove-Item D:\\worktrees");

        Assert.Equal(script.Hash, Scripts().LastRead(script.Name));
        Assert.NotEqual(script.Hash, scripts.Read("set-worktreefolders.ps1")!.Hash);
    }

    [Theory]
    [InlineData(@"..\ai-tools.json")]
    [InlineData("missing.ps1")]
    public void Only_a_script_in_the_scripts_folder_reads(string name)
    {
        WriteScript("set-worktreefolders.ps1", "New-Item D:\\worktrees");

        Assert.Null(Scripts().Read(name));
    }

    // ---- The copy of the list --------------------------------------------------------------------

    [Fact]
    public void The_copy_of_the_list_brings_the_scripts_a_check_runs()
    {
        var root = JsonNode.Parse("""
            { "applications": [ { "id": "herdr", "script": "install-herdr.ps1",
              "check": { "command": "powershell", "args": [ "-File", "test-developerlaptopsetup.ps1", "-Step", "herdr" ] } } ] }
            """);

        Assert.Equal(["install-herdr.ps1", "test-developerlaptopsetup.ps1"], ToolListReader.ScriptsNamedBy(root));
    }

    // ---- Plugin rows and the AI tools step -------------------------------------------------------

    [Fact]
    public async Task Plugin_rows_are_read_only_while_the_list_runs_the_ai_tools_script_as_a_step()
    {
        using var service = Service(aiToolsStepEnabled: true);
        await service.ReloadAsync(Ct);

        var catalog = await service.ListAsync(Ct);
        var plugin = catalog.Tools.Single(tool => tool.Kind is DevToolKind.Plugin);
        var disable = await service.DisableAsync(plugin.Key, Ct);
        var remove = await service.RemoveAsync(plugin.Key, Ct);

        Assert.Equal(DevToolSetupStep.AiToolsScript, plugin.ManagedByScript);
        Assert.False(plugin.CanInstall);
        Assert.False(plugin.CanUpdate);
        Assert.Equal(new DevToolActionResult(false, DevPcsToolService.PluginsByScriptMessage), disable);
        Assert.Equal(new DevToolActionResult(false, DevPcsToolService.PluginsByScriptMessage), remove);
        Assert.All(catalog.Tools.Where(tool => tool.Kind is not DevToolKind.Plugin), tool => Assert.Null(tool.ManagedByScript));
    }

    [Fact]
    public async Task Plugin_rows_are_the_apps_again_once_the_ai_tools_step_is_switched_off()
    {
        using var service = Service(aiToolsStepEnabled: false);
        await service.ReloadAsync(Ct);

        var catalog = await service.ListAsync(Ct);

        Assert.All(catalog.Tools, tool => Assert.Null(tool.ManagedByScript));
    }

    // ---- Helpers --------------------------------------------------------------------------------

    private SetupScripts Scripts() => new(() => CatalogPath, _temp.Combine("DevPCs", "scripts-read.json"));

    private string WriteScript(string name, string content)
    {
        var path = _temp.Combine("list", "scripts", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private WindowsSetupStepRunner Runner(RecordingProcesses processes, string? thisPcPath = null) =>
        new(DevToolService.CatalogOnly(CatalogPath, new PcFolder("pc-1", "DEV-PC"), _temp.Combine("DevPCs", "this-pc.json")), () => CatalogPath, new ElevatedStepRunner(_temp.Combine("elevated")), processes, new ProcessPath(_ => null, _ => { })) { ThisPcPath = thisPcPath };

    private DevPcsToolService Service(bool aiToolsStepEnabled)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath)!);
        File.WriteAllText(CatalogPath, $$"""
            {
              "format": 2,
              "plugins": [ { "name": "qa", "source": "JSdotNet/ai-plugins:plugins/qa", "enabled": true } ],
              "applications": [
                { "id": "ai-tools", "name": "AI tools", "provider": "command", "script": "{{DevToolSetupStep.AiToolsScript}}", "enabled": {{(aiToolsStepEnabled ? "true" : "false")}} },
                { "name": "Tool", "winget": "Vendor.Tool" }
              ]
            }
            """);

        var folders = new DevPcsFolders(_temp.Combine("DevPCs"));
        var reading = new ToolListReading(CatalogPath, ToolListOrigin.Checkout, true, DateTimeOffset.UnixEpoch, 3, "Found.");

        return new DevPcsToolService(
            new DevPcsSettingsStore(folders.SettingsPath),
            new FixedReader(reading),
            path => DevToolService.CatalogOnly(path, TestMachine.DevPc, folders.PcConfigPath));
    }

    private sealed class RecordingProcesses(int exitCode, string output) : IDevToolProcessRunner
    {
        public List<DevToolProcessLaunch> Launches { get; } = [];

        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            Launches.Add(launch);
            return Task.FromResult(new DevToolProcessResult(exitCode, output, string.Empty));
        }
    }

    private sealed class FixedReader(ToolListReading reading) : IToolListReader
    {
        public Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default) => Task.FromResult(reading);
    }
}
