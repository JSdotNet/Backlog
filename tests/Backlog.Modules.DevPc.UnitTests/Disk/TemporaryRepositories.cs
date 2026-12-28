using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Backlog.Modules.DevPc.UnitTests.Disk;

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

    /// <summary>A merged worktree, last written three days ago, with a file git ignores in <paramref name="folder"/>.
    /// Git removes entries in name order, so a folder that sorts before <c>.git</c> keeps that file in a
    /// half removed worktree.</summary>
    public string Built(string name, string folder = "bin")
    {
        var path = Merged(name);
        Ignore($"{folder}/");
        Directory.CreateDirectory(Path.Combine(path, folder));
        File.WriteAllText(Path.Combine(path, folder, "app.dll"), "built");
        return Aged(path);
    }

    /// <summary>A worktree of the same repository in the folder <paramref name="inside"/>, with work nobody committed.</summary>
    public string NestedWorktree(string inside)
    {
        Git(Repository, "worktree", "add", "--quiet", "-b", "nested", inside);
        File.WriteAllText(Path.Combine(inside, "README.md"), "work nobody committed");
        return inside;
    }

    /// <summary>A clone in the folder <paramref name="inside"/>, with work nobody committed.</summary>
    public string NestedClone(string inside)
    {
        Git(_temp.Path, "clone", "--quiet", Remote, inside);
        File.WriteAllText(Path.Combine(inside, "README.md"), "work nobody committed");
        return inside;
    }

    /// <summary>A bare clone in the folder <paramref name="inside"/>.</summary>
    public void NestedBareClone(string inside) => Git(_temp.Path, "clone", "--quiet", "--bare", Remote, inside);

    /// <summary>
    /// A folder with a git command that names <paramref name="version"/> as its own and passes the rest to
    /// the installed git, but never lets it remove a worktree.
    /// </summary>
    public string GitNaming(string version)
    {
        var folder = Directory.CreateDirectory(_temp.Combine("other-git")).FullName;
        var installed = Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator)
            .Where(entry => entry.Length > 0).Select(entry => Path.Combine(entry, "git.exe")).First(File.Exists);
        File.WriteAllText(Path.Combine(folder, "git.cmd"), $"""
            @echo off
            if "%~1"=="--version" (
              echo {version}
              exit /b 0
            )
            echo %* | "%SystemRoot%\System32\findstr.exe" /c:"worktree remove" >nul && exit /b 1
            "{installed}" %*
            """.ReplaceLineEndings("\r\n"));
        return folder;
    }

    /// <summary>Whether the installed git leaves alone what a folder link leads to.</summary>
    public bool GitLeavesLinksAlone()
    {
        var parts = Git(_temp.Path, "--version").Split(' ')[2].Split('.');
        return new Version(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture)) >= new Version(2, 54);
    }

    /// <summary>Marks <paramref name="folder"/> with a reparse point that is no link, as OneDrive marks its folders.</summary>
    public static void MarkAsSynced(string folder)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "A reparse point is a Windows mark.");
        const uint GenericWrite = 0x40000000, ShareAll = 7, OpenExisting = 3, OpenReparsePointAndFolder = 0x02200000, SetReparsePoint = 0x900A4;
        // A tag of nobody's, with the bit that lets a marked folder hold entries.
        const uint Tag = 0x10000ABC;

        using var handle = CreateFileW(folder, GenericWrite, ShareAll, 0, OpenExisting, OpenReparsePointAndFolder, 0);
        // The tag, the length of its data, its owner's id, then the data.
        var mark = new byte[28];
        BitConverter.GetBytes(Tag).CopyTo(mark, 0);
        BitConverter.GetBytes((ushort)4).CopyTo(mark, 4);
        Guid.NewGuid().ToByteArray().CopyTo(mark, 8);
        if (handle.IsInvalid || !DeviceIoControl(handle, SetReparsePoint, mark, mark.Length, 0, 0, out _, 0)) throw new Win32Exception();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, nint output, int outputSize, out int returned, nint overlapped);

    /// <summary>Sets a git setting for the repository and every worktree of it.</summary>
    public void Configure(string name, string value) => Git(Repository, "config", name, value);

    /// <summary>Marks <paramref name="file"/> in <paramref name="worktree"/> with an <c>update-index</c> flag.</summary>
    public void Mark(string worktree, string flag, string file) => Git(worktree, "update-index", flag, file);

    /// <summary>Holds the script's notes of removals open, readable but not deletable, until the result is disposed.</summary>
    public IDisposable NotesHeldOpen()
    {
        var note = Assert.Single(Directory.GetFiles(Path.Combine(Repository, ".git", "clear-gitworktrees")));
        return new FileStream(note, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    /// <summary>Denies this account deleting <paramref name="file"/> until the result is disposed.</summary>
    public static IDisposable Undeletable(string file)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The file is sealed with a Windows access rule.");
        var folder = new SealedFolder(Path.GetDirectoryName(file)!, "(DC)");
        var sealedFile = new SealedFolder(file, "(D)");
        return new Undo(() =>
        {
            sealedFile.Dispose();
            folder.Dispose();
        });
    }

    /// <summary>Holds <paramref name="file"/> open so nothing can delete it until the result is disposed.</summary>
    public static IDisposable HeldOpen(string file) => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

    /// <summary>What <c>git worktree remove</c>, run without the script, leaves of <paramref name="worktree"/>
    /// while <paramref name="held"/> is open.</summary>
    public void HalfRemoveWithGit(string worktree, string held)
    {
        using (HeldOpen(held))
        {
            Assert.NotEqual(0, TryGit(Repository, "worktree", "remove", worktree).Exit);
        }

        Assert.True(Directory.Exists(worktree));
        Assert.False(HasRecord(Path.GetFileName(worktree)));
    }

    /// <summary>Makes git refuse to remove the worktree <paramref name="name"/>, as it does for one with
    /// submodules, until the result is disposed.</summary>
    public IDisposable RefusedByGit(string name)
    {
        var modules = Path.Combine(Repository, ".git", "worktrees", name, "modules");
        Directory.CreateDirectory(Path.Combine(modules, "one"));
        return new Undo(() => Directory.Delete(modules, recursive: true));
    }

    /// <summary>A folder under the root that git does not take for a repository, with a worktree record
    /// for <paramref name="worktree"/>. Returns its folder of records.</summary>
    public string ListedElsewhere(string worktree)
    {
        var records = _temp.Combine("root", "repos", "other", ".git", "worktrees");
        var record = Directory.CreateDirectory(Path.Combine(records, "one"));
        File.WriteAllText(Path.Combine(record.FullName, "gitdir"), worktree.Replace('\\', '/') + "/.git\n");
        return records;
    }

    /// <summary>Denies this account listing <paramref name="folder"/> until the result is disposed, so the
    /// folder can be deleted again.</summary>
    public static IDisposable Unreadable(string folder)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The folder is sealed with a Windows access rule.");
        return new SealedFolder(folder, "(RD)");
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

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    private sealed class SealedFolder : IDisposable
    {
        private readonly string _folder;
        private readonly string _account;

        public SealedFolder(string folder, string rights)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();

            using var identity = WindowsIdentity.GetCurrent();
            _account = $"*{identity.User!.Value}";
            _folder = folder;
            Icacls("/deny", $"{_account}:{rights}");
        }

        public void Dispose()
        {
            // Gone when the script removed it after all, which the test's own assertion then says.
            if (Path.Exists(_folder)) Icacls("/remove:d", _account);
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
        var (exit, output, error) = TryGit(directory, arguments);
        Assert.True(exit == 0, $"git {string.Join(' ', arguments)} failed: {error}");
        return output;
    }

    private (int Exit, string Output, string Error) TryGit(string directory, params string[] arguments)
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

        return (process.ExitCode, output, error.Result);
    }
}
