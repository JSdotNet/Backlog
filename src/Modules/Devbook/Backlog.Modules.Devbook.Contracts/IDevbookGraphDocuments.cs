namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// The reference graph a repository commits as <c>_meta/graph.json</c>: what the atlas
/// draws from when there is no devbook database.
/// </summary>
/// <remarks>Rule: local ADR 0089 §8.</remarks>
public interface IDevbookGraphDocuments
{
    /// <summary>
    /// The graph of one devbook folder, or of the whole repository. Reads what is on disk;
    /// a branch's graph is fetched first through <see cref="IDevbookFolderSource.PrepareContentAsync"/>.
    /// A graph that is there and cannot be read throws the <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    /// <param name="folderKey">The devbook folder key; null for the whole repository.</param>
    /// <param name="repositoryAlias">The repository, as <see cref="IDevbookFolderSource.Resolve"/> takes it.</param>
    DevbookGraphDocument Read(string? folderKey, string? repositoryAlias);
}

/// <summary>One scope's committed graph, or its absence.</summary>
/// <param name="ScopeAvailable">Whether the repository has the scope at all.</param>
/// <param name="Json">The graph's text; null when none is committed.</param>
public sealed record DevbookGraphDocument(bool ScopeAvailable, string? Json);
