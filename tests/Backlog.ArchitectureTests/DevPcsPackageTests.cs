using System.Diagnostics;
using System.Xml.Linq;

namespace Backlog.ArchitectureTests;

/// <summary>
/// Dev PCs ships as its own signed MSIX beside Backlog (local ADR 0103 §8): its own identity, the
/// same publisher, so Backlog's certificate signs it, its own <c>DevPCs.appinstaller</c> with
/// Backlog's update settings, and the <c>devpcs://</c> link Backlog opens it through. A package
/// name or an App Installer address that drifts strands every installed copy on the version it
/// has, which nothing but an install would show; this is what notices.
/// </summary>
public class DevPcsPackageTests
{
    private static readonly XNamespace AppInstaller = "http://schemas.microsoft.com/appx/appinstaller/2018";

    private static string PathOf(params string[] parts) => Path.Combine([Repository.Root.FullName, .. parts]);

    private static XDocument Manifest(string head) =>
        XDocument.Load(PathOf("src", "App", head, "Platforms", "Windows", "Package.appxmanifest"));

    private static XElement Identity(string head) =>
        Manifest(head).Root!.Elements().Single(element => element.Name.LocalName == "Identity");

    private static XDocument Template(string name) => XDocument.Load(PathOf("build", name));

    [Fact]
    public void Dev_pcs_has_its_own_identity_under_backlogs_publisher()
    {
        var devPcs = Identity("Backlog.DevPcs");
        var backlog = Identity("Backlog.Desktop");

        Assert.Equal("JSdotNet.DevPcs", devPcs.Attribute("Name")?.Value);
        Assert.NotEqual(backlog.Attribute("Name")?.Value, devPcs.Attribute("Name")?.Value);
        Assert.Equal(backlog.Attribute("Publisher")?.Value, devPcs.Attribute("Publisher")?.Value);
    }

    [Fact]
    public void Dev_pcs_registers_the_devpcs_link()
    {
        var protocols = Manifest("Backlog.DevPcs").Descendants()
            .Where(element => element.Name.LocalName == "Protocol")
            .Select(element => element.Attribute("Name")?.Value)
            .ToList();

        Assert.Equal(["devpcs"], protocols);
    }

    [Fact]
    public void The_app_installer_reads_its_own_file_from_the_latest_release()
    {
        var root = Template("DevPCs.appinstaller.template").Root!;

        Assert.Equal(
            "https://github.com/JSdotNet/Backlog/releases/latest/download/DevPCs.appinstaller",
            root.Attribute("Uri")?.Value);
        Assert.StartsWith(
            "https://github.com/JSdotNet/Backlog/releases/download/{TAG}/",
            root.Element(AppInstaller + "MainPackage")?.Attribute("Uri")?.Value,
            StringComparison.Ordinal);
    }

    /// <summary>"As Backlog does": the same check when it starts, at most every 8 hours, with a
    /// prompt, and the same background task.</summary>
    [Fact]
    public void Dev_pcs_checks_for_updates_as_backlog_does()
    {
        var devPcs = Template("DevPCs.appinstaller.template").Root!.Element(AppInstaller + "UpdateSettings");
        var backlog = Template("Backlog.Desktop.appinstaller.template").Root!.Element(AppInstaller + "UpdateSettings");

        Assert.NotNull(devPcs);
        Assert.Equal("8", devPcs.Element(AppInstaller + "OnLaunch")?.Attribute("HoursBetweenUpdateChecks")?.Value);
        Assert.Equal(backlog!.ToString(SaveOptions.DisableFormatting), devPcs.ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>Run through <c>pwsh</c> as the release job runs it, so the claim is about the file
    /// the job writes.</summary>
    [Fact]
    public void The_release_script_writes_dev_pcs_app_installer_from_its_template()
    {
        Assert.SkipUnless(PwshInstalled(), "PowerShell 7 (pwsh) is not installed.");

        var output = Path.Combine(Path.GetTempPath(), $"devpcs-{Guid.NewGuid():N}", "DevPCs.appinstaller");
        try
        {
            var command =
                "$ErrorActionPreference = 'Stop'; "
                + "& ./build/New-AppInstaller.ps1 -Version 1.2.3.0 -Tag v1.2.3 "
                + "-MsixFileName Backlog.DevPcs_1.2.3.0_x64.msix -Name JSdotNet.DevPcs "
                + "-TemplatePath ./build/DevPCs.appinstaller.template "
                + $"-OutputPath '{output}'";

            var (exit, error) = Pwsh(command);
            Assert.True(exit == 0, $"New-AppInstaller.ps1 exited {exit}: {error}");

            var root = XDocument.Load(output).Root!;
            var package = root.Element(AppInstaller + "MainPackage")!;
            Assert.Equal("https://github.com/JSdotNet/Backlog/releases/latest/download/DevPCs.appinstaller", root.Attribute("Uri")?.Value);
            Assert.Equal("1.2.3.0", root.Attribute("Version")?.Value);
            Assert.Equal("JSdotNet.DevPcs", package.Attribute("Name")?.Value);
            Assert.Equal(
                "https://github.com/JSdotNet/Backlog/releases/download/v1.2.3/Backlog.DevPcs_1.2.3.0_x64.msix",
                package.Attribute("Uri")?.Value);
        }
        finally
        {
            var folder = Path.GetDirectoryName(output)!;
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static (int Exit, string Error) Pwsh(string command)
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = Repository.Root.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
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
