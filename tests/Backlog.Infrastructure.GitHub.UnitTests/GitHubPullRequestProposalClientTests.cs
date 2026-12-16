using System.Net;
using System.Text;
using System.Text.Json;
using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// Proposing a change to one file as a pull request: a branch cut from the default branch's
/// head, the file written on that branch naming the blob it replaces, and the pull request
/// opened into the default branch. Never a write to the default branch itself.
/// </summary>
public sealed class GitHubPullRequestProposalClientTests
{
    private static readonly GitHubRepositoryRef Repository = new("backlog", "JSdotNet", "Backlog");

    private static readonly byte[] Content = Encoding.UTF8.GetBytes("{ \"version\": 1 }\n");

    private const string Path = ".devbook/factory.json";

    private const string Branch = "factory/backlog";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>A repository whose default branch is <c>main</c> and whose proposal branch
    /// exists; <paramref name="first"/> adds the routes a test answers differently, ahead of
    /// these, since the first matching route answers.</summary>
    private static RoutingTransport NewBranchOnMain(Action<RoutingTransport>? first = null)
    {
        var transport = new RoutingTransport();
        first?.Invoke(transport);
        return transport
        .Returns(HttpMethod.Get, "repos/JSdotNet/Backlog/git/ref/heads/factory/backlog", "{}")
        .Returns(HttpMethod.Get, "repos/JSdotNet/Backlog/git/ref/heads/main", """{ "object": { "sha": "mainhead" } }""")
        .Returns(HttpMethod.Post, "repos/JSdotNet/Backlog/git/refs", """{ "ref": "refs/heads/factory/backlog" }""")
        .Returns(HttpMethod.Put, "contents/.devbook/factory.json", """{ "content": { "sha": "newblob" }, "commit": { "sha": "commit1" } }""")
        .Returns(HttpMethod.Post, "repos/JSdotNet/Backlog/pulls", """{ "number": 42, "html_url": "https://github.com/JSdotNet/Backlog/pull/42" }""")
        .Returns(HttpMethod.Get, "repos/JSdotNet/Backlog", """{ "default_branch": "main" }""");
    }

    [Fact]
    public async Task Opening_cuts_the_branch_from_the_default_head_writes_the_file_and_opens_the_pull_request()
    {
        var transport = NewBranchOnMain(first => first
            .Refuses(HttpMethod.Get, "git/ref/heads/factory/backlog", HttpStatusCode.NotFound, "Not Found")
            .Refuses(HttpMethod.Get, "contents/.devbook/factory.json", HttpStatusCode.NotFound, "Not Found"));
        var client = new GitHubPullRequestProposalClient(transport);

        var opened = await client.OpenAsync(Repository, Branch, Path, Content, "Propose the factory", "Factory: propose", "Body", draft: true, Cancellation);

        Assert.Equal(new GitHubPullRequestRef(42, "https://github.com/JSdotNet/Backlog/pull/42"), opened);

        var createRef = Body(transport, HttpMethod.Post, "git/refs");
        Assert.Equal("refs/heads/factory/backlog", createRef.GetProperty("ref").GetString());
        Assert.Equal("mainhead", createRef.GetProperty("sha").GetString());

        var put = Body(transport, HttpMethod.Put, "contents/");
        Assert.Equal(Branch, put.GetProperty("branch").GetString());
        Assert.Equal(Convert.ToBase64String(Content), put.GetProperty("content").GetString());
        Assert.False(put.TryGetProperty("sha", out _));

        var pull = Body(transport, HttpMethod.Post, "/pulls");
        Assert.Equal(Branch, pull.GetProperty("head").GetString());
        Assert.Equal("main", pull.GetProperty("base").GetString());
        Assert.Equal("Factory: propose", pull.GetProperty("title").GetString());
        Assert.Equal("Body", pull.GetProperty("body").GetString());
        Assert.True(pull.GetProperty("draft").GetBoolean());
    }

    [Fact]
    public async Task The_path_is_escaped_segment_by_segment_and_the_file_is_read_on_the_branch()
    {
        var transport = NewBranchOnMain(first => first
            .Returns(HttpMethod.Get, "contents/.devbook/factory.json", """{ "sha": "oldblob" }"""));
        var client = new GitHubPullRequestProposalClient(transport);

        await client.OpenAsync(Repository, Branch, Path, Content, "m", "t", "b", draft: false, Cancellation);

        var contents = transport.Paths.Where(path => path.Contains("/contents/", StringComparison.Ordinal)).ToList();
        Assert.Equal(
            ["repos/JSdotNet/Backlog/contents/.devbook/factory.json?ref=factory%2Fbacklog", "repos/JSdotNet/Backlog/contents/.devbook/factory.json"],
            contents);
    }

    [Fact]
    public async Task A_file_already_on_the_branch_is_replaced_naming_the_blob_it_replaces()
    {
        var transport = NewBranchOnMain(first => first
            .Returns(HttpMethod.Get, "contents/.devbook/factory.json", """{ "sha": "oldblob" }"""));
        var client = new GitHubPullRequestProposalClient(transport);

        await client.OpenAsync(Repository, Branch, Path, Content, "m", "t", "b", draft: false, Cancellation);

        Assert.Equal("oldblob", Body(transport, HttpMethod.Put, "contents/").GetProperty("sha").GetString());
    }

