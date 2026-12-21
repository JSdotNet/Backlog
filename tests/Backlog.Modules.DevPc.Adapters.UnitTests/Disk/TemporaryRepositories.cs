using System.Diagnostics;
using System.Security.Principal;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Disk;

/// <summary>
/// A repository with a bare "remote" and linked worktrees, all inside a temporary folder of its own,
/// for the worktree script to report on and remove from. Git runs with no global or system config,
/// so nothing on this PC changes what it does, and nothing outside the folder is touched.
/// </summary>
public sealed class TemporaryRepositories : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devpcs-worktrees");

    public TemporaryRepositories()
    {
        File.WriteAllText(_temp.Combine("empty.gitconfig"), string.Empty);

        var seed = _temp.Combine("seed");
        Git(_temp.Path, "init", "--quiet", "--initial-branch=main", seed);
        File.WriteAllText(Path.Combine(seed, "README.md"), "# Repository\n");
        Git(seed, "add", ".");
        Git(seed, "commit", "--quiet", "-m", "First");
        Git(_temp.Path, "clone", "--quiet", "--bare", seed, Remote);
        Git(_temp.Path, "clone", "--quiet", Remote, Repository);
    }

    /// <summary>The folder the script is given as its root; the bare remote and the seed sit outside it.</summary>
    public string Root => _temp.Combine("root");

    /// <summary>The main worktree of the repository.</summary>
    public string Repository => _temp.Combine("root", "repos", "app");

    private string Remote => _temp.Combine("remote.git");

    /// <summary>The path of the worktree named <paramref name="name"/>.</summary>
    public string PathOf(string name) => _temp.Combine("root", "wt", name);

    /// <summary>A worktree on a new branch from main, with no commits of its own: merged.</summary>
    public string Merged(string name)
    {
        Git(Repository, "worktree", "add", "--quiet", "-b", name, PathOf(name));
        return PathOf(name);
    }

    /// <summary>A worktree with a commit main does not have.</summary>
    public string Unmerged(string name)
    {
        var path = Merged(name);
        Commit(path, "work.txt");
        return path;
    }

    /// <summary>A worktree whose branch was pushed, then deleted on the remote.</summary>
    public string Gone(string name)
    {
        var path = Unmerged(name);
        Git(path, "push", "--quiet", "-u", "origin", name);
        Git(Repository, "push", "--quiet", "origin", "--delete", name);
        return path;
    }

    /// <summary>A merged worktree with a file git does not know yet.</summary>
    public string Dirty(string name)
    {
        var path = Merged(name);
        File.WriteAllText(Path.Combine(path, "notes.txt"), "open change");
        return path;
    }

    /// <summary>A merged worktree that is locked.</summary>
    public string Locked(string name)
    {
        var path = Merged(name);
        Git(Repository, "worktree", "lock", path);
        return path;
    }

    /// <summary>
    /// A worktree whose record points at a folder in a user profile that is not on this PC, as a .git synced
    /// from another PC shows it. The record is rewritten in this repository's own admin folder; the
    /// foreign path is only ever compared, never created.
    /// </summary>
    public string OnAnotherPc(string name)
    {
        Merged(name);
        var foreign = $@"C:\Users\nobody-{Guid.NewGuid():N}\wt\{name}";
        File.WriteAllText(Path.Combine(Repository, ".git", "worktrees", name, "gitdir"), foreign.Replace('\\', '/') + "/.git\n");
        Directory.Delete(PathOf(name), recursive: true);
        return foreign;
    }

    /// <summary>Dates every file in <paramref name="worktree"/> three days back, so no write counts as recent.</summary>
    public string Aged(string worktree)
    {
        var old = DateTime.UtcNow.AddDays(-3);
        foreach (var file in Directory.EnumerateFiles(worktree, "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, old);
        }

        return worktree;
    }

    /// <summary>Adds <paramref name="pattern"/> to the repository's own exclude file, which every worktree of it reads.</summary>
    public void Ignore(string pattern)
    {
        var info = Directory.CreateDirectory(Path.Combine(Repository, ".git", "info"));
        File.AppendAllText(Path.Combine(info.FullName, "exclude"), pattern + "\n");
    }

    /// <summary>Denies this account listing <paramref name="folder"/> until the result is disposed, so the
    /// folder can be deleted again.</summary>
    public static IDisposable Unreadable(string folder)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The folder is sealed with a Windows access rule.");
        return new SealedFolder(folder);
    }

    /// <summary>Whether the repository still has the branch <paramref name="name"/>.</summary>
    public bool HasBranch(string name) => Git(Repository, "branch", "--list", name).Trim().Length > 0;

    /// <summary>Whether the repository still lists a worktree record named <paramref name="name"/>.</summary>
    public bool HasRecord(string name) => Directory.Exists(Path.Combine(Repository, ".git", "worktrees", name));

    public void Commit(string worktree, string file)
    {
        File.WriteAllText(Path.Combine(worktree, file), Guid.NewGuid().ToString());
        Git(worktree, "add", ".");
        Git(worktree, "commit", "--quiet", "-m", file);
    }

    public void Dispose() => _temp.Dispose();

    private sealed class SealedFolder : IDisposable
    {
        private readonly string _folder;
        private readonly string _account;

        public SealedFolder(string folder)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();

            using var identity = WindowsIdentity.GetCurrent();
            _account = $"*{identity.User!.Value}";
            _folder = folder;
            Icacls("/deny", $"{_account}:(RD)");
        }

        public void Dispose()
        {
            // Gone when the script removed it after all, which the test's own assertion then says.
            if (Directory.Exists(_folder)) Icacls("/remove:d", _account);
        }

        private void Icacls(string action, string rule)
        {
            var start = new ProcessStartInfo("icacls") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { _folder, action, rule }) start.ArgumentList.Add(argument);

            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, $"icacls {action} failed: {output}");
        }
    }

    private string Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["GIT_CONFIG_GLOBAL"] = _temp.Combine("empty.gitconfig");
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_AUTHOR_NAME"] = start.Environment["GIT_COMMITTER_NAME"] = "Test";
        start.Environment["GIT_AUTHOR_EMAIL"] = start.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {error.Result}");
        return output;
    }
}
