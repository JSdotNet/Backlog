using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory;

/// <summary>A repository's <c>.devbook/factory.json</c> as one source answered it.</summary>
/// <param name="Source">Where it was read from; <see cref="FactoryConfigurationSource.None"/>
/// when the source answered that the file is not there.</param>
/// <param name="Text">The file's text, or null when it is absent or unread.</param>
/// <param name="Commit">The commit it was read at, or null when unknown.</param>
/// <param name="Branch">The branch that commit is on, or null when unknown.</param>
/// <param name="StackConfig">The text of <c>.devbook/config.json</c> at the same commit, or null
/// when it is absent or unread. <see cref="IFactoryConfigurationFiles.ReadAtCommitAsync"/> never
/// reads it.</param>
/// <param name="StackConfigUnreadable">Whether the source could not say what
/// <c>.devbook/config.json</c> holds; false for an absent one.</param>
/// <param name="Behind">How far the clone is behind its default branch, or null when unknown.</param>
public sealed record FactoryFileRead(
    FactoryConfigurationSource Source,
    string? Text,
    string? Commit,
    string? Branch,
    string? StackConfig = null,
    bool StackConfigUnreadable = false,
    FactoryCloneDistance? Behind = null)
{
    /// <summary>Nothing answered.</summary>
    public static FactoryFileRead Unreadable { get; } = new(FactoryConfigurationSource.Unreadable, null, null, null);
}

/// <summary>
/// Reads a repository's committed <c>.devbook/factory.json</c>, and <c>.devbook/config.json</c>
/// at the same commit (local ADR 0094 §22):
/// from its clone on this machine first, then from its default branch on GitHub. Never throws
/// for a source that cannot answer: the read says
/// <see cref="FactoryConfigurationSource.Unreadable"/>.
/// </summary>
public interface IFactoryConfigurationFiles
{
    /// <summary>The repository's file as the first source that answered read it.</summary>
    Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default);

    /// <summary>
    /// The repository's file at <paramref name="commit"/>, the version a run pins: read from the
    /// clone's object store, which every worktree of it shares.
    /// <see cref="FactoryConfigurationSource.None"/> when that commit holds no file;
    /// <see cref="FactoryConfigurationSource.Unreadable"/> when no source knows the commit.
    /// </summary>
    Task<FactoryFileRead> ReadAtCommitAsync(string repositoryAlias, string commit, CancellationToken cancellationToken = default);
}

/// <summary>The files source of a host with nothing to read a repository from.</summary>
public sealed class UnreadableFactoryConfigurationFiles : IFactoryConfigurationFiles
{
    /// <inheritdoc />
    public Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult(FactoryFileRead.Unreadable);

    /// <inheritdoc />
    public Task<FactoryFileRead> ReadAtCommitAsync(string repositoryAlias, string commit, CancellationToken cancellationToken = default) =>
        Task.FromResult(FactoryFileRead.Unreadable);
}

/// <summary>A commit as git is asked for it: an object id in hex, never a ref or an option.</summary>
public static class FactoryCommits
{
    /// <summary>Whether <paramref name="commit"/> is 4 to 64 hex digits — what a run pins and
    /// the only thing a file is read at, so nothing else reaches git as an argument.</summary>
    public static bool IsObjectId(string? commit) =>
        commit is { Length: >= 4 and <= 64 } && commit.All(char.IsAsciiHexDigit);
}
