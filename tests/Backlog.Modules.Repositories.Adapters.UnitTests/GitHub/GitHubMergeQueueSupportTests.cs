using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Adapters.GitHub;

namespace Backlog.Modules.Repositories.Adapters.UnitTests.GitHub;

/// <summary>
/// Repositories' merge queue support over GitHub (local ADR 0081 §7): a target branch's checks in
/// the four answers the queue acts on, an outage that turns nothing red, and a revert opened or
/// refused in words a person reads.
/// </summary>
public sealed class GitHubMergeQueueSupportTests
{
    private static readonly GitHubRepositoryRef Example = new("example", "JSdotNet", "Example");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("SUCCESS", BranchCheckState.Passing)]
    [InlineData("FAILURE", BranchCheckState.Failing)]
    [InlineData("ERROR", BranchCheckState.Failing)]
    [InlineData("PENDING", BranchCheckState.Pending)]
    [InlineData("EXPECTED", BranchCheckState.Pending)]
    [InlineData(null, BranchCheckState.Unknown)]
    public void A_rollup_state_maps_onto_the_queues_four_answers(string? state, BranchCheckState expected)
    {
        Assert.Equal(expected, GitHubBranchChecks.StateOf(state));
    }

    [Fact]
    public async Task A_branch_GitHub_cannot_read_or_an_unregistered_repository_is_unknown()
    {
        var client = new FakeClient { Fails = new GitHubException("rate limited") };

        var outage = await new GitHubBranchChecks(_ => Example, client).ReadAsync("JSdotNet/Example", "main", Cancellation);
        var unregistered = await new GitHubBranchChecks(_ => null, client).ReadAsync("JSdotNet/Other", "main", Cancellation);

        Assert.Equal(BranchCheckState.Unknown, outage.State);
        Assert.Equal(BranchCheckState.Unknown, unregistered.State);
    }

    [Fact]
    public async Task A_revert_answers_the_pull_request_opened_or_GitHubs_refusal()
    {
        var client = new FakeClient();
        var reverts = new GitHubPullRequestReverts(_ => Example, client);

        var opened = await reverts.OpenRevertAsync(new PullRequestReference("JSdotNet/Example", 41), Cancellation);
        client.Fails = new GitHubException("The revert conflicts.");
        var refused = await reverts.OpenRevertAsync(new PullRequestReference("JSdotNet/Example", 41), Cancellation);

        Assert.Equal(new PullRequestReference("JSdotNet/Example", 900), opened is Ok<PullRequestReference> ok ? ok.Value : null);
        Assert.Equal(41, client.Reverted);
        Assert.Equal("The revert conflicts.", refused switch
        {
            Error error => error.Message,
            Failure { Error: var error } => error.Message,
            _ => null,
        });
    }

    private sealed class FakeClient : IGitHubMergeQueueClient
    {
        public Exception? Fails { get; set; }

        public int? Reverted { get; private set; }

        public Task<GitHubBranchCheckRollup> ReadBranchChecksAsync(GitHubRepositoryRef repository, string branch, CancellationToken cancellationToken = default) =>
            Fails is { } failure ? Task.FromException<GitHubBranchCheckRollup>(failure) : Task.FromResult(new GitHubBranchCheckRollup("abc1234", "SUCCESS"));

        public Task<GitHubOpenedRevert> RevertPullRequestAsync(GitHubRepositoryRef repository, int number, string body, CancellationToken cancellationToken = default)
        {
            if (Fails is { } failure) return Task.FromException<GitHubOpenedRevert>(failure);
            Reverted = number;
            return Task.FromResult(new GitHubOpenedRevert(900, "https://github.com/JSdotNet/Example/pull/900"));
        }
    }
}
