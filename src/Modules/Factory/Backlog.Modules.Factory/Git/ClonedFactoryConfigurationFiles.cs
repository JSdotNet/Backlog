using System.Globalization;
using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.Git;

/// <summary>
/// Reads a repository's <c>.devbook/factory.json</c> from its clone on this machine (local ADR
/// 0094 §22): the blob at the clone's <c>HEAD</c> commit, never the working tree, so what
/// the map shows is always a commit — and the branch checked out there. A clone without the file
/// answers <see cref="FactoryConfigurationSource.None"/> at its commit; no clone, or one git
/// cannot read, answers <see cref="FactoryConfigurationSource.Unreadable"/>, so the next source
/// is asked. <c>.devbook/config.json</c> comes from the same commit, and a failure to read it or to
/// count the distance never fails the read. Nothing is fetched.
/// </summary>
/// <param name="cloneDirectory">The clone's folder for a registry alias, or null for none.</param>
/// <param name="git">Runs git with the given arguments; a test passes its own.</param>
public sealed class ClonedFactoryConfigurationFiles(
    Func<string, string?> cloneDirectory,
    Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>>? git = null) : IFactoryConfigurationFiles
{
    private readonly Func<string, string?> _cloneDirectory = cloneDirectory ?? throw new ArgumentNullException(nameof(cloneDirectory));
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<GitOutput>> _git = git ?? GitRunWorkspace.RunGitAsync;

    /// <inheritdoc />
    public async Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (_cloneDirectory(repositoryAlias) is not { Length: > 0 } clone || !Directory.Exists(clone)) return FactoryFileRead.Unreadable;

        var head = await _git(["-C", clone, "rev-parse", "--verify", "--quiet", "HEAD^{commit}"], cancellationToken).ConfigureAwait(false);
        var commit = head.Output.Trim();
        if (head.ExitCode != 0 || commit.Length == 0) return FactoryFileRead.Unreadable;

        var checkedOut = await _git(["-C", clone, "symbolic-ref", "--quiet", "--short", "HEAD"], cancellationToken).ConfigureAwait(false);
        var branch = checkedOut.ExitCode == 0 && checkedOut.Output.Trim() is { Length: > 0 } name ? name : null;

        var file = await ReadFileAsync(clone, commit, FactoryConfigurationFile.Path, cancellationToken).ConfigureAwait(false);
        if (file.Unreadable) return FactoryFileRead.Unreadable;

        var stackConfig = await ReadFileAsync(clone, commit, FactoryConfigurationFile.StackConfigPath, cancellationToken).ConfigureAwait(false);
        var behind = await ReadDistanceAsync(clone, commit, cancellationToken).ConfigureAwait(false);
        return new FactoryFileRead(SourceOf(file.Text), file.Text, commit, branch, stackConfig.Text, stackConfig.Unreadable, behind);
    }

    /// <summary>The file at <paramref name="path"/> in <paramref name="commit"/>: null text, not
    /// unreadable, when the commit holds none.</summary>
    private async Task<(string? Text, bool Unreadable)> ReadFileAsync(string clone, string commit, string path, CancellationToken cancellationToken)
    {
        // ls-tree tells an absent file (no line, exit 0) from a tree git cannot read; show alone
        // fails the same way for both.
        var listed = await _git(["-C", clone, "ls-tree", "--name-only", commit, "--", path], cancellationToken).ConfigureAwait(false);
        if (listed.ExitCode != 0) return (null, true);
        if (string.IsNullOrWhiteSpace(listed.Output)) return (null, false);

        var shown = await _git(["-C", clone, "show", $"{commit}:{path}"], cancellationToken).ConfigureAwait(false);
        return shown.ExitCode == 0 ? (shown.Output, false) : (null, true);
    }

    private static FactoryConfigurationSource SourceOf(string? text) =>
        text is null ? FactoryConfigurationSource.None : FactoryConfigurationSource.Clone;

    /// <summary>The commits the default branch has, as last fetched, and <paramref name="commit"/>
    /// does not; null when the clone names no default branch or git gives no count.</summary>
    private async Task<FactoryCloneDistance?> ReadDistanceAsync(string clone, string commit, CancellationToken cancellationToken)
    {
        var head = await _git(["-C", clone, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD"], cancellationToken).ConfigureAwait(false);
        var tracked = head.Output.Trim();
        if (head.ExitCode != 0 || GitRunWorkspace.WithoutRemote(tracked) is not { } branch) return null;

        var counted = await _git(["-C", clone, "rev-list", "--count", $"{commit}..{tracked}"], cancellationToken).ConfigureAwait(false);
        return counted.ExitCode == 0 && int.TryParse(counted.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var commits)
            ? new FactoryCloneDistance(commits, branch)
            : null;
    }

    /// <inheritdoc />
    /// <remarks>A commit the clone's object store does not hold — not fetched yet, or no object
    /// id at all — reads <see cref="FactoryConfigurationSource.Unreadable"/>; the read names no
    /// branch, as a commit may be on several.</remarks>
    public async Task<FactoryFileRead> ReadAtCommitAsync(string repositoryAlias, string commit, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (!FactoryCommits.IsObjectId(commit)) return FactoryFileRead.Unreadable;
        if (_cloneDirectory(repositoryAlias) is not { Length: > 0 } clone || !Directory.Exists(clone)) return FactoryFileRead.Unreadable;

        var known = await _git(["-C", clone, "rev-parse", "--verify", "--quiet", $"{commit}^{{commit}}"], cancellationToken).ConfigureAwait(false);
        var resolved = known.Output.Trim();
        if (known.ExitCode != 0 || resolved.Length == 0) return FactoryFileRead.Unreadable;

        var file = await ReadFileAsync(clone, resolved, FactoryConfigurationFile.Path, cancellationToken).ConfigureAwait(false);
        return file.Unreadable
            ? FactoryFileRead.Unreadable
            : new FactoryFileRead(SourceOf(file.Text), file.Text, resolved, null);
    }
}
