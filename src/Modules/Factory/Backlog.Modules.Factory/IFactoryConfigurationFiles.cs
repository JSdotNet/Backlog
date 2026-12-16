using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory;

/// <summary>A repository's <c>.devbook/factory.json</c> as one source answered it.</summary>
/// <param name="Source">Where it was read from; <see cref="FactoryConfigurationSource.None"/>
/// when the source answered that the file is not there.</param>
/// <param name="Text">The file's text, or null when it is absent or unread.</param>
/// <param name="Commit">The commit it was read at, or null when unknown.</param>
/// <param name="Branch">The branch that commit is on, or null when unknown.</param>
public sealed record FactoryFileRead(FactoryConfigurationSource Source, string? Text, string? Commit, string? Branch)
{
    /// <summary>Nothing answered.</summary>
    public static FactoryFileRead Unreadable { get; } = new(FactoryConfigurationSource.Unreadable, null, null, null);
}

/// <summary>
/// Reads a repository's committed <c>.devbook/factory.json</c> (local ADR 0081 as amended):
/// from its clone on this machine first, then from its default branch on GitHub. Never throws
/// for a source that cannot answer: the read says
/// <see cref="FactoryConfigurationSource.Unreadable"/>.
/// </summary>
public interface IFactoryConfigurationFiles
{
    /// <summary>The repository's file as the first source that answered read it.</summary>
    Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default);
}

/// <summary>The files source of a host with nothing to read a repository from.</summary>
public sealed class UnreadableFactoryConfigurationFiles : IFactoryConfigurationFiles
{
    /// <inheritdoc />
    public Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
        Task.FromResult(FactoryFileRead.Unreadable);
}
