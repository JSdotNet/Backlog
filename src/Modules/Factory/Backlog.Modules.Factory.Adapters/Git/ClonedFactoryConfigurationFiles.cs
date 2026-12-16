using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Git;

/// <summary>
/// Reads a repository's <c>.devbook/factory.json</c> from its clone on this machine (local ADR
/// 0081 as amended): the blob at the clone's <c>HEAD</c> commit, never the working tree, so what
/// the map shows is always a commit — and the branch checked out there. A clone without the file
/// answers <see cref="FactoryConfigurationSource.None"/> at its commit; no clone, or one git
/// cannot read, answers <see cref="FactoryConfigurationSource.Unreadable"/>, so the next source
/// is asked.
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

        // ls-tree tells an absent file (no line, exit 0) from a tree git cannot read; show alone
        // fails the same way for both.
        var listed = await _git(["-C", clone, "ls-tree", "--name-only", "HEAD", "--", FactoryConfigurationFile.Path], cancellationToken).ConfigureAwait(false);
        if (listed.ExitCode != 0) return FactoryFileRead.Unreadable;
        if (string.IsNullOrWhiteSpace(listed.Output)) return new FactoryFileRead(FactoryConfigurationSource.None, null, commit, branch);

        var shown = await _git(["-C", clone, "show", $"{commit}:{FactoryConfigurationFile.Path}"], cancellationToken).ConfigureAwait(false);
        return shown.ExitCode == 0
            ? new FactoryFileRead(FactoryConfigurationSource.Clone, shown.Output, commit, branch)
            : FactoryFileRead.Unreadable;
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

        var listed = await _git(["-C", clone, "ls-tree", "--name-only", resolved, "--", FactoryConfigurationFile.Path], cancellationToken).ConfigureAwait(false);
        if (listed.ExitCode != 0) return FactoryFileRead.Unreadable;
        if (string.IsNullOrWhiteSpace(listed.Output)) return new FactoryFileRead(FactoryConfigurationSource.None, null, resolved, null);

        var shown = await _git(["-C", clone, "show", $"{resolved}:{FactoryConfigurationFile.Path}"], cancellationToken).ConfigureAwait(false);
        return shown.ExitCode == 0
            ? new FactoryFileRead(FactoryConfigurationSource.Clone, shown.Output, resolved, null)
            : FactoryFileRead.Unreadable;
    }
}
