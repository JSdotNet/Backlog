using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The configuration use case of local ADR 0081 as amended: the repository's committed
/// <c>.devbook/factory.json</c> is the configuration, read from the clone or the default branch;
/// with none the map draws the built-in order; an unreadable source is said, never thrown; an
/// edit the checker refuses stays a draft on this device and is never proposed; one the file
/// already holds clears the draft.
/// </summary>
public sealed class FactoryConfigurationsTests
{
    private const string Repository = "JSdotNet/Backlog";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly FakeConfigurationFiles _files = new();
    private readonly FactoryConfigurations _configurations;

    public FactoryConfigurationsTests()
    {
        _configurations = new FactoryConfigurations(_store, _files, _time);
    }

    /// <summary>The default lanes with the bug lane's Review budget changed: still valid, and
    /// different from the default.</summary>
    private static string Edited(int budget = 5)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["review"]!["budget"] = budget;
        return configuration.ToJsonString();
    }

    /// <summary>The default lanes with Personal Validation taken out of the bug lane's path.</summary>
    private static string Invalid()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["implement"]!["next"] = "nowhere";
        return configuration.ToJsonString();
    }

    [Fact]
    public async Task The_committed_file_is_read_with_its_source_and_commit()
    {
        _files.Commit(Repository, Edited(), "abc123", FactoryConfigurationSource.Clone, "feature/x");

        var read = await _configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(FactoryConfigurationSource.Clone, read.Source);
        Assert.Equal(Edited(), read.Configuration);
        Assert.Equal("abc123", read.Commit);
        Assert.Equal("feature/x", read.Branch);
        Assert.Empty(read.Refusals);
        Assert.Null(read.Draft);
        Assert.Null(read.Pending);
        Assert.Null(read.Export);
    }

    [Fact]
    public async Task A_repository_that_commits_no_file_draws_the_built_in_order()
    {
        var read = await _configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(FactoryConfigurationSource.None, read.Source);
        Assert.Equal(FactoryContractResources.DefaultLanes, read.Configuration);
        Assert.Empty(read.Refusals);
    }

    [Fact]
    public async Task An_unreadable_source_is_said_and_keeps_the_last_file_read()
    {
        _files.Commit(Repository, Edited(), "abc123");
        await _configurations.ReadAsync(Repository, Cancellation);
        _files.Answer(Repository, FactoryFileRead.Unreadable);

        var read = await _configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(FactoryConfigurationSource.Unreadable, read.Source);
        Assert.Null(read.Configuration);
        Assert.Null(read.Commit);
        Assert.Equal(new FactoryFileRead(FactoryConfigurationSource.Clone, Edited(), "abc123", "main"), _store.Read(Repository)!.LastRead);
    }

    [Fact]
    public async Task A_committed_file_the_checker_refuses_reads_with_its_refusals()
    {
        _files.Commit(Repository, Invalid());

        var read = await _configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(Invalid(), read.Configuration);
        Assert.NotEmpty(read.Refusals);
    }

    [Fact]
    public async Task Reading_the_same_file_again_writes_nothing()
    {
        _files.Commit(Repository, Edited());
        await _configurations.ReadAsync(Repository, Cancellation);
        var writes = _store.Writes;

        await _configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(writes, _store.Writes);
    }

    [Fact]
    public async Task An_invalid_edit_stays_a_draft_and_the_file_stays_what_runs_follow()
    {
        _files.Commit(Repository, Edited());
        await _configurations.ReadAsync(Repository, Cancellation);

        var result = await _configurations.SaveAsync(Repository, Invalid(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.UnknownStep, "lanes.bug.steps.implement")], result.Refusals);
        Assert.Equal(new FactoryConfigurationDraft(Invalid(), result.Refusals, "Pat", _time.GetUtcNow()), result.Read.Draft);
        Assert.Equal(Edited(), result.Read.Configuration);
        Assert.Null(result.Problem);

        var again = await _configurations.ReadAsync(Repository, Cancellation);
        Assert.Equal(Invalid(), again.Draft!.Configuration);
    }

    [Fact]
    public async Task An_edit_the_file_already_holds_clears_the_draft_whatever_its_layout()
    {
        _files.Commit(Repository, JsonNode.Parse(Edited())!.ToJsonString(new() { WriteIndented = true }));
        await _configurations.ReadAsync(Repository, Cancellation);
        await _configurations.SaveAsync(Repository, Invalid(), "Pat", Cancellation);

        var result = await _configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unchanged, result.Outcome);
        Assert.Null(result.Read.Draft);
        Assert.Null(_store.Read(Repository)!.Draft);
    }

    [Fact]
    public async Task The_built_in_order_saved_on_a_repository_with_no_file_is_unchanged()
    {
        var result = await _configurations.SaveAsync(Repository, FactoryContractResources.DefaultLanes, "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unchanged, result.Outcome);
        Assert.Equal(FactoryConfigurationSource.None, result.Read.Source);
    }

    [Fact]
    public async Task A_valid_edit_no_pull_request_can_carry_is_kept_as_a_draft_and_said()
    {
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);

        var result = await _configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unavailable, result.Outcome);
        Assert.Empty(result.Refusals);
        Assert.Equal(new FactoryConfigurationDraft(Edited(), [], "Pat", _time.GetUtcNow()), result.Read.Draft);
        Assert.Equal(FactoryContractResources.DefaultLanes, result.Read.Configuration);
        Assert.False(string.IsNullOrWhiteSpace(result.Problem));
    }

    [Fact]
    public async Task A_save_compares_against_the_last_file_read_without_reading_again()
    {
        _files.Commit(Repository, Edited());
        await _configurations.ReadAsync(Repository, Cancellation);
        var reads = _files.Reads;

        await _configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        Assert.Equal(reads, _files.Reads);
    }

    [Fact]
    public async Task A_configuration_longer_than_a_draft_may_hold_writes_nothing()
    {
        var result = await _configurations.SaveAsync(Repository, new string(' ', FactoryConfigurations.MaxConfigurationLength + 1), "Jobs", Cancellation);

        Assert.Equal(FactorySaveOutcome.TooLarge, result.Outcome);
        Assert.Equal(0, _store.Writes);
    }

    [Fact]
    public async Task The_alias_is_folded_so_one_repository_keeps_one_draft()
    {
        await _configurations.SaveAsync("jsdotnet/backlog", Invalid(), "Pat", Cancellation);

        Assert.Equal(Invalid(), (await _configurations.ReadAsync(Repository, Cancellation)).Draft!.Configuration);
    }

    // ------------------------------------------------ edit by pull request (Q4: one pending per repository)

    private (FactoryConfigurations Configurations, FakeProposals Proposals) Proposing()
    {
        var proposals = new FakeProposals();
        return (new FactoryConfigurations(_store, _files, _time, proposals), proposals);
    }

    [Fact]
    public async Task A_passing_edit_opens_a_pull_request_from_its_own_branch()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);

        var result = await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Proposed, result.Outcome);
        var opened = Assert.Single(proposals.Opened);
        Assert.Equal((Repository, Edited()), (opened.Alias, opened.Configuration));
        Assert.Matches("^factory/jsdotnet-backlog-20261204-090000-[0-9a-f]{6}$", opened.Branch);
        Assert.Contains("Pat", opened.Body, StringComparison.Ordinal);
        Assert.Contains(FactoryConfigurationFile.Path, opened.CommitMessage, StringComparison.Ordinal);
        Assert.Equal(
            new FactoryPendingPullRequest("JSdotNet/Backlog", 41, "https://github.com/JSdotNet/Backlog/pull/41", opened.Branch, _time.GetUtcNow(), Edited()),
            result.Read.Pending);
        Assert.Null(result.Read.Draft);
        Assert.Equal(FactoryContractResources.DefaultLanes, result.Read.Configuration);
        Assert.Empty(proposals.Commits);
        Assert.Equal(result.Read.Pending, (await configurations.ReadAsync(Repository, Cancellation)).Pending);
    }

    [Fact]
    public async Task A_later_passing_edit_is_committed_onto_the_pending_pull_requests_branch()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(5), "Pat", Cancellation);

        var result = await configurations.SaveAsync(Repository, Edited(7), "Sam", Cancellation);

        Assert.Equal(FactorySaveOutcome.Committed, result.Outcome);
        Assert.Single(proposals.Opened);
        var commit = Assert.Single(proposals.Commits);
        Assert.Equal((proposals.Opened[0].Branch, 41, Edited(7)), (commit.Pending.Branch, commit.Pending.Number, commit.Configuration));
        Assert.Contains("Sam", commit.CommitMessage, StringComparison.Ordinal);
        Assert.Equal(41, result.Read.Pending!.Number);
        Assert.Equal(Edited(7), result.Read.Pending.Configuration);
    }

    [Fact]
    public async Task An_edit_that_fails_the_checker_is_never_committed_and_never_reaches_github()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        var result = await configurations.SaveAsync(Repository, Invalid(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Equal(Invalid(), result.Read.Draft!.Configuration);
        Assert.Single(proposals.Opened);
        Assert.Empty(proposals.Commits);
        Assert.Equal(Edited(), result.Read.Pending!.Configuration);
    }

    [Fact]
    public async Task A_failing_edit_on_a_repository_with_nothing_pending_opens_nothing()
    {
        var (configurations, proposals) = Proposing();

        var result = await configurations.SaveAsync(Repository, Invalid(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Empty(proposals.Opened);
        Assert.Empty(proposals.Commits);
        Assert.Null(result.Read.Pending);
    }

    [Fact]
    public async Task While_a_pull_request_is_pending_the_edit_is_weighed_against_what_it_proposes()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        var same = await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);
        var back = await configurations.SaveAsync(Repository, FactoryContractResources.DefaultLanes, "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unchanged, same.Outcome);
        Assert.Equal(FactorySaveOutcome.Committed, back.Outcome);
        Assert.Equal(FactoryContractResources.DefaultLanes, Assert.Single(proposals.Commits).Configuration);
    }

    [Fact]
    public async Task A_pull_request_github_refuses_keeps_the_edit_as_a_draft_in_its_words()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        proposals.Refuses = "Resource not accessible by integration";

        var result = await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unavailable, result.Outcome);
        Assert.Equal("Resource not accessible by integration", result.Problem);
        Assert.Equal(new FactoryConfigurationDraft(Edited(), [], "Pat", _time.GetUtcNow()), result.Read.Draft);
        Assert.Null(result.Read.Pending);
    }

    [Fact]
    public async Task A_commit_github_refuses_keeps_the_edit_as_a_draft_and_the_pull_request_pending()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(5), "Pat", Cancellation);
        proposals.Refuses = "Branch is protected";

        var result = await configurations.SaveAsync(Repository, Edited(7), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Unavailable, result.Outcome);
        Assert.Equal(Edited(7), result.Read.Draft!.Configuration);
        Assert.Equal(Edited(5), result.Read.Pending!.Configuration);
    }

    [Fact]
    public async Task A_merged_pull_request_is_no_longer_pending_and_takes_the_draft_it_merged_along()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);
        _store.Update(Repository, held => held! with { Draft = new FactoryConfigurationDraft(Edited(), [], "Pat", _time.GetUtcNow()) });
        proposals.State = FactoryPendingState.Merged;

        var read = await configurations.ReadAsync(Repository, Cancellation);

        Assert.Null(read.Pending);
        Assert.Null(read.Draft);
    }

    [Fact]
    public async Task A_closed_pull_request_is_no_longer_pending_and_the_next_edit_opens_another()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(5), "Pat", Cancellation);
        proposals.State = FactoryPendingState.Closed;

        var result = await configurations.SaveAsync(Repository, Edited(7), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Proposed, result.Outcome);
        Assert.Equal(2, proposals.Opened.Count);
        Assert.Empty(proposals.Commits);
        Assert.Equal(42, result.Read.Pending!.Number);

        // A new branch, cut from the default branch's head: the closed one's is never written on again.
        Assert.NotEqual(proposals.Opened[0].Branch, proposals.Opened[1].Branch);
        Assert.All(proposals.Opened, opened => Assert.StartsWith("factory/jsdotnet-backlog-", opened.Branch, StringComparison.Ordinal));
        Assert.Equal(proposals.Opened[1].Branch, result.Read.Pending.Branch);
    }

    [Fact]
    public async Task A_pull_request_github_did_not_answer_for_stays_pending_as_unknown()
    {
        var (configurations, proposals) = Proposing();
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);
        await configurations.SaveAsync(Repository, Edited(), "Pat", Cancellation);
        proposals.State = FactoryPendingState.Unknown;

        var read = await configurations.ReadAsync(Repository, Cancellation);

        Assert.Equal(41, read.Pending!.Number);
        Assert.Equal(FactoryPendingState.Unknown, read.Pending.State);
    }

    [Theory]
    [InlineData("JSdotNet/Backlog", "factory/jsdotnet-backlog")]
    [InlineData("  my repo.Name ", "factory/my-repo-name")]
    [InlineData("a//b__c", "factory/a-b-c")]
    [InlineData("///", "factory/configuration")]
    public void The_proposal_branch_is_the_alias_as_a_slug(string alias, string branch)
    {
        Assert.Equal(branch, FactoryBranches.For(alias));
    }

    [Fact]
    public void Every_proposal_gets_a_new_branch_under_the_aliases_stem()
    {
        var at = new DateTimeOffset(2026, 12, 4, 10, 30, 5, TimeSpan.FromHours(1));

        var first = FactoryBranches.Fresh(Repository, at);
        var second = FactoryBranches.Fresh(Repository, at);

        Assert.Matches("^factory/jsdotnet-backlog-20261204-093005-[0-9a-f]{6}$", first);
        Assert.NotEqual(first, second);
    }
}
