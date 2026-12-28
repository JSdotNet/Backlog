using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

public sealed class ScriptProcessTests
{
    [Fact]
    public void A_program_that_outlives_its_deadline_is_stopped_with_what_it_started_and_named()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Starts cmd.exe and ping.exe.");
        using var temp = new TemporaryDirectory("devpcs-script-process");
        var name = $"hang-{Guid.NewGuid():N}";
        var ping = temp.Combine($"{name}.exe");
        var answered = temp.Combine("answered.txt");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), ping);

        var error = Assert.Throws<TimeoutException>(() =>
            ScriptProcess.Finish(new ProcessStartInfo("cmd.exe", $"/c {ping} -n 60 127.0.0.1 > {answered}"), TimeSpan.FromSeconds(5)));

        Assert.Contains(name, error.Message, StringComparison.Ordinal);
        Assert.Contains("did not finish within 5 seconds", error.Message, StringComparison.Ordinal);

        // cmd.exe creates the file as it starts the child, so there was one to stop.
        Assert.True(File.Exists(answered));
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process) Assert.True(process.WaitForExit(TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public void A_program_that_ends_answers_its_exit_code_and_both_streams()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Starts cmd.exe.");

        var (exit, output) = ScriptProcess.Finish(new ProcessStartInfo("cmd.exe", "/c echo said& echo failed 1>&2& exit 3"));

        Assert.Equal(3, exit);
        Assert.Contains("said", output, StringComparison.Ordinal);
        Assert.Contains("failed", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, 300)]
    [InlineData(false, 30)]
    public void Windows_PowerShell_gets_longer_to_answer_on_GitHub_Actions(bool onGitHubActions, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), ScriptProcess.ProbeDeadline(onGitHubActions));

    [Fact]
    public void Every_setup_script_prepares_Windows_PowerShell_before_its_first_JSON_call()
    {
        // merge-claudepermissions.ps1 starts itself again in PowerShell 7 before it reads any.
        var scripts = Directory.GetFiles(Path.GetDirectoryName(RepositoryRoot.File(".tools", "scripts", "install-herdr.ps1"))!, "*.ps1")
            .Where(path => Path.GetFileName(path) is not "merge-claudepermissions.ps1")
            .Select(path => (Name: Path.GetFileName(path), Text: Unindented(File.ReadAllText(path))))
            .Where(script => FirstJsonCall(script.Text) >= 0)
            .ToList();

        Assert.NotEmpty(scripts);
        Assert.All(scripts, script => Assert.InRange(
            script.Text.IndexOf(Unindented(ScriptProcess.BeforeJson), StringComparison.Ordinal), 0, FirstJsonCall(script.Text)));
    }

    private static int FirstJsonCall(string script) =>
        Regex.Match(script, @"^[^#\n]*\bConvert(From|To)-Json\b", RegexOptions.Multiline) is { Success: true } call ? call.Index : -1;

    private static string Unindented(string script) =>
        string.Join('\n', script.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()));
}
