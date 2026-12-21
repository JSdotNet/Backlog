namespace Backlog.Modules.Repositories;

/// <summary>
/// The read port <see cref="ListRepositories"/> reads through (local ADR 0085 §6): the repository
/// registry, as rows of the fields an agent may see. Answered over the GitHub settings store by
/// <c>GitHub/GitHubRepositoryReads</c>, and with no repository by the module's fallback in a host
/// without GitHub.
/// </summary>
internal interface IRepositoryReads
{
    /// <summary>Every configured repository, in the registry's order: these four fields and
    /// nothing else, so a token or an account never leaves the store.</summary>
    IReadOnlyList<ListRepositories.Repository> ListRepositories();
}
