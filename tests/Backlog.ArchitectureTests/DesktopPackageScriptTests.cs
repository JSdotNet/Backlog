using System.Diagnostics;
using System.IO.Compression;

namespace Backlog.ArchitectureTests;

/// <summary>
/// <c>build/Test-DesktopPackage.ps1</c> refuses a desktop build without the Blazor script, whose
/// pop-out pages would render but never start their circuit (local ADR 0098 §10). Run through
/// <c>pwsh</c> over a small package and a small folder, the two shapes the workflows hand it.
/// </summary>
public sealed class DesktopPackageScriptTests : IDisposable
{
    private const string BlazorScript = "wwwroot/_framework/blazor.web.js";
    private const string WebViewScript = "wwwroot/_framework/blazor.webview.js";

    private readonly string _root = Directory.CreateTempSubdirectory("desktop-package-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("msix")]
    [InlineData("folder")]
    public void A_build_that_holds_the_blazor_script_is_accepted(string shape)
    {
        var (exit, error) = Check(Build(shape, (WebViewScript, "webview"), (BlazorScript, "script")));

        Assert.True(exit == 0, $"Test-DesktopPackage.ps1 exited {exit}: {error}");
    }

    [Theory]
    [InlineData("msix")]
    [InlineData("folder")]
    public void A_build_without_the_blazor_script_is_refused(string shape)
    {
        var (exit, error) = Check(Build(shape, (WebViewScript, "webview")));

        Assert.NotEqual(0, exit);
        Assert.Contains($"{BlazorScript} is missing", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("msix")]
    [InlineData("folder")]
    public void A_build_whose_blazor_script_is_empty_is_refused(string shape)
    {
        var (exit, error) = Check(Build(shape, (BlazorScript, "")));

        Assert.NotEqual(0, exit);
        Assert.Contains($"{BlazorScript} is empty", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_path_that_does_not_exist_is_refused()
    {
        var (exit, error) = Check(Path.Combine(_root, "absent.msix"));

        Assert.NotEqual(0, exit);
        Assert.Contains("Desktop build not found", error, StringComparison.Ordinal);
    }

    private string Build(string shape, params (string Path, string Content)[] files)
    {
        var folder = Path.Combine(_root, "output");
        foreach (var (path, content) in files)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }

        if (shape == "folder") return folder;

        var package = Path.Combine(_root, "Backlog.Desktop_1.2.3.0_x64.msix");
        ZipFile.CreateFromDirectory(folder, package);
        return package;
    }

    private static (int Exit, string Error) Check(string path)
    {
        Assert.SkipUnless(PwshInstalled(), "PowerShell 7 (pwsh) is not installed.");

        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = Repository.Root.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-File", "build/Test-DesktopPackage.ps1", "-Path", path })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo)!;
        var error = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, error.GetAwaiter().GetResult());
    }

    private static bool PwshInstalled()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("pwsh", "-NoProfile -Command exit")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });

            process?.WaitForExit(30_000);
            return process is { ExitCode: 0 };
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
