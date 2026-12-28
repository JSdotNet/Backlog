using System.ComponentModel;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>A command-line tool row through the adapter, by the form its entry takes: what a check
/// says about it, and what an install, an update and switching it off run.</summary>
public sealed class DevToolCliToolTests : IDisposable
{
    private const string Npm = """{ "name": "cli", "npmPackage": "@owner/cli", "enabled": true }""";
    private const string DotNet = """{ "name": "cli", "dotnetTool": "Owner.Cli", "enabled": true }""";
    private const string Self = """{ "name": "cli", "command": "some-cli", "updateArgs": [ "update", "--self" ], "installScript": "https://example.org/install.ps1", "enabled": true }""";

    private const string NpmList = "cmd.exe /c npm ls --global --depth=0 --json";
    private const string NpmView = "cmd.exe /c npm view @owner/cli version";
    private const string NpmInstall = "cmd.exe /c npm install --global @owner/cli@latest";
    private const string NpmUninstall = "cmd.exe /c npm uninstall --global @owner/cli";
    private const string RunScript = "powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command $script = Invoke-RestMethod -Uri 'https://example.org/install.ps1' -ErrorAction Stop; & ([scriptblock]::Create($script))";
    private const string DotNetList = "dotnet tool list --global";
    private const string DotNetSearch = "dotnet tool search Owner.Cli";

    private const string NpmHasIt = """{ "dependencies": { "@owner/cli": { "version": "2.4.2" } } }""";
    private const string DotNetHasIt = "Package Id      Version      Commands\n---------------------------------------\nowner.cli       3.1.0        some\n";

