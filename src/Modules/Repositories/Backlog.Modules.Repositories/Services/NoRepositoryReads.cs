namespace Backlog.Modules.Repositories.Services;

/// <summary>The fallback <see cref="IRepositoryReads"/> for a host without GitHub: no repository is
/// configured, so there is none to list.</summary>
internal sealed class NoRepositoryReads : IRepositoryReads
{
    public IReadOnlyList<ListRepositories.Repository> ListRepositories() => [];
}
