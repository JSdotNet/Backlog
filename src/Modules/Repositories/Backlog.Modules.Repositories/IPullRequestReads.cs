using Backlog.Modules.Repositories.Contracts.DataTransferObjects;

namespace Backlog.Modules.Repositories;

/// <summary>
/// The read port the pull-request queries read through (local ADR 0085 §6): the one cache every
/// reader shares, <c>Services/PullRequestCache</c>, on the freshness terms of local ADR 0102 §10.
/// Repositories keeps no aggregate of a pull request — GitHub holds it — so a read answers the
/// statuses the cache keeps or reads, and builds nothing to project from.
/// </summary>
internal interface IPullRequestReads
{
    /// <summary>The pull requests <paramref name="pullRequests"/> name, in the order asked:
    /// from what is kept where it is no older than <paramref name="maxAge"/>, from the source for
    /// the rest.</summary>
    Task<PullRequestListing> ReadAsync(IReadOnlyCollection<PullRequestReference> pullRequests, TimeSpan maxAge, CancellationToken cancellationToken);

    /// <summary>The open and draft pull requests of <paramref name="repositories"/>, newest
    /// update first.</summary>
    Task<PullRequestListing> ListOpenAsync(IReadOnlyCollection<string> repositories, TimeSpan maxAge, CancellationToken cancellationToken);

    /// <summary>The recently merged pull requests of <paramref name="repositories"/>, newest
    /// merge first.</summary>
    Task<MergedPullRequestListing> ListMergedAsync(IReadOnlyCollection<string> repositories, TimeSpan maxAge, CancellationToken cancellationToken);

    /// <summary>What is kept for <paramref name="pullRequests"/>, however old, reading
    /// nothing.</summary>
    PullRequestListing Kept(IReadOnlyCollection<PullRequestReference> pullRequests);
}
