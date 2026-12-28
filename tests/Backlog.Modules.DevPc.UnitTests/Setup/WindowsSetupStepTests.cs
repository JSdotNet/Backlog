using Backlog.Modules.DevPc.Cli.Setup;
using Backlog.Modules.DevPc.Setup;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// How a setup step runs on Windows (.devbook/domain/dev-pc-management/features.md#setup-run): an
/// administrator step in an elevated process of its own whose output the app reads back from a file, the
/// command each step starts, and how an exit code reads. No test elevates: the start is a stand-in.
/// </summary>
public sealed class WindowsSetupStepTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-setup-steps");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void An_administrator_step_starts_powershell_through_the_shell_with_runas()
    {
        var start = ElevatedStepRunner.LaunchFor(@"C:\DevPCs\elevated\step.ps1");

        Assert.Equal("powershell.exe", start.FileName);
        Assert.True(start.UseShellExecute);
        Assert.Equal("runas", start.Verb);
        Assert.Contains("-File \"C:\\DevPCs\\elevated\\step.ps1\"", start.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_administrator_step_writes_its_output_to_a_file_the_app_reads_back()
    {
        string? script = null;
        var runner = new ElevatedStepRunner(_temp.Combine("elevated"), (start, _) =>
        {
            // Stands in for the elevated PowerShell: reads the script it was given and writes the two files.
            script = File.ReadAllText(start.Arguments.Split('"')[1]);
            var paths = script.Split('\'').Where(part => part.EndsWith(".txt", StringComparison.Ordinal)).Distinct().ToList();
            File.WriteAllText(paths.Single(path => path.EndsWith(".output.txt", StringComparison.Ordinal)), "Enabling features");
            File.WriteAllText(paths.Single(path => path.EndsWith(".result.txt", StringComparison.Ordinal)), "3010");
            return Task.FromResult(3010);
        });

        var outcome = await runner.RunAsync("app:wsl2-prerequisites", "powershell.exe", ["-File", @"C:\scripts\it's.ps1"], Ct);

        Assert.Equal(SetupStepResult.RestartNeeded, outcome.Result);
        Assert.Equal("Enabling features", outcome.Output);
        Assert.Empty(Directory.EnumerateFiles(_temp.Combine("elevated")));
        Assert.Contains(@"& 'powershell.exe' '-File' 'C:\scripts\it''s.ps1' *>&1", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saying_no_to_windows_fails_the_step_without_a_result()
    {
        var runner = new ElevatedStepRunner(_temp.Combine("elevated"), (_, _) => throw new System.ComponentModel.Win32Exception(1223));

        var outcome = await runner.RunAsync("app:docker", "winget", ["install"], Ct);

        Assert.Equal(SetupStepResult.Failed, outcome.Result);
        Assert.Equal("Windows did not get permission to run this step as administrator.", outcome.Message);
    }

    [Fact]
    public void A_step_that_ended_without_its_result_file_failed()
    {
        var outcome = ElevatedStepRunner.ReadBack(_temp.Combine("none.output.txt"), _temp.Combine("none.result.txt"));

        Assert.Equal(SetupStepResult.Failed, outcome.Result);
    }

    [Theory]
    [InlineData(0, SetupStepResult.Done)]
    [InlineData(3010, SetupStepResult.RestartNeeded)]
    [InlineData(1641, SetupStepResult.RestartNeeded)]
    [InlineData(unchecked((int)0x8A150109), SetupStepResult.RestartNeeded)]
    [InlineData(unchecked((int)0x8A15010A), SetupStepResult.RestartNeeded)]
    [InlineData(unchecked((int)0x8A15010B), SetupStepResult.RestartNeeded)]
    [InlineData(1, SetupStepResult.Failed)]
    public void An_exit_code_reads_as_its_result(int code, SetupStepResult result) =>
        Assert.Equal(result, SetupExitCodes.ToResult(code));

    [Theory]
    [InlineData(0, SetupStepResult.Done, false)]
    [InlineData(unchecked((int)0x8A150109), SetupStepResult.RestartNeeded, false)]
    [InlineData(unchecked((int)0x8A15010A), SetupStepResult.RestartNeeded, true)]
    [InlineData(unchecked((int)0x8A15010B), SetupStepResult.RestartNeeded, false)]
    [InlineData(1, SetupStepResult.Failed, false)]
    public async Task A_winget_install_ends_as_its_exit_code_says(int code, SetupStepResult result, bool runsAgain)
    {
        var catalog = _temp.Combine("ai-tools.json");
        await File.WriteAllTextAsync(catalog, """{ "applications": [ { "id": "Vendor.Tool", "name": "Tool", "provider": "winget", "enabled": true } ] }""", Ct);
        var processes = new WingetProcesses(code);
        var tools = new DevToolService(catalog, processes, concurrency: 1) { Pc = TestMachine.DevPc, PcConfigPath = _temp.Combine("this-pc.json") };
        var runner = new WindowsSetupStepRunner(tools, () => catalog, new ElevatedStepRunner(_temp.Combine("elevated")), processes, new ProcessPath(_ => null, _ => { }));

        var outcome = await runner.RunAsync(Record("app:Vendor.Tool", SetupStepGroup.Installs), Ct);

        Assert.Equal((result, runsAgain), (outcome.Result, outcome.RunsAgainAfterRestart));
    }

    [Theory]
    [InlineData(unchecked((int)0x8A150109), false)]
    [InlineData(unchecked((int)0x8A15010A), true)]
    public void An_administrator_step_that_winget_could_not_install_before_a_restart_runs_again(int code, bool runsAgain)
    {
        File.WriteAllText(_temp.Combine("step.result.txt"), $"{code}");

        var outcome = ElevatedStepRunner.ReadBack(_temp.Combine("step.output.txt"), _temp.Combine("step.result.txt"));

        Assert.Equal((SetupStepResult.RestartNeeded, runsAgain), (outcome.Result, outcome.RunsAgainAfterRestart));
    }

    [Fact]
    public void An_administrator_step_runs_its_script_from_the_lists_scripts_folder_or_else_its_winget_package()
    {
        var catalog = _temp.Combine("list", "ai-tools.json");
        var runner = new WindowsSetupStepRunner(DevToolService.CatalogOnly(catalog, new PcFolder("pc-1", "DEV-PC"), _temp.Combine("this-pc.json")), () => catalog, new ElevatedStepRunner(_temp.Combine("elevated")));
        var scripted = Record("app:wsl2", SetupStepGroup.Administrator, script: "enable-wsl2prerequisites.ps1");
        var outside = Record("app:evil", SetupStepGroup.Administrator, script: @"..\evil.ps1");
        var package = Record("app:Docker.DockerDesktop", SetupStepGroup.Administrator);

        Assert.Equal(_temp.Combine("list", "scripts", "enable-wsl2prerequisites.ps1"), runner.Command(scripted)!.Value.Arguments[^1]);
        Assert.Null(runner.Command(outside));
        Assert.Equal(["install", "--id", "Docker.DockerDesktop"], runner.Command(package)!.Value.Arguments.Take(3));
        Assert.Null(runner.Command(Record("app:git", SetupStepGroup.Installs)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SetupStepRecord Record(string key, SetupStepGroup group, string? script = null) =>
        new(key, key, group, [], script, "winget");

    /// <summary>A PC with winget, whose install ends with the exit code it is given.</summary>
    private sealed class WingetProcesses(int installExitCode) : IDevToolProcessRunner
    {
        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct) =>
            Task.FromResult(new DevToolProcessResult(launch.Arguments[0] == "install" ? installExitCode : 0, string.Empty, string.Empty));
    }
}
