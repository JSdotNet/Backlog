using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>The recently merged pull requests, through the one cache (local ADR 0102 §10).</summary>
public static class ListMergedPullRequests
{
    /// <summary>The recently merged pull requests of these repositories, by
    /// <c>owner/name</c>, or of every active one when null, no older than
    /// <paramref name="MaxAge"/>.</summary>
    public sealed record Query(IReadOnlyCollection<string>? Repositories, TimeSpan MaxAge);

    /// <summary>Lists the recently merged pull requests through <see cref="IPullRequestReads"/>.</summary>
    internal sealed class Handler(IPullRequestReads reads, IRegisteredRepositories registry)
        : IQueryHandler<Query, MergedPullRequestListing>
    {
        public Task<MergedPullRequestListing> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            return reads.ListMergedAsync(query.Repositories ?? registry.Active, query.MaxAge, cancellationToken);
        }
    }
}
