using System.Text.Json;
using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// What guards a default branch, its tip, and the files asked for on it, in one GraphQL call —
/// what raising a repository's autonomy level reads (local ADR 0094 §24), and where the Factory
/// map reads <c>.devbook/factory.json</c> for a repository with no clone: a protection rule or a
/// ruleset protects the branch, either can require status checks, and a part GitHub refuses is
/// unread rather than false.
/// </summary>
public sealed class GitHubDefaultBranchSafeguardsTests
{
    private static readonly GitHubRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private const string Config = ".devbook/config.json";
    private const string Factory = ".devbook/factory.json";

    private static string Answer(string branch, string file = """{ "text": "{ }" }""", string errors = "[]", string factory = "null") => $$"""
        { "data": { "repository": { "defaultBranchRef": {{branch}}, "file0": {{file}}, "file1": {{factory}} } }, "errors": {{errors}} }
        """;

    private static Task<GitHubDefaultBranchSafeguards> ReadAsync(RoutingTransport transport) =>
        new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, [Config, Factory], Cancellation);

    [Fact]
    public async Task Each_file_travels_as_a_variable_at_the_default_branch_tip()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer("""{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }"""));

        await ReadAsync(transport);

        using var body = JsonDocument.Parse(transport.Bodies[0]!);
        var variables = body.RootElement.GetProperty("variables");
        var query = body.RootElement.GetProperty("query").GetString()!;
        Assert.Equal("HEAD:.devbook/config.json", variables.GetProperty("e0").GetString());
        Assert.Equal("HEAD:.devbook/factory.json", variables.GetProperty("e1").GetString());
        Assert.Equal("JSdotNet", variables.GetProperty("owner").GetString());
        Assert.DoesNotContain("config.json", query, StringComparison.Ordinal);
        Assert.DoesNotContain("factory.json", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Both_files_and_the_tip_come_back_in_one_call()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "target": { "oid": "abc123" }, "branchProtectionRule": null, "rules": { "nodes": [] } }""",
            """{ "text": "{ \"policy\": { } }" }""",
            factory: """{ "text": "{ \"start\": [] }" }"""));

        var read = await ReadAsync(transport);

        Assert.Single(transport.Bodies);
        Assert.Equal("main", read.Branch);
        Assert.Equal("abc123", read.HeadOid);
        Assert.Equal(new GitHubFileRead(true, """{ "policy": { } }"""), read.Files[Config]);
        Assert.Equal(new GitHubFileRead(true, """{ "start": [] }"""), read.Files[Factory]);
    }

    [Fact]
    public async Task No_path_is_refused_before_anything_is_asked()
    {
        var transport = new RoutingTransport();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new GitHubDefaultBranchSafeguardsClient(transport).ReadAsync(Backlog, [], Cancellation));
        Assert.Empty(transport.Bodies);
    }

    [Fact]
    public async Task A_protection_rule_with_required_contexts_protects_and_requires_checks()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": { "requiresStatusChecks": true, "requiredStatusCheckContexts": ["build"] }, "rules": { "nodes": [] } }""",
            """{ "text": "{ \"policy\": { \"autonomy.ceiling\": \"dark\" } }" }"""));

        var read = await ReadAsync(transport);

        Assert.Equal("main", read.Branch);
        Assert.True(read.Protected);
        Assert.True(read.RequiresStatusChecks);
        Assert.Equal(new GitHubFileRead(true, """{ "policy": { "autonomy.ceiling": "dark" } }"""), read.Files[Config]);
    }

    [Fact]
    public async Task A_ruleset_requiring_checks_counts_as_both()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [ { "type": "REQUIRED_STATUS_CHECKS", "parameters": { "requiredStatusChecks": [ { "context": "build" } ] } } ] } }"""));

        var read = await ReadAsync(transport);

        Assert.True(read.Protected);
        Assert.True(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task A_rule_that_requires_no_check_protects_without_requiring_checks()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": { "requiresStatusChecks": false, "requiredStatusCheckContexts": [] }, "rules": { "nodes": [ { "type": "DELETION", "parameters": null } ] } }"""));

        var read = await ReadAsync(transport);

        Assert.True(read.Protected);
        Assert.False(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task A_ruleset_that_guards_no_merge_does_not_protect()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [ { "type": "DELETION", "parameters": null }, { "type": "NON_FAST_FORWARD", "parameters": null } ] } }"""));

        var read = await ReadAsync(transport);

        Assert.False(read.Protected);
        Assert.False(read.RequiresStatusChecks);
    }

    [Fact]
    public async Task An_unprotected_branch_with_no_files_reads_false_and_absent()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""", "null"));

        var read = await ReadAsync(transport);

        Assert.False(read.Protected);
        Assert.False(read.RequiresStatusChecks);
        Assert.Null(read.HeadOid);
        Assert.Equal(new GitHubFileRead(true, null), read.Files[Config]);
        Assert.Equal(new GitHubFileRead(true, null), read.Files[Factory]);
    }

    [Fact]
    public async Task A_refused_protection_rule_is_unread_not_false()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""",
            errors: """[ { "type": "FORBIDDEN", "message": "Resource not accessible", "path": ["repository", "defaultBranchRef", "branchProtectionRule"] } ]"""));

        var read = await ReadAsync(transport);

        Assert.Null(read.Protected);
        Assert.Null(read.RequiresStatusChecks);
        Assert.True(read.Files[Config].Read);
    }

    [Fact]
    public async Task A_refused_file_is_unread()
    {
        var transport = new RoutingTransport().Returns("graphql", Answer(
            """{ "name": "main", "branchProtectionRule": null, "rules": { "nodes": [] } }""",
            "null",
            """[ { "type": "FORBIDDEN", "message": "no", "path": ["repository", "file1"] } ]"""));

        var read = await ReadAsync(transport);

        Assert.Equal(new GitHubFileRead(false, null), read.Files[Factory]);
        Assert.True(read.Files[Config].Read);
    }
}
