using Backlog.Modules.Factory.Adapters.Repositories;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Tests;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Repositories;

/// <summary>
/// The open pull requests limit's count (local ADR 0094 §27): the open and draft pull requests
/// Repositories lists for the repository, as the Factory map's figure counts them; a listing
/// that failed or threw is no count.
/// </summary>
public sealed class RepositoryOpenPullRequestCountTests
{
    private const string Repository = "JSdotNet/Example";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static PullRequestStatus Pull(string repository, int number, PullRequestState state = PullRequestState.Open) =>
        new(repository, number, $"https://github.com/{repository}/pull/{number}", "Title", state, "branch", "main", "jsdotnet", true, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Open_and_draft_pull_requests_of_the_repository_count()
    {
        var pulls = new InMemoryPullRequests().Holds(
            Pull(Repository, 1),
            Pull(Repository, 2, PullRequestState.Draft),
            Pull(Repository, 3, PullRequestState.Merged),
            Pull("JSdotNet/Other", 4));

        Assert.Equal(2, await new RepositoryOpenPullRequestCount(pulls).CountAsync(Repository, Cancellation));
    }

    [Fact]
    public async Task A_listing_that_failed_or_threw_is_no_count()
    {
        var refused = new InMemoryPullRequests().Holds(Pull(Repository, 1)).Refuses(Repository, "Bad credentials.");
        var throwing = new InMemoryPullRequests { Throws = new HttpRequestException("Offline.") };

        Assert.Null(await new RepositoryOpenPullRequestCount(refused).CountAsync(Repository, Cancellation));
        Assert.Null(await new RepositoryOpenPullRequestCount(throwing).CountAsync(Repository, Cancellation));
    }
}
