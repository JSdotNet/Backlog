using Backlog.Modules.DevPc.Cli.Disk;
using Backlog.Modules.DevPc.UnitTests.Setup;
using Microsoft.Extensions.Time.Testing;
using DevToolProcessLaunch = Backlog.Modules.DevPc.Cli.DevToolProcessLaunch;
using DevToolProcessRunner = Backlog.Modules.DevPc.Cli.DevToolProcessRunner;
using DevToolProcessResult = Backlog.Modules.DevPc.Cli.DevToolProcessResult;
using IDevToolProcessRunner = Backlog.Modules.DevPc.Cli.IDevToolProcessRunner;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

/// <summary>
/// The worktree script this repository ships, run the way the app runs it, over temporary
/// repositories only (.devbook/domain/dev-pc-management/features.md#disk-space): the report removes
/// nothing and keeps the keep rules, and a removal takes exactly the worktrees passed.
/// </summary>
public sealed class WorktreeScriptTests : IClassFixture<WorktreeScriptTests.ReportedRepositories>, IDisposable
{
    private readonly ReportedRepositories _reported;
    private TemporaryRepositories? _own;

    public WorktreeScriptTests(ReportedRepositories reported) => _reported = reported;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The cut-off the app passes: a file written after it keeps the worktree.</summary>
    private static DateTimeOffset InUseSince => DateTimeOffset.UtcNow.AddHours(-24);

    /// <summary>This test's own repositories, made on first use so a test of the shared report makes none.</summary>
    private TemporaryRepositories Own => _own ??= new();

    public void Dispose() => _own?.Dispose();

    [Theory]
    [InlineData("merged", WorktreeVerdict.Removable, "Branch is merged")]
    [InlineData("gone", WorktreeVerdict.Removable, "Branch is gone on the remote")]
    [InlineData("dirty", WorktreeVerdict.Keep, "Has open changes")]
    [InlineData("locked", WorktreeVerdict.Keep, "Is locked")]
    [InlineData("unmerged", WorktreeVerdict.Keep, "Branch is not merged")]
    public void The_report_gives_each_worktree_the_verdict_its_keep_rules_give(string name, WorktreeVerdict verdict, string reason)
    {
        var worktree = _reported.Find(name);

        Assert.Equal(verdict, worktree.Verdict);
        Assert.Equal(reason, worktree.Reason);
    }

    [Fact]
    public void The_report_gives_each_worktree_its_repository_branch_size_and_newest_write()
    {
        ScriptProcess.RequireScripts();
        var worktree = _reported.Find("merged");

        Assert.Equal(_reported.Repositories.Repository, worktree.Repository, ignoreCase: true);
        Assert.Equal("merged", worktree.Branch);
        Assert.True(worktree.SizeBytes > 0, "A worktree holding README.md has a size.");
        Assert.NotNull(worktree.LastWrite);
        Assert.Null(_reported.Report.Problem);
    }

