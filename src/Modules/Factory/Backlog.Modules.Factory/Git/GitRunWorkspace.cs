using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.Git;

/// <summary>What one git call printed, and how it ended.</summary>
/// <param name="ExitCode">git's exit code; non-zero for a failure or a git that could not start.</param>
/// <param name="Output">What it printed on standard output.</param>
public sealed record GitOutput(int ExitCode, string Output);

/// <summary>
/// What the Factory reads from a run's worktree (local ADR 0094 §22 and §24), through git and the
/// file system: the target branch — the checked-out branch's <c>gh-merge-base</c>, else its
/// upstream, the branch Update Base brought the work level with — the repository's default branch, the paths the change touches,
/// and the committed ceiling in <c>.devbook/config.json</c>. Every read that fails answers
/// unknown, which makes a gate apply.
/// </summary>
/// <param name="git">Runs git with the given arguments; a test passes its own.</param>
public sealed class GitRunWorkspace(Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>>? git = null) : IRunWorkspace
{
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>> _git = git ?? RunGitAsync;

    /// <inheritdoc />
    public async Task<RunBranches> ReadBranchesAsync(string worktree, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(worktree)) return RunBranches.Unknown;

        var branch = await _git(["-C", worktree, "symbolic-ref", "--quiet", "--short", "HEAD"], cancellationToken).ConfigureAwait(false);
        var current = branch.ExitCode == 0 ? Empty(branch.Output.Trim()) : null;

