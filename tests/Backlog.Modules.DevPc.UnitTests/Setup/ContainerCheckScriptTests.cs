using System.Diagnostics;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The container part of <c>.tools/scripts/test-developerlaptopsetup.ps1</c>, run in Windows PowerShell as
/// the app runs it. Every program it asks is a stand-in: <c>docker</c> answers and <c>wslc</c> fails.
/// </summary>
public sealed class ContainerCheckScriptTests : IDisposable
{
    private const string WslcIssue = "wslc help check failed.";

    private readonly TemporaryDirectory _temp;

    public ContainerCheckScriptTests()
    {
        // Before the folder, which a skipped constructor would leave behind.
        ScriptProcess.RequireScripts();
        _temp = new("devpcs-container-check");
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_docker_steps_check_passes_whatever_wslc_does()
    {
        var (exit, output) = Check("-Step", "Docker.DockerDesktop");

        Assert.DoesNotContain(WslcIssue, output, StringComparison.Ordinal);
        Assert.True(exit == 0, output);
    }

    [Fact]
    public void The_check_of_the_whole_pc_still_reports_a_failing_wslc()
    {
        var (exit, output) = Check();

        Assert.Contains(WslcIssue, output, StringComparison.Ordinal);
        Assert.Equal(1, exit);
    }

    // The script reads PATH from the registry, so only a function goes before this PC's own programs.
    private (int Exit, string Output) Check(params string[] step)
    {
        var wrapper = _temp.Combine("check.ps1");
        File.WriteAllText(wrapper, """
            param([string]$Script, [string]$Folder, [string]$Step)
            function docker { $global:LASTEXITCODE = 0; 'Docker version 29.0.0' }
            function wslc { throw 'wslc is not ready.' }
            foreach ($name in 'wsl', 'wsl.exe', 'npm', 'dotnet', 'git', 'herdr-app', 'hc') {
              Set-Item -Path "function:$name" -Value { $global:LASTEXITCODE = 0; 'stand-in' }
            }
            $only = @{}
            if ($Step) { $only.Step = $Step }
            & $Script @only -SkipDockerHelloWorld -DevDrive $Folder -CacheRoot $Folder -BacklogRoot $Folder -HerdrRoot $Folder
            exit $LASTEXITCODE
            """);

        return ScriptProcess.Finish(new ProcessStartInfo(
            "powershell.exe",
            [
                "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", wrapper,
                "-Script", RepositoryRoot.File(".tools", "scripts", "test-developerlaptopsetup.ps1"), "-Folder", _temp.Path, .. step
            ]));
    }
}
