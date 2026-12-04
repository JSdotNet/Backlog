using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Factory.Adapters.Repositories;

/// <summary>
/// The pull request facts the ship flow watches, through Repositories' one contract (local ADR
/// 0042): its state, head, checks and whether it is behind or in conflict from
/// <see cref="IPullRequests"/>' cache, and trusted review activity from
/// <see cref="IPullRequestReviewActivity"/>. A read that fails answers nothing, so an outage
/// raises no event.
/// </summary>
public sealed class RepositoryShipPullRequests(IPullRequests pullRequests, IPullRequestReviewActivity activity) : IShipPullRequests
{
    /// <summary>How old an answer the watch takes: it looks every few minutes, and a younger
    /// answer the panes already read costs GitHub nothing.</summary>
    private static readonly PullRequestReadOptions ReadOptions = new(TimeSpan.FromMinutes(2));

    /// <inheritdoc />
    public async Task<ShipPullRequest?> ReadAsync(string repository, int number, CancellationToken cancellationToken = default)
    {
        var listing = await pullRequests.ReadAsync([new PullRequestReference(repository, number)], ReadOptions, cancellationToken).ConfigureAwait(false);

        if (listing.PullRequests.FirstOrDefault(pull => pull.Reference.Names(repository, number)) is not { } pull) return null;

        // A status that was not read — a settled fact, a fallback read — says nothing about
        // checks or the branch; only its state counts.
        var read = pull.StatusRead;

        return new ShipPullRequest(
            pull.Url,
            pull.IsOpen,
            pull.State == PullRequestState.Merged,
            pull.Handle?.HeadSha,
            read && pull.Checks == PullRequestCheckState.Failing,
            read && pull.Checks == PullRequestCheckState.Passing,
            read && pull.IsBehind,
            read && pull.HasConflicts);
    }

    /// <inheritdoc />
    public Task<DateTimeOffset?> LatestTrustedCommentAsync(string repository, int number, DateTimeOffset after, CancellationToken cancellationToken = default) =>
        activity.LatestTrustedAsync(new PullRequestReference(repository, number), after, cancellationToken);
}