    [Fact]
    public void The_report_removes_nothing_and_leaves_out_a_worktree_whose_folder_is_on_another_pc()
    {
        ScriptProcess.RequireScripts();
        Assert.All(["merged", "gone", "dirty", "locked", "unmerged"], name => Assert.True(Directory.Exists(_reported.Repositories.PathOf(name))));
        Assert.True(_reported.Repositories.HasRecord("far"));
        Assert.DoesNotContain(_reported.Report.Worktrees, worktree => worktree.Path.EndsWith(@"\far", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_removal_removes_exactly_the_worktrees_passed_and_keeps_their_branches()
    {
        var first = Own.Aged(Own.Merged("first"));
        var second = Own.Aged(Own.Merged("second"));

        var outcomes = await Script().RemoveAsync(Own.Root, [first], InUseSince, Ct);

        var outcome = Assert.Single(outcomes);
        Assert.Equal(WorktreeRemovalAction.Removed, outcome.Action);
        Assert.Equal(first, outcome.Path, ignoreCase: true);
        Assert.False(Directory.Exists(first));
        Assert.True(Directory.Exists(second));
        Assert.True(Own.HasBranch("first"));
    }

    [Fact]
    public async Task Several_worktrees_passed_are_all_removed()
    {
        var first = Own.Aged(Own.Merged("first"));
        var second = Own.Aged(Own.Merged("second"));

        var outcomes = await Script().RemoveAsync(Own.Root, [first, second], InUseSince, Ct);

        Assert.All(outcomes, outcome => Assert.Equal(WorktreeRemovalAction.Removed, outcome.Action));
        Assert.False(Directory.Exists(first));
        Assert.False(Directory.Exists(second));
    }

    [Fact]
    public async Task A_worktree_passed_that_gained_changes_since_the_report_is_kept_with_its_reason()
    {
        var path = Own.Aged(Own.Merged("changed"));
        File.WriteAllText(Path.Combine(path, "late.txt"), "written after the report");

        var outcome = Assert.Single(await Script().RemoveAsync(Own.Root, [path], InUseSince, Ct));

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal("Has open changes", outcome.Reason);
        Assert.True(Directory.Exists(path));
    }

    [Fact]
    public async Task The_record_of_a_worktree_on_another_pc_is_never_pruned()
    {
        var foreign = Own.OnAnotherPc("far");

        var outcome = Assert.Single(await Script().RemoveAsync(Own.Root, [foreign], InUseSince, Ct));

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal("Folder is on another PC", outcome.Reason);
        Assert.True(Own.HasRecord("far"));
    }

    [Fact]
    public async Task A_worktree_passed_with_an_ignored_file_written_since_the_cut_off_is_kept_as_used()
    {
        var path = Own.Aged(Own.Merged("building"));
        Own.Ignore("bin/");
        Directory.CreateDirectory(Path.Combine(path, "bin"));
        File.WriteAllText(Path.Combine(path, "bin", "app.dll"), "built after the report");

        var outcome = Assert.Single(await Script().RemoveAsync(Own.Root, [path], InUseSince, Ct));

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal(WorktreeCandidate.InUseReason, outcome.Reason);
        Assert.True(Directory.Exists(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worktree_with_a_folder_that_cannot_be_read_is_not_offered_and_not_removed(bool ignored)
    {
        var path = Own.Aged(Own.Merged("sealed"));
        if (ignored) Own.Ignore("bin/");
        var bin = Directory.CreateDirectory(Path.Combine(path, "bin")).FullName;
        var script = Script();

        WorktreeReport report;
        WorktreeRemoval outcome;
        using (TemporaryRepositories.Unreadable(bin))
        {
            report = await script.ReportAsync(Own.Root, Ct);
            outcome = Assert.Single(await script.RemoveAsync(Own.Root, [path], InUseSince, Ct));
        }

        var listed = Assert.Single(report.Worktrees);
        Assert.Equal(WorktreeVerdict.Keep, listed.Verdict);
        Assert.Equal("A folder in it cannot be read", listed.Reason);
        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal("A folder in it cannot be read", outcome.Reason);
        Assert.True(Directory.Exists(bin));
    }

    [Fact]
    public async Task A_list_that_names_no_worktree_script_reports_a_problem_and_runs_nothing()
    {
        var runner = new RecordingRunner();

        var report = await new PowerShellWorktreeScript(() => null, runner).ReportAsync(@"D:\", Ct);

        Assert.Empty(report.Worktrees);
        Assert.NotNull(report.Problem);
        Assert.Empty(runner.Launches);
    }

    [Fact]
    public async Task The_script_runs_with_git_and_its_credential_manager_never_asking_for_a_sign_in()
    {
        var runner = new RecordingRunner();

        await new PowerShellWorktreeScript(() => @"C:\tools\clear-gitworktrees.ps1", runner).ReportAsync(@"D:\", Ct);

        var launch = Assert.Single(runner.Launches);
        Assert.Equal("0", launch.Environment?["GIT_TERMINAL_PROMPT"]);
        Assert.Equal("never", launch.Environment?["GCM_INTERACTIVE"]);
    }

    [Fact]
    public async Task A_report_that_does_not_end_by_its_deadline_is_stopped_and_reported_as_a_problem()
    {
        var runner = new RecordingRunner { Hangs = true };
        var time = new FakeTimeProvider();
        var running = new PowerShellWorktreeScript(() => @"C:\tools\clear-gitworktrees.ps1", runner, time).ReportAsync(@"D:\", Ct);

        time.Advance(PowerShellWorktreeScript.ReportDeadline - TimeSpan.FromSeconds(1));
        Assert.False(runner.Token.IsCancellationRequested);

        time.Advance(TimeSpan.FromSeconds(1));
        var report = await running;

        Assert.Empty(report.Worktrees);
        Assert.Contains("did not finish", report.Problem, StringComparison.Ordinal);
        Assert.True(runner.Token.IsCancellationRequested);
    }

    private static PowerShellWorktreeScript Script()
    {
        ScriptProcess.RequireScripts();
        return RealScript();
    }

    private static PowerShellWorktreeScript RealScript() =>
        new(() => RepositoryRoot.File(".tools", "scripts", "clear-gitworktrees.ps1"), new BoundedRunner());

    /// <summary>The real runner under <see cref="ScriptProcess.Deadline"/>, which names the script that outlives it.</summary>
    private sealed class BoundedRunner : IDevToolProcessRunner
    {
        public async Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(ScriptProcess.Deadline);
            try
            {
                return await DevToolProcessRunner.Instance.RunAsync(launch, deadline.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw ScriptProcess.TimedOut(launch.FileName, launch.Arguments, ScriptProcess.Deadline);
            }
        }
    }

    /// <summary>Records each launch and answers an empty report, or waits until it is cancelled.</summary>
    private sealed class RecordingRunner : IDevToolProcessRunner
    {
        public List<DevToolProcessLaunch> Launches { get; } = [];

        public bool Hangs { get; init; }

        /// <summary>The token of the last launch.</summary>
        public CancellationToken Token { get; private set; }

        public async Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            Launches.Add(launch);
            Token = ct;
            if (Hangs) await Task.Delay(Timeout.Infinite, ct);

            return new DevToolProcessResult(0, "[]", string.Empty);
        }
    }

    /// <summary>One worktree of each kind, reported once for the class: a report changes nothing.</summary>
    public sealed class ReportedRepositories : IAsyncLifetime
    {
        public TemporaryRepositories Repositories { get; } = new();

        public WorktreeReport Report { get; private set; } = new([]);

        public WorktreeCandidate Find(string name)
        {
            ScriptProcess.RequireScripts();
            return Assert.Single(Report.Worktrees, worktree => worktree.Path.Equals(Repositories.PathOf(name), StringComparison.OrdinalIgnoreCase));
        }

        public async ValueTask InitializeAsync()
        {
            if (!ScriptProcess.CanRunScripts)
            {
                return;
            }

            Repositories.Merged("merged");
            Repositories.Gone("gone");
            Repositories.Dirty("dirty");
            Repositories.Locked("locked");
            Repositories.Unmerged("unmerged");
            Repositories.OnAnotherPc("far");

            Report = await RealScript().ReportAsync(Repositories.Root, Ct);
        }

        public ValueTask DisposeAsync()
        {
            Repositories.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
