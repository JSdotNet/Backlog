using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;

namespace Backlog.Modules.Repositories.Services;

/// <summary>The review activity of a host that composes no GitHub: nobody ever said
/// anything, so no review comment raises a ship event.</summary>
internal sealed class NoPullRequestReviewActivity : IPullRequestReviewActivity
{
    public Task<DateTimeOffset?> LatestTrustedAsync(PullRequestReference pullRequest, DateTimeOffset after, CancellationToken cancellationToken = default) =>
        Task.FromResult<DateTimeOffset?>(null);
}
