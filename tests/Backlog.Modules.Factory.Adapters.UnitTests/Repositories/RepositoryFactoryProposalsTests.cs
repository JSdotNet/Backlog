using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.Repositories;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Tests;

namespace Backlog.Modules.Factory.Adapters.UnitTests.Repositories;

/// <summary>
/// The Factory's configuration proposals through Repository Management (local ADRs 0042 and 0081
/// as amended): the alias becomes its <c>owner/name</c>, the file is
/// <c>.devbook/factory.json</c> on the proposal's branch, a later edit is a commit on the pending
/// pull request's branch, and the pending pull request's state is read through
/// <see cref="Backlog.Modules.Repositories.Abstractions.Services.IPullRequests"/> — unknown, never
/// thrown, when it cannot be.
/// </summary>
public sealed class RepositoryFactoryProposalsTests
{
    private const string Alias = "backlog";
    private const string Repository = "JSdotNet/Backlog";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly InMemoryPullRequestProposals _proposals = new(firstNumber: 42);
    private readonly InMemoryPullRequests _pulls = new();

    private RepositoryFactoryProposals Proposals() =>
        new(_proposals, _pulls, alias => string.Equals(alias, Alias, StringComparison.OrdinalIgnoreCase) ? Repository : null);

    private static FactoryPendingPullRequest Pending(int number = 42) =>
        new(Repository, number, $"https://github.com/{Repository}/pull/{number}", "factory/backlog", DateTimeOffset.UnixEpoch, "{}");

    private static PullRequestStatus Pull(int number, PullRequestState state) =>
        new(Repository, number, $"https://github.com/{Repository}/pull/{number}", "Title", state, "factory/backlog", "main", "jsdotnet", true, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Opening_writes_the_factory_file_on_the_branch_of_the_repository_the_alias_names()
    {
        var opened = await Proposals().OpenAsync(Alias, "factory/backlog", "{ }", "Update it", "Title", "Body", Cancellation);

        var proposal = Assert.IsType<Ok<FactoryProposal>>(opened.Value).Value;
        Assert.Equal(new FactoryProposal(Repository, 42, "https://github.com/JSdotNet/Backlog/pull/42"), proposal);
        var sent = Assert.Single(_proposals.Opened);
        Assert.Equal((Repository, "factory/backlog", ".devbook/factory.json", "{ }", "Update it", "Title", "Body", false),
            (sent.Repository, sent.Branch, sent.Path, sent.Content, sent.CommitMessage, sent.Title, sent.Body, sent.Draft));
    }

    [Fact]
    public async Task An_alias_the_registry_does_not_know_is_refused_before_github_is_asked()
    {
        var opened = await Proposals().OpenAsync("unknown", "factory/unknown", "{ }", "m", "t", "b", Cancellation);

        Assert.Equal(RepositoryFactoryProposals.UnregisteredCode, Assert.IsType<Failure>(opened.Value).Error.Code);
        Assert.Empty(_proposals.Opened);
    }

    [Fact]
    public async Task A_refusal_from_github_is_a_failure_in_its_words()
    {
        _proposals.Refuses = "A pull request already exists for JSdotNet:factory/backlog.";

        var opened = await Proposals().OpenAsync(Alias, "factory/backlog", "{ }", "m", "t", "b", Cancellation);
        var committed = await Proposals().CommitAsync(Pending(), "{ }", "m", Cancellation);

        Assert.Contains("already exists", Assert.IsType<Failure>(opened.Value).Error.Message, StringComparison.Ordinal);
        Assert.IsType<Failure>(committed.Value);
    }

    [Fact]
    public async Task A_later_edit_is_a_commit_on_the_pending_pull_requests_branch()
    {
        var committed = await Proposals().CommitAsync(Pending(), "{ \"start\": [] }", "Update again", Cancellation);

        Assert.Equal("head1", Assert.IsType<Ok<string>>(committed.Value).Value);
        Assert.Equal((Repository, "factory/backlog", ".devbook/factory.json", "{ \"start\": [] }", "Update again"), Assert.Single(_proposals.Commits));
        Assert.Empty(_proposals.Opened);
    }

    [Theory]
    [InlineData(PullRequestState.Open, FactoryPendingState.Open)]
    [InlineData(PullRequestState.Draft, FactoryPendingState.Open)]
    [InlineData(PullRequestState.Merged, FactoryPendingState.Merged)]
    [InlineData(PullRequestState.Closed, FactoryPendingState.Closed)]
    public async Task The_pending_pull_requests_state_is_read_through_repository_management(PullRequestState state, FactoryPendingState expected)
    {
        _pulls.Holds(Pull(42, state));

        Assert.Equal(expected, await Proposals().ReadStateAsync(Pending(), Cancellation));
    }

    [Fact]
    public async Task A_state_that_cannot_be_read_is_unknown_never_thrown()
    {
        var absent = await Proposals().ReadStateAsync(Pending(7), Cancellation);
        _pulls.Throws = new HttpRequestException("Offline.");
        var offline = await Proposals().ReadStateAsync(Pending(), Cancellation);
        var nothing = await new RepositoryFactoryProposals(_proposals, null, _ => Repository).ReadStateAsync(Pending(), Cancellation);

        Assert.Equal(FactoryPendingState.Unknown, absent);
        Assert.Equal(FactoryPendingState.Unknown, offline);
        Assert.Equal(FactoryPendingState.Unknown, nothing);
    }
}