        var target = current is null ? null : await MergeBaseAsync(worktree, current, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            var upstream = await _git(["-C", worktree, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}"], cancellationToken).ConfigureAwait(false);
            target = upstream.ExitCode == 0 ? WithoutRemote(upstream.Output.Trim()) : null;
        }

        var head = await _git(["-C", worktree, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD"], cancellationToken).ConfigureAwait(false);

        // A branch pushed to its own name tracks itself, which says nothing about where it merges.
        if (target is not null && string.Equals(target, current, StringComparison.Ordinal)) target = null;

        var defaultBranch = head.ExitCode == 0 ? WithoutRemote(head.Output.Trim()) : null;

        return new RunBranches(Empty(target), Empty(defaultBranch));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>?> ReadChangedPathsAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default)
    {
        if (targetBranch is null || !Directory.Exists(worktree)) return null;

        // -z everywhere: paths come back raw, never quoted or octal-escaped.
        var committed = await _git(["-C", worktree, "diff", "--name-status", "-z", "-M", $"origin/{targetBranch}...HEAD"], cancellationToken).ConfigureAwait(false);
        if (committed.ExitCode != 0)
        {
            committed = await _git(["-C", worktree, "diff", "--name-status", "-z", "-M", $"{targetBranch}...HEAD"], cancellationToken).ConfigureAwait(false);
        }

        var working = await _git(["-C", worktree, "status", "--porcelain=v1", "-z", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);

        if (committed.ExitCode != 0 || working.ExitCode != 0) return null;

        var paths = new SortedSet<string>(StringComparer.Ordinal);

        // name-status -z: "M\0path\0", or "R100\0old\0new\0" — both names of a rename count.
        var diff = Fields(committed.Output);
        for (var i = 0; i < diff.Length; i++)
        {
            var renamed = diff[i].Length > 0 && diff[i][0] is 'R' or 'C';
            if (++i < diff.Length) Add(paths, diff[i]);
            if (renamed && ++i < diff.Length) Add(paths, diff[i]);
        }

        // porcelain v1 -z: "XY path\0", or "XY new\0old\0" for a rename or copy.
        var status = Fields(working.Output);
        for (var i = 0; i < status.Length; i++)
        {
            var entry = status[i];
            if (entry.Length < 4) continue;

            Add(paths, entry[3..]);
            if ((entry[0] is 'R' or 'C' || entry[1] is 'R' or 'C') && ++i < status.Length) Add(paths, status[i]);
        }

        return [.. paths];
    }

    /// <inheritdoc />
    public async Task<ChangeSize?> ReadChangeSizeAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default)
    {
        if (targetBranch is null || !Directory.Exists(worktree)) return null;

        Task<GitOutput> DiffAsync(string form) =>
            _git(["-C", worktree, "diff", form, "-z", "--no-renames", "--no-textconv", "--no-relative", "--ignore-submodules=none", $"origin/{targetBranch}...HEAD"], cancellationToken);

        var working = await _git(["-C", worktree, "status", "--porcelain=v1", "-z", "--untracked-files=all", "--ignore-submodules=none"], cancellationToken).ConfigureAwait(false);
        if (working.ExitCode != 0 || working.Output.Length > 0) return null;

        var raw = await DiffAsync("--raw").ConfigureAwait(false);
        var diff = await DiffAsync("--numstat").ConfigureAwait(false);
        var head = await _git(["-C", worktree, "rev-parse", "HEAD"], cancellationToken).ConfigureAwait(false);
        if (raw.ExitCode != 0 || diff.ExitCode != 0 || head.ExitCode != 0) return null;

        // raw -z: ":oldmode newmode oldsha newsha M\0path\0".
        if (Fields(raw.Output).Where(field => field[0] == ':').Any(field => !IsPlainFile(field[1..].Split(' ')))) return null;

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        var lines = 0;

        // numstat -z: "added\tremoved\tpath\0", with "-" for both counts of a binary file.
        foreach (var row in Fields(diff.Output))
        {
            var parts = row.Split('\t', 3);
            if (parts.Length != 3 || !int.TryParse(parts[0], out var added) || !int.TryParse(parts[1], out var removed)) return null;

            Add(paths, parts[2]);
            lines += added + removed;
        }

        return new ChangeSize(paths, lines, head.Output.Trim());
    }

    /// <summary>Whether a raw diff entry is an ordinary file that keeps its mode, or comes or goes.</summary>
    private static bool IsPlainFile(string[] entry) =>
        entry.Length >= 2
        && entry[0] is NoFile or "100644" or "100755"
        && entry[1] is NoFile or "100644" or "100755"
        && (entry[0] == entry[1] || entry[0] == NoFile || entry[1] == NoFile);

    private const string NoFile = "000000";

    /// <inheritdoc />
    public async Task<string?> ReadStackConfigAsync(string worktree, CancellationToken cancellationToken = default)
    {
        try
        {
            var path = Path.Combine(worktree, AutonomyLevels.ConfigPath);
            return File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    /// <remarks><c>git show &lt;commit&gt;:&lt;path&gt;</c>; a commit that is not an object id in hex
    /// is never passed to git and reads null.</remarks>
    public async Task<string?> ReadFileAtCommitAsync(string worktree, string commit, string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!FactoryCommits.IsObjectId(commit) || !Directory.Exists(worktree)) return null;

        var shown = await _git(["-C", worktree, "show", $"{commit}:{path}"], cancellationToken).ConfigureAwait(false);
        return shown.ExitCode == 0 ? shown.Output : null;
    }

    /// <summary>The repository <paramref name="worktree"/>'s <c>origin</c> remote points at, as
    /// <c>owner/name</c> — from an https, ssh or scp-like address, with or without
    /// <c>.git</c> — or null when it has no origin or the address does not read.</summary>
    public async Task<string?> ReadOriginRepositoryAsync(string worktree, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(worktree) || !Directory.Exists(worktree)) return null;

        var remote = await _git(["-C", worktree, "remote", "get-url", "origin"], cancellationToken).ConfigureAwait(false);
        return remote.ExitCode == 0 ? OwnerAndName(remote.Output.Trim()) : null;
    }

    /// <summary>The last two segments of a remote address, as <c>owner/name</c>, or null.</summary>
    internal static string? OwnerAndName(string address)
    {
        var path = address.Trim().TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path[..^4];

        var segments = path.Split(['/', ':'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3) return null;

        var owner = segments[^2];
        var name = segments[^1];
        return owner.Contains('@', StringComparison.Ordinal) || name.Length == 0 ? null : $"{owner}/{name}";
    }

    /// <summary>The branch <paramref name="worktree"/> has checked out — the head a run's pull
    /// request is opened from — or null when detached or unreadable.</summary>
    public async Task<string?> ReadHeadBranchAsync(string worktree, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(worktree)) return null;

        var branch = await _git(["-C", worktree, "symbolic-ref", "--quiet", "--short", "HEAD"], cancellationToken).ConfigureAwait(false);
        return branch.ExitCode == 0 ? Empty(branch.Output.Trim()) : null;
    }

    /// <summary>The branch <paramref name="branch"/>'s <c>gh-merge-base</c> config — the base its
    /// starter cut it for and <c>gh pr create</c> opens its pull request against — or null where
    /// none is set.</summary>
    private async Task<string?> MergeBaseAsync(string worktree, string branch, CancellationToken cancellationToken)
    {
        var configured = await _git(["-C", worktree, "config", "--get", $"branch.{branch}.gh-merge-base"], cancellationToken).ConfigureAwait(false);
        return configured.ExitCode == 0 ? Empty(configured.Output.Trim()) : null;
    }

    private static void Add(SortedSet<string> paths, string path)
    {
        var trimmed = path.Replace('\\', '/');
        if (trimmed.Length > 0) paths.Add(trimmed);
    }

    private static string[] Fields(string output) => output.Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <summary><c>origin/plan/x</c> reads <c>plan/x</c>: the first segment is the remote.</summary>
    internal static string? WithoutRemote(string reference)
    {
        var slash = reference.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && slash < reference.Length - 1 ? reference[(slash + 1)..] : null;
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Runs git with <paramref name="arguments"/>: what every git read in this project
    /// runs unless a test passes its own. A git that cannot start answers exit code 1.</summary>
    internal static async Task<GitOutput> RunGitAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("git could not be started.");

            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);

            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // A cancelled call leaves no git behind.
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception kill) when (kill is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // It exited on its own meanwhile.
                }

                throw;
            }

            _ = await error.ConfigureAwait(false);
            return new GitOutput(process.ExitCode, await output.ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return new GitOutput(1, string.Empty);
        }
    }
}
