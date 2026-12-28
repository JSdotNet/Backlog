using System.Diagnostics;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// Runs a script or a program for a test under a deadline, and says whether this PC's Windows
/// PowerShell can run the setup scripts at all.
/// </summary>
internal static class ScriptProcess
{
    /// <summary>How long one script may take; the slowest needs a few seconds.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    /// <summary>What a script runs before its first JSON call, or Windows PowerShell can hang on it.</summary>
    public const string BeforeJson = """
        if ($PSVersionTable.PSVersion.Major -lt 6) {
          Add-Type -Namespace JsonHang -Name Kernel32 -MemberDefinition '[DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr LoadLibrary(string path);'
          [void][JsonHang.Kernel32]::LoadLibrary((Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'webengine4.dll'))
        }
        """;

    private static readonly Lazy<string?> Problem = new(Probe);

    private static bool OnGitHubActions => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    /// <summary>Whether the setup scripts can run here.</summary>
    public static bool CanRunScripts => OperatingSystem.IsWindows() && Problem.Value is null;

    /// <summary>
    /// Skips the test where the setup scripts cannot run. On GitHub Actions a Windows PowerShell that
    /// cannot read JSON fails it instead, so the suite there never goes green without these tests.
    /// </summary>
    public static void RequireScripts()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The setup scripts are Windows-only.");
        if (Problem.Value is not { } problem) return;

        Assert.False(OnGitHubActions, problem);
        Assert.Skip(problem);
    }

    /// <summary>Runs <paramref name="start"/> to its end, standard output before standard error.</summary>
    /// <exception cref="TimeoutException">It outlived <paramref name="deadline"/>, or
    /// <see cref="Deadline"/> when null, and was stopped with every process it started.</exception>
    public static (int Exit, string Output) Finish(ProcessStartInfo start, TimeSpan? deadline = null)
    {
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;
        var limit = deadline ?? Deadline;

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();

        // The streams too: a process it left running holds them open after it has ended.
        if (!process.WaitForExit(limit) || !Task.WaitAll([output, error], limit))
        {
            process.Kill(entireProcessTree: true);
            throw TimedOut(start.FileName, [.. start.ArgumentList, start.Arguments], limit);
        }

        return (process.ExitCode, output.Result + error.Result);
    }

    /// <summary>The failure of a program that outlived <paramref name="limit"/>.</summary>
    public static TimeoutException TimedOut(string fileName, IEnumerable<string> arguments, TimeSpan limit) =>
        new($"'{fileName} {string.Join(' ', arguments).Trim()}' did not finish within {limit.TotalSeconds:0} seconds and was stopped.");

    /// <summary>How long Windows PowerShell may take to show that it can run the setup scripts.</summary>
    /// <remarks>Longer on GitHub Actions: tests may start in parallel there, and a first start has taken
    /// over 100 seconds.</remarks>
    public static TimeSpan ProbeDeadline(bool onGitHubActions) =>
        onGitHubActions ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(30);

    // Prepared as the scripts are, then reading and writing one property, because an empty object
    // passes where the scripts' own JSON hangs.
    private static string? Probe()
    {
        var limit = ProbeDeadline(OnGitHubActions);
        try
        {
            var (exit, output) = Finish(
                new ProcessStartInfo("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", $"{BeforeJson}\n'{{\"a\":1}}' | ConvertFrom-Json | ConvertTo-Json"]),
                limit);

            return exit == 0 ? null : $"Windows PowerShell cannot read JSON on this PC: {output}";
        }
        catch (TimeoutException)
        {
            return $"Windows PowerShell did not answer on this PC within {limit.TotalSeconds:0} seconds, so no setup script can run.";
        }
    }
}
