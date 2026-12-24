using System.Diagnostics;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The herdr part of <c>.tools/scripts/</c>, run in Windows PowerShell as the app runs it, against a
/// temporary herdr-ide checkout and herdr app home. No test lets <c>install-herdr.ps1</c> reach the
/// herdr installers: every checkout it is given lacks the lock file it stops on.
/// </summary>
public sealed class HerdrScriptTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-herdr-scripts");

    public HerdrScriptTests() => Assert.SkipUnless(OperatingSystem.IsWindows(), "The setup scripts are Windows-only.");

    public void Dispose() => _temp.Dispose();

    private string Checkout => _temp.Combine("herdr-ide");

    private string AppHome => _temp.Combine("herdr-app");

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

        var result = Run("test-developerlaptopsetup.ps1", "-Step", "herdr", "-HerdrRoot", Checkout);

        Assert.Equal(1, result.Exit);
        Assert.Contains("herdr mod 'absent-mod' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.Contains("herdr layout 'absent-layout' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.Contains("herdr file 'absent-file.ps1' from mods.lock.json is not installed", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("present-mod", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_check_fails_without_a_herdr_ide_checkout()
    {
        var result = Run("test-developerlaptopsetup.ps1", "-Step", "herdr", "-HerdrRoot", Checkout);

        Assert.Equal(1, result.Exit);

        // Under the failures, not the warnings, which come first and do not fail the check.
        var failures = result.Output[result.Output.IndexOf("Validation failed:", StringComparison.Ordinal)..];
        Assert.Contains("- No herdr lock file at", failures, StringComparison.Ordinal);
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

    private (int Exit, string Output) Install(string source) =>
        Run("install-herdr.ps1", "-DevDrive", Path.GetPathRoot(_temp.Path)!.TrimEnd('\\'), "-HerdrRoot", Checkout, "-Repository", source);

    private (int Exit, string Output) Run(string script, params string[] arguments)
    {
        var start = new ProcessStartInfo("powershell.exe");
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", RepositoryRoot.File(".tools", "scripts", script), .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["HERDR_APP_HOME"] = AppHome;

        // Windows PowerShell wraps an error at the console's width, anywhere in the text.
        var (exit, output) = Finish(start);
        return (exit, string.Join(' ', output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    private static void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        var result = Finish(start);
        Assert.True(result.Exit == 0, result.Output);
    }

    private static (int Exit, string Output) Finish(ProcessStartInfo start)
    {
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }
}
