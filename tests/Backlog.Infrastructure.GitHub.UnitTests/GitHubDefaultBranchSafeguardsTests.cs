using System.Text.Json;
using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// What guards a default branch, and one file on it, in one GraphQL call — what raising a
/// repository's autonomy level reads (local ADR 0079 §3): a protection rule or a ruleset
/// protects the branch, either can require status checks, and a part GitHub refuses is unread
/// rather than false.
/// </summary>
public sealed class GitHubDefaultBranchSafeguardsTests
{
    private static readonly GitHubRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Answer(string branch, string file = """{ "text": "{ }" }""", string errors = "[]") => $$"""
        { "data": { "repository": { "defaultBranchRef": {{branch}}, "file": {{file}} } }, "errors": {{errors}} }
        """;

    [Fact]
    public async Task The_file_travels_as_a_variable_at_the_default_branch_tip()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer("""{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }"""));

        await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        using var body = JsonDocument.Parse(transport.Bodies[0]!);
        var variables = body.RootElement.GetProperty("variables");
        Assert.Equal("HEAD:.devbook/config.json", variables.GetProperty("expression").GetString());
        Assert.Equal("JSdotNet", variables.GetProperty("owner").GetString());
        Assert.DoesNotContain("config.json", body.RootElement.GetProperty("query").GetString()!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_protection_rule_with_required_contexts_protects_and_requires_checks()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": { "requiresStatusChecks": true, "requiredStatusCheckContexts": ["build"] }, "rules": { "nodes": [] } }""",
            """{ "text": "{ \"policy\": { \"autonomy.ceiling\": \"dark\" } }" }"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.Equal(new GitHubDefaultBranchSafeguards("main", true, true, true, """{ "policy": { "autonomy.ceiling": "dark" } }"""), read);
    }

    [Fact]
    public async Task A_ruleset_requiring_checks_counts_as_both()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [ { "type": "REQUIRED_STATUS_CHECKS", "parameters": { "requiredStatusChecks": [ { "context": "build" } ] } } ] } }"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.True(read.Protected);
        Assert.True(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task A_rule_that_requires_no_check_protects_without_requiring_checks()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": { "requiresStatusChecks": false, "requiredStatusCheckContexts": [] }, "rules": { "nodes": [ { "type": "DELETION", "parameters": null } ] } }"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.True(read.Protected);
        Assert.False(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task A_ruleset_that_guards_no_merge_does_not_protect()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [ { "type": "DELETION", "parameters": null }, { "type": "NON_FAST_FORWARD", "parameters": null } ] } }"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.False(read.Protected);
        Assert.False(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task An_unprotected_branch_with_no_file_reads_false_and_absent()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""", "null"));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.Equal(new GitHubDefaultBranchSafeguards("main", false, false, true, null), read);
    }

    [Fact]
    public async Task A_refused_protection_rule_is_unread_not_false()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""",
            errors: """[ { "type": "FORBIDDEN", "message": "Resource not accessible", "path": ["repository", "defaultBranchRef", "branchProtectionRule"] } ]"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.Null(read.Protected);
        Assert.Null(read.RequiresStatusChecks);
        Assert.True(read.FileRead);
    }

    [Fact]
    public async Task A_refused_file_is_unread()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""",
            "null",
            """[ { "type": "FORBIDDEN", "message": "no", "path": ["repository", "file"] } ]"""));

        var read = await new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, ".devbook/config.json", Cancellation);

        Assert.False(read.FileRead);
        Assert.Null(read.FileText);
    }
}
