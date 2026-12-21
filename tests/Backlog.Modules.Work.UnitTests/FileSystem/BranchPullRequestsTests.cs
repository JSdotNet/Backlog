using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.FileSystem;
using Backlog.Tests;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.Extensions;

namespace Backlog.Modules.Work.UnitTests.FileSystem;

/// <summary>
/// Work's port on the pull request a branch opened (<see cref="BranchPullRequests"/>,
/// local ADR 0102 §11): the Plans view's heading finds its <c>plan/&lt;name&gt;</c>
/// branch's pull request through Repositories' contract — the open list first, then
/// the recently merged one — and a host with no contract answers nothing.
/// </summary>
public sealed class BranchPullRequestsTests
{
    private const string Backlog = "JSdotNet/Backlog";
    private const string Other = "JSdotNet/Other";
    private const string Branch = "plan/goals";

    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_open_pull_request_from_the_branch_is_found_with_its_state_and_checks()
    {
        var contract = new InMemoryPullRequests().Holds(
            Pull(7, head: "feature-7"),
            Pull(9, head: "Plan/Goals") with { Checks = PullRequestCheckState.Failing });
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, [Backlog], TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal(new LinkedPullRequestKey(Backlog, 9), found.Key);
        Assert.Equal(LinkedPullRequestState.Open, found.State.State);
        Assert.Equal(LinkedPullRequestChecks.Failing, found.State.Checks);
    }

    [Fact]
    public async Task A_draft_reads_as_a_draft()
    {
        var contract = new InMemoryPullRequests().Holds(Pull(9, PullRequestState.Draft));
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(LinkedPullRequestState.Draft, found?.State.State);
    }

    [Fact]
    public async Task The_newest_open_one_wins_over_an_older_one()
    {
        var contract = new InMemoryPullRequests().Holds(
            Pull(3) with { UpdatedAt = Noon.AddDays(-2) },
            Pull(9) with { UpdatedAt = Noon });
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(9, found?.Key.Number);
    }

    [Fact]
    public async Task With_none_open_the_merged_one_is_found_and_read_by_number()
    {
        var contract = new InMemoryPullRequests { ListsMerged = true }.Holds(
            Pull(9, PullRequestState.Merged) with { MergedAt = Noon, Checks = PullRequestCheckState.Passing });
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, [Backlog], TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal(new LinkedPullRequestKey(Backlog, 9), found.Key);
        Assert.Equal(LinkedPullRequestState.Merged, found.State.State);
        Assert.Equal(LinkedPullRequestChecks.Passing, found.State.Checks);
        Assert.Contains($"read {Backlog}#9", contract.Calls);
    }

    [Fact]
    public async Task Only_the_repositories_asked_are_looked_in()
    {
        var contract = new InMemoryPullRequests().Holds(Pull(9, repository: Other));
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, [Backlog], TestContext.Current.CancellationToken);

        Assert.Null(found);
    }

    [Fact]
    public async Task No_pull_request_from_the_branch_is_none()
    {
        var contract = new InMemoryPullRequests { ListsMerged = true }.Holds(Pull(9, head: "plan/other"));
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(found);
    }

    [Fact]
    public async Task A_refused_read_is_none_rather_than_a_throw()
    {
        var contract = new InMemoryPullRequests { Throws = new HttpRequestException("offline") };
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(found);
    }

    [Fact]
    public async Task An_unconfigured_contract_is_not_asked()
    {
        var contract = new InMemoryPullRequests { IsConfigured = false }.Holds(Pull(9));
        var found = await new BranchPullRequests(contract).OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(found);
        Assert.Empty(contract.Calls);
    }

    [Fact]
    public void A_merge_act_anywhere_is_heard_until_the_port_is_let_go()
    {
        var contract = new InMemoryPullRequests();
        var port = new BranchPullRequests(contract);
        var heard = 0;
        port.Changed += () => heard++;

        contract.Raise(new PullRequestsChanged([Backlog], [new PullRequestReference(Backlog, 9)]));
        port.Dispose();
        contract.Raise(new PullRequestsChanged([Backlog], [new PullRequestReference(Backlog, 9)]));

        Assert.Equal(1, heard);
    }

    [Fact]
    public async Task Without_the_contract_the_port_answers_nothing()
    {
        var port = new ServiceCollection()
            .AddWorkAdapters()
            .BuildServiceProvider()
            .GetRequiredService<IBranchPullRequests>();

        Assert.Null(await port.OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task With_the_contract_the_port_reads_through_it()
    {
        var port = new ServiceCollection()
            .AddSingleton<IPullRequests>(new InMemoryPullRequests().Holds(Pull(9)))
            .AddWorkAdapters()
            .BuildServiceProvider()
            .GetRequiredService<IBranchPullRequests>();

        Assert.Equal(9, (await port.OfHeadBranchAsync(Branch, cancellationToken: TestContext.Current.CancellationToken))?.Key.Number);
    }

    private static PullRequestStatus Pull(int number, PullRequestState state = PullRequestState.Open, string head = Branch, string repository = Backlog) =>
        new(repository, number, $"https://github.com/{repository}/pull/{number}", $"Pull request {number}", state, head, "main", "octo", false, Noon);
}
