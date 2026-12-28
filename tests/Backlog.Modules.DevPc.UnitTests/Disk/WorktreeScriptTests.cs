using System.Diagnostics;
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

    [Theory]
    [InlineData("bin")]
    [InlineData("+cache")]
    public async Task Trying_again_removes_what_a_file_held_open_left_behind(string folder)
    {
        var path = Own.Built("held", folder);

        var failed = await RemoveWhileHeldAsync(path, folder);
        Assert.Equal(WorktreeRemovalAction.Failed, failed.Action);
        Assert.Equal("Another program is using a file in it. Close that program and try again.", failed.Reason);
        Assert.False(Own.HasRecord("held"));

        var outcome = await RemoveAsync(path);

        Assert.Equal(WorktreeRemovalAction.Removed, outcome.Action);
        Assert.False(Directory.Exists(path));
        Assert.True(Own.HasBranch("held"));
    }

    [Fact]
    public async Task What_a_removal_left_behind_stays_removable_while_the_file_is_still_held_open()
    {
        var path = Own.Built("held");
        await RemoveWhileHeldAsync(path);

        var again = await RemoveWhileHeldAsync(path);
        Assert.Equal(WorktreeRemovalAction.Failed, again.Action);
        Assert.Equal("Another program is using a file in it. Close that program and try again.", again.Reason);

        Assert.Equal(WorktreeRemovalAction.Removed, (await RemoveAsync(path)).Action);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_listed_as_one_that_can_go()
    {
        var path = Own.Built("held");
        await RemoveWhileHeldAsync(path);

        var listed = Assert.Single((await Script().ReportAsync(Own.Root, Ct)).Worktrees);

        Assert.Equal(path, listed.Path, ignoreCase: true);
        Assert.Equal(Own.Repository, listed.Repository, ignoreCase: true);
        Assert.Equal("held", listed.Branch);
        Assert.Equal(WorktreeVerdict.Removable, listed.Verdict);
        Assert.Equal("An earlier removal did not finish", listed.Reason);
        Assert.True(listed.SizeBytes > 0, "The file that was held open is still there.");
        Assert.True(Directory.Exists(path));
    }

    [Fact]
    public async Task A_folder_the_script_was_not_removing_is_kept()
    {
        var path = Own.Built("half");
        Own.HalfRemoveWithGit(path, Path.Combine(path, "bin", "app.dll"));

        await AssertKeptAsync(path, $"Not a worktree of a repository under {Own.Root}");
    }

    [Fact]
    public async Task A_removal_that_was_only_tried_out_does_not_make_the_folder_removable()
    {
        ScriptProcess.RequireScripts();
        var path = Own.Built("half");
        Assert.Contains("Would remove", RunAtTheConsole("-Worktree", path, "-WhatIf"), StringComparison.Ordinal);
        Own.HalfRemoveWithGit(path, Path.Combine(path, "bin", "app.dll"));

        await AssertKeptAsync(path, $"Not a worktree of a repository under {Own.Root}");
    }

    [Fact]
    public async Task A_removal_git_refused_does_not_make_the_folder_removable()
    {
        var path = Own.Built("half");
        using (Own.RefusedByGit("half"))
        {
            Assert.Equal(WorktreeRemovalAction.Failed, (await RemoveAsync(path)).Action);
            Assert.True(Own.HasRecord("half"));
        }

        Own.HalfRemoveWithGit(path, Path.Combine(path, "bin", "app.dll"));

        await AssertKeptAsync(path, $"Not a worktree of a repository under {Own.Root}");
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_a_new_file_is_in_it()
    {
        var path = await LeftBehindAsync();
        File.WriteAllText(Path.Combine(path, "notes.txt"), "new work");

        await AssertKeptAsync(path, ChangedReason);
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_an_old_file_was_moved_into_it()
    {
        var path = await LeftBehindAsync();
        var old = Path.Combine(Own.Root, "old.txt");
        File.WriteAllText(old, "written long ago");
        File.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-9));
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-9));
        File.Move(old, Path.Combine(path, "old.txt"));

        await AssertKeptAsync(path, ChangedReason);
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_a_file_in_it_was_changed()
    {
        var path = await LeftBehindAsync();
        File.WriteAllText(Path.Combine(path, "bin", "app.dll"), "changed after the removal");

        await AssertKeptAsync(path, ChangedReason);
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_the_folder_was_made_again()
    {
        var path = await LeftBehindAsync();
        Directory.SetCreationTimeUtc(path, DateTime.UtcNow);

        await AssertKeptAsync(path, "The folder was made again after its removal started");
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_it_points_at_another_repository()
    {
        var path = await LeftBehindAsync("+cache");
        var gitFile = Path.Combine(path, ".git");
        Assert.True(File.Exists(gitFile));
        // Git hides the file, and a hidden file cannot be written over.
        File.SetAttributes(gitFile, FileAttributes.Normal);
        File.WriteAllText(gitFile, "gitdir: C:/elsewhere/.git/worktrees/one\n");

        await AssertKeptAsync(path, "Belongs to another repository");
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_another_repository_lists_it()
    {
        var path = await LeftBehindAsync();
        Own.ListedElsewhere(path);

        await AssertKeptAsync(path, "Belongs to another repository");
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_it_holds_another_worktree()
    {
        var path = await LeftBehindAsync();
        Own.ListedElsewhere(Path.Combine(path, "bin", "inner"));

        await AssertKeptAsync(path, NestedReason);
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_a_repositorys_worktrees_cannot_be_read()
    {
        var path = await LeftBehindAsync();
        using (TemporaryRepositories.Unreadable(Own.ListedElsewhere(@"C:\elsewhere")))
        {
            await AssertKeptAsync(path, "Not every repository could be asked whether it is a worktree");
        }
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_a_folder_in_it_cannot_be_read()
    {
        var path = await LeftBehindAsync();
        using (TemporaryRepositories.Unreadable(Path.Combine(path, "bin")))
        {
            await AssertKeptAsync(path, "A folder in it cannot be read");
        }
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_it_was_written_since_the_cut_off()
    {
        var path = await LeftBehindAsync();

        var outcome = Assert.Single(await Script().RemoveAsync(Own.Root, [path], DateTimeOffset.UtcNow.AddDays(-4), Ct));

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal(WorktreeCandidate.InUseReason, outcome.Reason);
        Assert.True(File.Exists(Path.Combine(path, "bin", "app.dll")));
    }

    [Fact]
    public async Task Removing_a_worktree_with_a_folder_link_leaves_no_folder_and_keeps_what_the_link_leads_to()
    {
        Assert.SkipUnless(Own.GitLeavesLinksAlone(), "The installed git is older than 2.54.0, so the script keeps a worktree with a link.");
        var target = Directory.CreateDirectory(Path.Combine(Own.Root, "shared")).FullName;
        File.WriteAllText(Path.Combine(target, "keep.txt"), "not part of the worktree");
        var path = Own.Built("linked");
        DirectoryLinks.Create(Path.Combine(path, "bin", "shared"), target);

        Assert.Equal(WorktreeRemovalAction.Removed, (await RemoveAsync(path)).Action);

        Assert.False(Directory.Exists(path));
        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
    }

    [Fact]
    public async Task Removing_what_was_left_behind_takes_a_link_and_not_what_it_leads_to()
    {
        Assert.SkipUnless(Own.GitLeavesLinksAlone(), "The installed git is older than 2.54.0, so the script keeps a worktree with a link.");
        var target = Directory.CreateDirectory(Path.Combine(Own.Root, "shared")).FullName;
        File.WriteAllText(Path.Combine(target, "keep.txt"), "not part of the worktree");
        var path = Own.Built("held");
        var link = Path.Combine(path, "bin", "shared");
        DirectoryLinks.Create(link, target);
        await RemoveWhileHeldAsync(path);
        Assert.True(Directory.Exists(link));

        Assert.Equal(WorktreeRemovalAction.Removed, (await RemoveAsync(path)).Action);

        Assert.False(Directory.Exists(path));
        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
    }

    [Fact]
    public async Task A_worktree_with_another_worktree_inside_it_is_kept()
    {
        var path = Own.Built("outer", ".claude");
        Own.Aged(Own.NestedWorktree(Path.Combine(path, ".claude", "worktrees", "inner")));

        await AssertKeptAsync(path, NestedReason);
        Assert.Equal("work nobody committed", File.ReadAllText(Path.Combine(path, ".claude", "worktrees", "inner", "README.md")));
    }

    [Fact]
    public async Task A_worktree_with_a_clone_inside_it_is_kept()
    {
        var path = Own.Built("outer");
        Own.Aged(Own.NestedClone(Path.Combine(path, "bin", "clone")));

        await AssertKeptAsync(path, NestedReason);
        Assert.Equal("work nobody committed", File.ReadAllText(Path.Combine(path, "bin", "clone", "README.md")));
    }

    [Fact]
    public async Task A_worktree_with_a_bare_repository_inside_it_is_kept()
    {
        var path = Own.Built("outer");
        Own.NestedBareClone(Path.Combine(path, "bin", "copy.git"));
        Own.Aged(path);

        await AssertKeptAsync(path, NestedReason);
        Assert.True(File.Exists(Path.Combine(path, "bin", "copy.git", "HEAD")));
    }

    [Fact]
    public async Task A_worktree_with_a_clone_in_a_synced_folder_inside_it_is_kept()
    {
        var path = Own.Built("outer");
        Own.Aged(Own.NestedClone(Path.Combine(path, "bin", "synced", "clone")));
        TemporaryRepositories.MarkAsSynced(Path.Combine(path, "bin", "synced"));

        await AssertKeptAsync(path, NestedReason);
        Assert.True(File.Exists(Path.Combine(path, "bin", "synced", "clone", "README.md")));
    }

    [Fact]
    public async Task A_recent_write_in_a_synced_folder_keeps_the_worktree()
    {
        var path = Own.Built("outer");
        var synced = Directory.CreateDirectory(Path.Combine(path, "bin", "synced")).FullName;
        File.WriteAllText(Path.Combine(synced, "notes.txt"), "written just now");
        TemporaryRepositories.MarkAsSynced(synced);

        var outcome = await RemoveAsync(path);

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal(WorktreeCandidate.InUseReason, outcome.Reason);
        Assert.True(File.Exists(Path.Combine(synced, "notes.txt")));
    }

    [Theory]
    [InlineData("git version 2.53.0.windows.1")]
    [InlineData("git version 2.9.0.windows.1")]
    [InlineData("git version 2.54.0.rc1.windows.1")]
    [InlineData("no version")]
    public async Task A_worktree_with_a_folder_link_is_kept_when_git_would_follow_it(string version)
    {
        var target = Directory.CreateDirectory(Path.Combine(Own.Root, "shared")).FullName;
        File.WriteAllText(Path.Combine(target, "keep.txt"), "not part of the worktree");
        var path = Own.Built("linked");
        DirectoryLinks.Create(Path.Combine(path, "bin", "shared"), target);

        await AssertKeptAsync(path, "A folder link is inside it, and this Git may delete what it leads to. Update Git to 2.54.0 or later, then try again.", Own.GitNaming(version));
        Assert.True(File.Exists(Path.Combine(target, "keep.txt")));
    }

    [Theory]
    [InlineData("git version 2.53.0.windows.1", false)]
    [InlineData("git version 2.54.0.windows.1", true)]
    [InlineData("git version 3.0.0.windows.2", true)]
    public async Task A_worktree_can_go_without_a_folder_link_or_with_a_git_that_leaves_links_alone(string version, bool linked)
    {
        var path = Own.Built("plain");
        if (linked) DirectoryLinks.Create(Path.Combine(path, "bin", "shared"), Directory.CreateDirectory(Path.Combine(Own.Root, "shared")).FullName);

        var report = await Script(Own.GitNaming(version)).ReportAsync(Own.Root, Ct);

        Assert.Equal(WorktreeVerdict.Removable, Assert.Single(report.Worktrees).Verdict);
    }

    [Fact]
    public async Task What_a_removal_left_behind_is_kept_when_a_clone_is_inside_it()
    {
        var path = await LeftBehindAsync();
        Own.NestedClone(Path.Combine(path, "bin", "clone"));

        await AssertKeptAsync(path, NestedReason);
    }

    [Fact]
    public async Task A_file_git_does_not_know_keeps_the_worktree_when_git_is_set_not_to_show_it()
    {
        var path = Own.Aged(Own.Dirty("quiet"));
        Own.Configure("status.showUntrackedFiles", "no");

        await AssertKeptAsync(path, "Has open changes");
        Assert.True(File.Exists(Path.Combine(path, "notes.txt")));
    }

    [Theory]
    [InlineData("--assume-unchanged")]
    [InlineData("--skip-worktree")]
    public async Task A_file_git_was_told_not_to_check_keeps_the_worktree(string flag)
    {
        var path = Own.Merged("marked");
        Own.Mark(path, flag, "README.md");
        File.WriteAllText(Path.Combine(path, "README.md"), "an edit git does not report");
        Own.Aged(path);

        await AssertKeptAsync(path, "Has a file git was told not to check for changes");
        Assert.Equal("an edit git does not report", File.ReadAllText(Path.Combine(path, "README.md")));
    }

    [Fact]
    public async Task A_note_that_cannot_be_deleted_does_not_hide_that_the_folder_was_removed()
    {
        var path = await LeftBehindAsync();
        using (Own.NotesHeldOpen())
        {
            Assert.Equal(WorktreeRemovalAction.Removed, (await RemoveAsync(path)).Action);
        }

        Assert.False(Directory.Exists(path));
    }

    [Theory]
    [InlineData("-Force")]
    [InlineData("-IncludeUnmerged")]
    public async Task What_a_wider_removal_left_behind_goes_only_with_the_same_switch(string widened)
    {
        var path = Own.Built("wide");
        using (TemporaryRepositories.HeldOpen(Path.Combine(path, "bin", "app.dll")))
        {
            Assert.Contains("Failed", RunAtTheConsole("-Worktree", path, widened), StringComparison.Ordinal);
        }

        await AssertKeptAsync(path, $"Its removal was started with {widened}");

        RunAtTheConsole("-Worktree", path, widened);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task What_a_removal_left_behind_and_may_not_be_deleted_fails_with_the_real_reason()
    {
        var path = await LeftBehindAsync();
        WorktreeRemoval outcome;
        using (TemporaryRepositories.Undeletable(Path.Combine(path, "bin", "app.dll")))
        {
            outcome = await RemoveAsync(path);
        }

        Assert.Equal(WorktreeRemovalAction.Failed, outcome.Action);
        Assert.StartsWith("Windows could not remove it: ", outcome.Reason, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(path, "bin", "app.dll")));
    }

    [Fact]
    public async Task Removing_what_was_left_behind_takes_a_read_only_file()
    {
        var path = Own.Built("held");
        var readOnly = Path.Combine(path, "bin", "sealed.dll");
        File.WriteAllText(readOnly, "built");
        Own.Aged(path);
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        await RemoveWhileHeldAsync(path);
        Assert.True(File.Exists(readOnly));

        Assert.Equal(WorktreeRemovalAction.Removed, (await RemoveAsync(path)).Action);
        Assert.False(Directory.Exists(path));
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

    private const string NestedReason = "Another repository or worktree is inside it";

    private const string ChangedReason = "A file in it is new or changed since its removal started";

    private static string ScriptPath => RepositoryRoot.File(".tools", "scripts", "clear-gitworktrees.ps1");

    /// <summary>Runs the script with switches the app never passes.</summary>
    private string RunAtTheConsole(params string[] arguments)
    {
        ScriptProcess.RequireScripts();
        var (exit, output) = ScriptProcess.Finish(new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", ScriptPath, "-Root", Own.Root, .. arguments]));
        Assert.True(exit == 0, output);
        return output;
    }

    private async Task<WorktreeRemoval> RemoveAsync(string worktree, string? gitFolder = null) =>
        Assert.Single(await Script(gitFolder).RemoveAsync(Own.Root, [worktree], InUseSince, Ct));

    private async Task<WorktreeRemoval> RemoveWhileHeldAsync(string worktree, string folder = "bin")
    {
        using (TemporaryRepositories.HeldOpen(Path.Combine(worktree, folder, "app.dll")))
        {
            return await RemoveAsync(worktree);
        }
    }

    /// <summary>A worktree whose removal by the script failed half way, with nothing holding it any more.</summary>
    private async Task<string> LeftBehindAsync(string folder = "bin")
    {
        var path = Own.Built("held", folder);
        Assert.Equal(WorktreeRemovalAction.Failed, (await RemoveWhileHeldAsync(path, folder)).Action);
        Assert.True(File.Exists(Path.Combine(path, folder, "app.dll")));
        return path;
    }

    /// <summary>Asserts that neither the report offers <paramref name="path"/> nor a removal takes it.</summary>
    /// <param name="path">The worktree or what is left of it.</param>
    /// <param name="reason">Why the removal keeps it.</param>
    /// <param name="gitFolder">The folder of the git the script finds; null for the installed one.</param>
    private async Task AssertKeptAsync(string path, string reason, string? gitFolder = null)
    {
        var report = await Script(gitFolder).ReportAsync(Own.Root, Ct);
        Assert.DoesNotContain(report.Worktrees, worktree => worktree.Verdict is WorktreeVerdict.Removable);

        var outcome = await RemoveAsync(path, gitFolder);

        Assert.Equal(WorktreeRemovalAction.Kept, outcome.Action);
        Assert.Equal(reason, outcome.Reason);
        Assert.True(Directory.Exists(path));
    }

    private static PowerShellWorktreeScript Script(string? gitFolder = null)
    {
        ScriptProcess.RequireScripts();
        return RealScript(gitFolder);
    }

    private static PowerShellWorktreeScript RealScript(string? gitFolder = null) =>
        new(() => ScriptPath, new BoundedRunner(gitFolder));

    /// <summary>The real runner under <see cref="ScriptProcess.Deadline"/>, which names the script that outlives it.</summary>
    private sealed class BoundedRunner(string? gitFolder) : IDevToolProcessRunner
    {
        public async Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(ScriptProcess.Deadline);
            if (gitFolder is not null)
            {
                launch = launch with
                {
                    Environment = new Dictionary<string, string>(launch.Environment ?? new Dictionary<string, string>())
                    {
                        ["PATH"] = gitFolder + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
                    }
                };
            }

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
