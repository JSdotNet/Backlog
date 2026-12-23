using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Pull requests by number, in any state, through the one cache (local ADR 0102 §10).</summary>
public static class ReadPullRequests
{
    /// <summary>The pull requests these references name, in any state, no older than
    /// <paramref name="MaxAge"/> where they are not settled.</summary>
    public sealed record Query(IReadOnlyCollection<PullRequestReference> PullRequests, TimeSpan MaxAge);

    /// <summary>Reads pull requests by number through <see cref="IPullRequestReads"/>.</summary>
    internal sealed class Handler(IPullRequestReads reads) : IQueryHandler<Query, PullRequestListing>
    {
        public Task<PullRequestListing> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            return reads.ReadAsync(query.PullRequests, query.MaxAge, cancellationToken);
        }
    }
}
