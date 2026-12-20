using System.Text.Json;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// What the merge queue's client reads off GitHub's GraphQL answers (local ADR 0094 §27): a
/// branch's head and its combined check state, and the revert pull request GitHub opened.
/// </summary>
public sealed class GitHubMergeQueueClientTests
{
    private static JsonElement Json(string text) => JsonElement.Parse(text);

    [Fact]
    public void A_branch_reads_as_its_head_commit_and_its_rollup_state()
    {
        var checks = GitHubMergeQueueClient.ReadBranchChecks(Json("""
            { "repository": { "ref": { "target": { "oid": "abc1234", "statusCheckRollup": { "state": "FAILURE" } } } } }
            """));

        Assert.Equal(new GitHubBranchCheckRollup("abc1234", "FAILURE"), checks);
    }

    [Theory]
    [InlineData("""{ "repository": { "ref": { "target": { "oid": "abc1234", "statusCheckRollup": null } } } }""", "abc1234")]
    [InlineData("""{ "repository": { "ref": null } }""", null)]
    [InlineData("""{ "repository": null }""", null)]
    public void A_head_with_no_checks_or_a_missing_branch_has_no_state(string payload, string? head)
    {
        var checks = GitHubMergeQueueClient.ReadBranchChecks(Json(payload));

        Assert.Equal(head, checks.Head);
        Assert.Null(checks.State);
    }

    [Fact]
    public void The_revert_reads_as_the_pull_request_GitHub_opened()
    {
        var opened = GitHubMergeQueueClient.ReadOpenedRevert(Json("""
            { "revertPullRequest": { "revertPullRequest": { "number": 901, "url": "https://github.com/o/r/pull/901" } } }
            """));

        Assert.Equal(new GitHubOpenedRevert(901, "https://github.com/o/r/pull/901"), opened);
        Assert.Null(GitHubMergeQueueClient.ReadOpenedRevert(Json("""{ "revertPullRequest": null }""")));
    }
}