    private readonly TemporaryDirectory _temp = new("backlog-cli-tool-tests");
    private readonly Pc _pc = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(Npm, "2.4.2", "2.5.0", DevToolState.Update)]
    [InlineData(Npm, "2.4.2", "2.4.2", DevToolState.Current)]
    [InlineData(DotNet, "3.1.0", "3.2.0", DevToolState.Update)]
    [InlineData(DotNet, "3.1.0", "3.1.0", DevToolState.Current)]
    public async Task An_installed_package_that_is_behind_has_an_update(string entry, string installed, string newest, DevToolState state)
    {
        _pc.Answers(NpmList, NpmHasIt);
        _pc.Answers(NpmView, $"npm notice something else\n{newest}\n");
        _pc.Answers(DotNetList, DotNetHasIt);
        _pc.Answers(DotNetSearch, SearchRow(newest));

        var row = await RowAsync(entry);

        Assert.Equal((installed, newest, state), (row.InstalledVersion, row.AvailableVersion, DevToolStates.Of(row)));
    }

    [Theory]
    [InlineData(Npm, NpmView, 1, "2.5.0")]
    [InlineData(Npm, NpmView, 0, "npm error code E404")]
    [InlineData(DotNet, DotNetSearch, 1, "")]
    [InlineData(DotNet, DotNetSearch, 0, "")]
    public async Task A_package_whose_newest_version_is_not_answered_is_unknown(string entry, string lookup, int exitCode, string output)
    {
        _pc.Answers(NpmList, NpmHasIt);
        _pc.Answers(DotNetList, DotNetHasIt);
        _pc.Answers(lookup, output, exitCode);

        var row = await RowAsync(entry);

        Assert.True(row.Installed);
        Assert.Equal(DevToolState.Unknown, DevToolStates.Of(row));
    }

    [Theory]
    [InlineData(Npm)]
    [InlineData(DotNet)]
    public async Task A_missing_package_is_offered_an_install_and_its_newest_version_is_not_asked(string entry)
    {
        _pc.Answers(NpmList, "{}");
        _pc.Answers(DotNetList, "Package Id      Version      Commands\n");

        var row = await RowAsync(entry);

        Assert.True(row.CanInstall);
        Assert.DoesNotContain(NpmView, _pc.Ran);
        Assert.DoesNotContain(DotNetSearch, _pc.Ran);
    }

    [Theory]
    [InlineData(Self, true, false, true)]
    [InlineData(Self, false, true, false)]
    [InlineData("""{ "name": "cli", "command": "some-cli", "enabled": true }""", true, false, false)]
    [InlineData("""{ "name": "cli", "command": "some-cli", "enabled": true }""", false, false, false)]
    public async Task A_command_is_installed_by_its_script_and_updates_itself_once_it_is_there(string entry, bool present, bool canInstall, bool updatesItself)
    {
        if (present) _pc.Answers("some-cli --version", "17.0.2");

        var row = await RowAsync(entry);

        Assert.Equal((canInstall, updatesItself, false), (row.CanInstall, row.UpdatesItself, row.CanUpdate));
    }

    [Theory]
    [InlineData(Npm, NpmInstall)]
    [InlineData(DotNet, "dotnet tool install --global Owner.Cli")]
    [InlineData(Self, RunScript)]
    public async Task A_missing_command_line_tool_is_installed_the_way_its_row_names(string entry, string install)
    {
        _pc.Answers(NpmList, "{}");
        _pc.Answers(DotNetList, "Package Id      Version      Commands\n");
        _pc.Answers(install, string.Empty, then: () => _pc.Answers("some-cli --version", "17.0.2"));

        var result = await (await ServiceAsync(entry)).UpdateAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains(install, _pc.Ran);
    }

    [Theory]
    [InlineData(Npm, NpmInstall)]
    [InlineData(DotNet, "dotnet tool update --global Owner.Cli")]
    [InlineData(Self, "some-cli update --self")]
    public async Task An_installed_command_line_tool_is_updated_the_way_its_row_names(string entry, string update)
    {
        EverythingInstalled();
        _pc.Answers(update, string.Empty);

        var result = await (await ServiceAsync(entry)).UpdateAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains(update, _pc.Ran);
        Assert.DoesNotContain(RunScript, _pc.Ran);
    }

    [Theory]
    [InlineData(Npm, NpmUninstall)]
    [InlineData(DotNet, "dotnet tool uninstall --global Owner.Cli")]
    public async Task Switching_a_command_line_tool_off_removes_its_package(string entry, string uninstall)
    {
        EverythingInstalled();
        _pc.Answers(uninstall, string.Empty);

        var result = await (await ServiceAsync(entry)).DisableAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains(uninstall, _pc.Ran);
    }

    [Theory]
    [InlineData(Npm)]
    [InlineData(DotNet)]
    public async Task Switching_off_a_package_that_is_not_there_runs_no_uninstall(string entry)
    {
        _pc.Answers(NpmList, "{}");
        _pc.Answers(DotNetList, "Package Id      Version      Commands\n");

        var result = await (await ServiceAsync(entry)).DisableAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("already absent", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_pc.Ran, line => line.Contains("uninstall", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Switching_a_command_off_leaves_it_and_says_to_remove_it_by_hand()
    {
        EverythingInstalled();

        var result = await (await ServiceAsync(Self)).DisableAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("remove it by hand", result.Message, StringComparison.Ordinal);
        Assert.Empty(_pc.Ran);
    }

    [Theory]
    [InlineData(Npm, NpmInstall)]
    [InlineData(DotNet, "dotnet tool install --global Owner.Cli")]
    [InlineData(Self, RunScript)]
    public async Task A_failed_install_names_its_reason(string entry, string install)
    {
        _pc.Answers(NpmList, "{}");
        _pc.Answers(DotNetList, "Package Id      Version      Commands\n");
        _pc.Answers(install, string.Empty, exitCode: 1, error: "Access is denied.");

        var result = await (await ServiceAsync(entry)).UpdateAsync("cli:cli", Ct);

        Assert.False(result.Succeeded);
        Assert.Contains("Access is denied.", result.Message, StringComparison.Ordinal);
        Assert.Contains("needs an elevated shell", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_install_script_that_leaves_no_command_is_a_failure()
    {
        _pc.Answers(RunScript, string.Empty);

        var result = await (await ServiceAsync("""{ "name": "cli", "command": "C:\\Tools\\cli.exe", "installScript": "https://example.org/install.ps1", "enabled": true }""")).UpdateAsync("cli:cli", Ct);

        Assert.False(result.Succeeded);
        Assert.Contains(@"not at C:\Tools\cli.exe", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_not_on_path_after_its_install_script_asks_for_a_restart_of_the_app()
    {
        _pc.Answers(RunScript, string.Empty);

        var result = await (await ServiceAsync(Self)).UpdateAsync("cli:cli", Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Contains("Restart Dev PCs", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://example.org/install.ps1")]
    [InlineData("install.ps1")]
    [InlineData("file:///C:/install.ps1")]
    public async Task An_install_script_that_is_not_on_https_is_not_run(string script)
    {
        var result = await (await ServiceAsync($$"""{ "name": "cli", "command": "some-cli", "installScript": "{{script}}", "enabled": true }""")).UpdateAsync("cli:cli", Ct);

        Assert.False(result.Succeeded);
        Assert.Contains("https", result.Message, StringComparison.Ordinal);
        Assert.Equal(["some-cli --version"], _pc.Ran);
    }

    [Theory]
    [InlineData("https://example.org/it's.ps1", "https://example.org/it''s.ps1")]
    [InlineData("https://example.org/it\u2019s.ps1", "https://example.org/it%E2%80%99s.ps1")]
    public void A_quote_in_the_address_of_an_install_script_stays_in_the_address(string url, string quoted) =>
        Assert.Contains($"-Uri '{quoted}' ", DevToolCommands.InstallScript(url)!.Args[^1], StringComparison.Ordinal);

    [Theory]
    [InlineData("https://exa\u2018mple.org/install.ps1")]
    [InlineData("https://exa\u2019mple.org/install.ps1")]
    [InlineData("https://exa\u201Bmple.org/install.ps1")]
    public void An_install_script_on_a_host_with_a_typographic_quote_is_refused(string url) =>
        Assert.Null(DevToolCommands.InstallScript(url));

    [Theory]
    [InlineData("https://exa\u2018mple.org/install.ps1")]
    [InlineData("https://exa\u2019mple.org/install.ps1")]
    [InlineData("https://exa\u201Bmple.org/install.ps1")]
    public async Task Nothing_runs_for_an_install_script_that_is_refused(string url)
    {
        var result = await (await ServiceAsync($$"""{ "name": "cli", "command": "some-cli", "installScript": "{{url}}", "enabled": true }""")).UpdateAsync("cli:cli", Ct);

        Assert.False(result.Succeeded);
        Assert.Equal(["some-cli --version"], _pc.Ran);
    }

    [Fact]
    public async Task A_command_that_does_not_answer_is_neither_installed_nor_updated()
    {
        _pc.Hangs("some-cli --version");

        var result = await (await ServiceAsync(Self)).UpdateAsync("cli:cli", Ct);

        Assert.False(result.Succeeded);
        Assert.Equal(["some-cli --version"], _pc.Ran);
    }

    [Theory]
    [InlineData("""{ "name": "cli", "enabled": true }""", false, false, "npmPackage")]
    [InlineData("""{ "name": "cli", "command": "some-cli", "enabled": true }""", false, false, "by hand")]
    [InlineData("""{ "name": "cli", "command": "some-cli", "enabled": true }""", true, true, "no way to update it")]
    public async Task An_entry_that_names_no_way_to_do_it_says_so(string entry, bool present, bool succeeded, string says)
    {
        if (present) EverythingInstalled();

        var result = await (await ServiceAsync(entry)).UpdateAsync("cli:cli", Ct);

        Assert.Equal(succeeded, result.Succeeded);
        Assert.Contains(says, result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_all_takes_a_command_line_tool_that_is_behind_and_leaves_a_missing_one()
    {
        _pc.Answers(NpmList, NpmHasIt);
        _pc.Answers(NpmView, "2.5.0");
        _pc.Answers(NpmInstall, string.Empty);

        var result = await (await ServiceAsync(Npm, """{ "name": "gone", "npmPackage": "@owner/gone", "enabled": true }""")).UpdateAllAsync(Ct);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal([NpmInstall], _pc.Ran.Where(line => line.Contains(" install ", StringComparison.Ordinal)));
    }

    private void EverythingInstalled()
    {
        _pc.Answers(NpmList, NpmHasIt);
        _pc.Answers(DotNetList, DotNetHasIt);
        _pc.Answers("some-cli --version", "17.0.2");
    }

    private static string SearchRow(string version) =>
        $"Package ID       Latest Version      Authors      Downloads      Verified\n----------------------------------------------------------------\nowner.cli        {version}      someone      12      \n";

    private async Task<DevToolInfo> RowAsync(string entry) =>
        Assert.Single((await (await ServiceAsync(entry)).ListAsync(Ct)).Tools);

    private async Task<DevToolService> ServiceAsync(params string[] entries)
    {
        var path = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc).CatalogPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, $$"""{ "cliTools": [ {{string.Join(", ", entries)}} ] }""", Ct);

        return new DevToolService(path, _pc, 4, null, [_temp.Combine("none.json")]) { Pc = TestMachine.DevPc, CopilotConfigPath = _temp.Combine("none.json") };
    }

    /// <summary>The commands of a pretend PC. One it was given no answer for is not on it.</summary>
    private sealed class Pc : IDevToolProcessRunner
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<DevToolProcessResult>> _answers = new(StringComparer.Ordinal);

        public System.Collections.Concurrent.ConcurrentQueue<string> Ran { get; } = new();

        /// <param name="then">What running it changes on the PC.</param>
        public void Answers(string line, string output, int exitCode = 0, string error = "", Action? then = null) =>
            _answers[line] = () =>
            {
                then?.Invoke();
                return new DevToolProcessResult(exitCode, output, error);
            };

        /// <summary>The command never answers, which the adapter's deadline ends.</summary>
        public void Hangs(string line) => _answers[line] = () => throw new OperationCanceledException();

        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            var line = string.Join(' ', [launch.FileName, .. launch.Arguments]);
            Ran.Enqueue(line);

            return _answers.TryGetValue(line, out var answer) ? Task.FromResult(answer())
                : launch.FileName is "cmd.exe" ? Task.FromResult(new DevToolProcessResult(1, string.Empty, "not recognized"))
                : throw new Win32Exception(2, $"No '{launch.FileName}' here.");
        }
    }
}
