using System.Diagnostics;
using System.Text.Json;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The herdr part of <c>.tools/scripts/</c>, run in Windows PowerShell as the app runs it, against a
/// temporary herdr-ide checkout and herdr app home. No test lets <c>install-herdr.ps1</c> reach the
/// herdr installers: every checkout it is given lacks the lock file it stops on. The check runs against a
/// Dev Drive folder of the test's own and stand-ins for <c>herdr-app</c> and <c>hc</c>.
/// </summary>
public sealed class HerdrScriptTests : IDisposable
{
    private readonly TemporaryDirectory _temp;

    public HerdrScriptTests()
    {
        // Before the folder, which a skipped constructor would leave behind.
        ScriptProcess.RequireScripts();
        _temp = new("devpcs-herdr-scripts");
    }

    public void Dispose() => _temp.Dispose();

    private string Checkout => _temp.Combine("herdr-ide");

    private string AppHome => _temp.Combine("herdr-app");

    private string DevDrive => _temp.Combine("dev drive");

    private string Settings => Path.Combine(AppHome, "settings.json");

    [Fact]
    public void The_check_names_each_pinned_part_that_is_not_installed_and_no_other()
    {
        Directory.CreateDirectory(Path.Combine(Checkout, "plugins", "herdr-ide"));
        File.WriteAllText(Path.Combine(Checkout, "plugins", "herdr-ide", "mods.lock.json"), """
            [
              { "kind": "mod", "name": "present-mod", "source": "local:mods/present-mod" },
              { "kind": "mod", "name": "absent-mod", "source": "local:mods/absent-mod" },
              { "kind": "layout", "name": "absent-layout", "source": "local:layouts/absent-layout.json" },
              { "kind": "file", "name": "absent-file.ps1", "source": "local:scripts/absent-file.ps1" }
            ]
            """);
        Directory.CreateDirectory(Path.Combine(AppHome, "mods", "present-mod"));

        var result = Check();

        Assert.Equal(1, result.Exit);
        Assert.Contains("herdr mod 'absent-mod' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.Contains("herdr layout 'absent-layout' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.Contains("herdr file 'absent-file.ps1' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("present-mod", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_check_fails_without_a_herdr_ide_checkout()
    {
        var result = Check();

        Assert.Equal(1, result.Exit);

        // Under the failures, not the warnings, which come first and do not fail the check.
        var failures = result.Output[result.Output.IndexOf("Validation failed:", StringComparison.Ordinal)..];
        Assert.Contains("- No herdr lock file at", failures, StringComparison.Ordinal);
    }

    [Fact]
    public void The_check_fails_while_herdrs_settings_file_is_missing()
    {
        Installed();

        var result = Check();

        Assert.Equal(1, result.Exit);
        Assert.Contains($"herdr's settings file is not at {Settings}", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "worktrees": { "directory": "C:/elsewhere/herdr" } }""")]
    [InlineData("""{ "worktrees": {} }""")]
    [InlineData("""{ "theme": "dark" }""")]
    [InlineData("")]
    public void The_check_fails_while_herdr_makes_its_worktrees_in_another_folder(string settings)
    {
        Installed();
        File.WriteAllText(Settings, settings);

        var result = Check();

        Assert.Equal(1, result.Exit);
        Assert.Contains("worktrees.directory", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_check_fails_on_a_herdr_settings_file_it_cannot_read()
    {
        Installed();
        File.WriteAllText(Settings, "{ not json");

        var result = Check();

        Assert.Equal(1, result.Exit);
        Assert.Contains($"Could not read {Settings}", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("not json", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/", "", false)]
    [InlineData(@"\", "", false)]
    [InlineData("/", "/", true)]
    public void The_check_passes_once_herdr_makes_its_worktrees_on_the_dev_drive(string separator, string end, bool upperCase)
    {
        Installed();
        var directory = WorktreeFolder.Replace(@"\", separator, StringComparison.Ordinal) + end;
        File.WriteAllText(Settings, JsonSerializer.Serialize(new { worktrees = new { directory = upperCase ? directory.ToUpperInvariant() : directory } }));

        var result = Check();

        Assert.True(result.Exit == 0, result.Output);
    }

    [Fact]
    public void The_install_clones_a_missing_checkout()
    {
        var source = _temp.Combine("source");
        Git("init", "--quiet", source);
        File.WriteAllText(Path.Combine(source, "README.md"), "herdr-ide");
        Git("-C", source, "add", ".");
        Git("-C", source, "-c", "user.name=test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "first");

        var result = Install(source);

        Assert.Equal(1, result.Exit);
        Assert.True(File.Exists(Path.Combine(Checkout, "README.md")), result.Output);
        Assert.Contains("No herdr lock file at", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_install_leaves_a_folder_that_is_no_checkout_as_it_is()
    {
        Directory.CreateDirectory(Checkout);
        File.WriteAllText(Path.Combine(Checkout, "mine.txt"), "mine");

        var result = Install(_temp.Combine("no-source"));

        Assert.Equal(1, result.Exit);
        Assert.Contains("No herdr lock file at", result.Output, StringComparison.Ordinal);
        Assert.Equal(["mine.txt"], Directory.EnumerateFileSystemEntries(Checkout).Select(Path.GetFileName));
    }

    private string WorktreeFolder => Path.Combine(DevDrive, "worktrees", "herdr");

    /// <summary>All of herdr's step but its settings file, which herdr writes when it first opens.</summary>
    private void Installed()
    {
        Directory.CreateDirectory(WorktreeFolder);
        Directory.CreateDirectory(AppHome);
        Directory.CreateDirectory(Path.Combine(Checkout, "plugins", "herdr-ide"));
        File.WriteAllText(Path.Combine(Checkout, "plugins", "herdr-ide", "mods.lock.json"), "[]");
    }

    // The script reads PATH from the registry, so only a function goes before this PC's own herdr.
    private (int Exit, string Output) Check()
    {
        var wrapper = _temp.Combine("check.ps1");
        File.WriteAllText(wrapper, """
            param([string]$Script, [string]$HerdrRoot, [string]$DevDrive)
            function herdr-app { $global:LASTEXITCODE = 0 }
            function hc { $global:LASTEXITCODE = 0 }
            & $Script -Step herdr -HerdrRoot $HerdrRoot -DevDrive $DevDrive
            exit $LASTEXITCODE
            """);

        return RunFile(wrapper, "-Script", RepositoryRoot.File(".tools", "scripts", "test-developerlaptopsetup.ps1"), "-HerdrRoot", Checkout, "-DevDrive", DevDrive);
    }

    private (int Exit, string Output) Install(string source) =>
        RunFile(RepositoryRoot.File(".tools", "scripts", "install-herdr.ps1"), "-DevDrive", Path.GetPathRoot(_temp.Path)!.TrimEnd('\\'), "-HerdrRoot", Checkout, "-Repository", source);

    private (int Exit, string Output) RunFile(string path, params string[] arguments)
    {
        var start = new ProcessStartInfo("powershell.exe");
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path, .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["HERDR_APP_HOME"] = AppHome;

        // Windows PowerShell wraps an error at the console's width, between two words.
        var (exit, output) = ScriptProcess.Finish(start);
        return (exit, string.Join(' ', output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    private static void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        var result = ScriptProcess.Finish(start);
        Assert.True(result.Exit == 0, result.Output);
    }
}