    [Fact]
    public async Task A_branch_that_already_exists_is_written_on_rather_than_cut_again()
    {
        var transport = NewBranchOnMain(first => first
            .Refuses(HttpMethod.Get, "contents/.devbook/factory.json", HttpStatusCode.NotFound, "Not Found"));
        var client = new GitHubPullRequestProposalClient(transport);

        await client.OpenAsync(Repository, Branch, Path, Content, "m", "t", "b", draft: false, Cancellation);

        Assert.Equal(0, CallsTo(transport, HttpMethod.Post, "git/refs"));
        Assert.Equal(1, CallsTo(transport, HttpMethod.Post, "/pulls"));
    }

    [Fact]
    public async Task Committing_writes_onto_the_pending_branch_and_answers_the_new_head()
    {
        var transport = new RoutingTransport()
            .Returns(HttpMethod.Get, "contents/.devbook/factory.json", """{ "sha": "oldblob" }""")
            .Returns(HttpMethod.Put, "contents/.devbook/factory.json", """{ "content": { "sha": "newblob" }, "commit": { "sha": "commit2" } }""");
        var client = new GitHubPullRequestProposalClient(transport);

        var head = await client.CommitAsync(Repository, Branch, Path, Content, "Edit the factory", Cancellation);

        Assert.Equal("commit2", head);
        var put = Body(transport, HttpMethod.Put, "contents/");
        Assert.Equal(Branch, put.GetProperty("branch").GetString());
        Assert.Equal("oldblob", put.GetProperty("sha").GetString());
        Assert.Equal("Edit the factory", put.GetProperty("message").GetString());
        Assert.Equal(0, CallsTo(transport, HttpMethod.Post, "git/refs"));
        Assert.Equal(0, CallsTo(transport, HttpMethod.Post, "/pulls"));
    }

    [Fact]
    public async Task Committing_the_bytes_the_branch_already_holds_makes_no_commit_and_answers_its_head()
    {
        var transport = new RoutingTransport()
            .Returns(HttpMethod.Get, "contents/.devbook/factory.json", $$"""{ "sha": "{{GitHubClient.GitBlobSha(Content)}}" }""")
            .Returns(HttpMethod.Get, "git/ref/heads/factory/backlog", """{ "object": { "sha": "branchhead" } }""");
        var client = new GitHubPullRequestProposalClient(transport);

        var head = await client.CommitAsync(Repository, Branch, Path, Content, "m", Cancellation);

        Assert.Equal("branchhead", head);
        Assert.Equal(0, CallsTo(transport, HttpMethod.Put, "contents/"));
    }

    [Fact]
    public async Task Committing_onto_a_branch_that_is_not_there_is_refused()
    {
        var transport = new RoutingTransport()
            .Refuses(HttpMethod.Get, "contents/.devbook/factory.json", HttpStatusCode.NotFound, "Not Found")
            .Refuses(HttpMethod.Put, "contents/.devbook/factory.json", HttpStatusCode.NotFound, "No commit found for the ref factory/backlog");
        var client = new GitHubPullRequestProposalClient(transport);

        var refused = await Assert.ThrowsAsync<GitHubException>(() => client.CommitAsync(Repository, Branch, Path, Content, "m", Cancellation));

        Assert.Contains("factory/backlog", refused.Message);
    }

    [Fact]
    public async Task GitHub_refusing_the_pull_request_is_reported_in_its_words()
    {
        var transport = NewBranchOnMain(first => first
            .Refuses("/pulls", "A pull request already exists for JSdotNet:factory/backlog.")
            .Refuses(HttpMethod.Get, "contents/.devbook/factory.json", HttpStatusCode.NotFound, "Not Found"));
        var client = new GitHubPullRequestProposalClient(transport);

        var refused = await Assert.ThrowsAsync<GitHubException>(() =>
            client.OpenAsync(Repository, Branch, Path, Content, "m", "t", "b", draft: false, Cancellation));

        Assert.Contains("already exists", refused.Message);
    }

    [Fact]
    public async Task A_default_branch_GitHub_does_not_name_is_refused_before_anything_is_written()
    {
        var transport = new RoutingTransport()
            .Returns(HttpMethod.Get, "repos/JSdotNet/Backlog", "{}");
        var client = new GitHubPullRequestProposalClient(transport);

        await Assert.ThrowsAsync<GitHubException>(() =>
            client.OpenAsync(Repository, Branch, Path, Content, "m", "t", "b", draft: false, Cancellation));

        Assert.DoesNotContain(HttpMethod.Put, transport.Methods);
        Assert.DoesNotContain(HttpMethod.Post, transport.Methods);
    }

    [Fact]
    public async Task The_default_branch_is_never_the_branch_written()
    {
        var client = new GitHubPullRequestProposalClient(NewBranchOnMain());

        await Assert.ThrowsAsync<GitHubException>(() =>
            client.OpenAsync(Repository, "main", Path, Content, "m", "t", "b", draft: false, Cancellation));
    }

    private static JsonElement Body(RoutingTransport transport, HttpMethod method, string fragment)
    {
        for (var index = 0; index < transport.Paths.Count; index++)
        {
            if (transport.Methods[index] == method && transport.Paths[index].Contains(fragment, StringComparison.Ordinal))
            {
                return JsonElement.Parse(transport.Bodies[index] ?? "null");
            }
        }

        throw new InvalidOperationException($"No {method} to a path containing '{fragment}' was sent.");
    }

    private static int CallsTo(RoutingTransport transport, HttpMethod method, string fragment) =>
        Enumerable.Range(0, transport.Paths.Count)
            .Count(index => transport.Methods[index] == method && transport.Paths[index].Contains(fragment, StringComparison.Ordinal));
}
