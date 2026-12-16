using System.Text;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Repositories.Adapters.GitHub;

namespace Backlog.Modules.Repositories.Adapters.UnitTests.GitHub;

/// <summary>
/// Repositories' file proposals over GitHub (local ADR 0042, local ADR 0081 as amended): a pull
/// request opened or a commit added in the registered repository, and every refusal — GitHub's,
/// an unregistered repository's, an archived one's — a failed result rather than a throw.
/// </summary>
public sealed class GitHubPullRequestProposalsTests
{
    private static readonly GitHubRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static readonly FileChangeProposal Proposal = new(
        "JSdotNet/Backlog", "factory/backlog", ".devbook/factory.json", "{ \"version\": 1 }\n", "Propose", "Factory: propose", "Body", Draft: true);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opening_answers_the_pull_request_in_the_registered_repository()
    {
        var client = new FakeClient();

        var opened = await new GitHubPullRequestProposals(_ => Backlog, client).OpenAsync(Proposal, Cancellation);

        Assert.Equal(new PullRequestReference("JSdotNet/Backlog", 42), Assert.IsType<Ok<PullRequestReference>>(opened.Value).Value);
        var sent = Assert.Single(client.Opened);
        Assert.Equal(("factory/backlog", ".devbook/factory.json", "{ \"version\": 1 }\n", "Factory: propose", true), (sent.Branch, sent.Path, sent.Text, sent.Title, sent.Draft));
    }

    [Fact]
    public async Task The_file_is_sent_as_UTF8_without_a_byte_order_mark()
    {
        var client = new FakeClient();

        await new GitHubPullRequestProposals(_ => Backlog, client).OpenAsync(Proposal with { Content = "é" }, Cancellation);

        Assert.Equal([0xC3, 0xA9], Assert.Single(client.Opened).Bytes);
    }

    [Fact]
    public async Task Committing_answers_the_branch_head()
    {
        var client = new FakeClient();

        var committed = await new GitHubPullRequestProposals(_ => Backlog, client)
            .CommitAsync("JSdotNet/Backlog", "factory/backlog", ".devbook/factory.json", "{}", "Edit", Cancellation);

        Assert.Equal("head2", Assert.IsType<Ok<string>>(committed.Value).Value);
    }

    [Fact]
    public async Task GitHub_refusing_is_a_failed_result_in_its_words()
    {
        var client = new FakeClient { Fails = new GitHubException("A pull request already exists for JSdotNet:factory/backlog.") };
        var proposals = new GitHubPullRequestProposals(_ => Backlog, client);

        var opened = await proposals.OpenAsync(Proposal, Cancellation);
        var committed = await proposals.CommitAsync("JSdotNet/Backlog", "factory/backlog", ".devbook/factory.json", "{}", "Edit", Cancellation);

        Assert.Equal("A pull request already exists for JSdotNet:factory/backlog.", Assert.IsType<Failure>(opened.Value).Error.Message);
        Assert.Equal(PullRequestErrors.RefusedCode, Assert.IsType<Failure>(committed.Value).Error.Code);
    }

    [Fact]
    public async Task An_unregistered_or_archived_repository_is_refused_without_asking_GitHub()
    {
        var client = new FakeClient();

        var unregistered = await new GitHubPullRequestProposals(_ => null, client).OpenAsync(Proposal, Cancellation);
        var archived = await new GitHubPullRequestProposals(_ => Backlog with { Archived = true }, client)
            .CommitAsync("JSdotNet/Backlog", "factory/backlog", ".devbook/factory.json", "{}", "Edit", Cancellation);

        Assert.Contains("not a registered repository", Assert.IsType<Failure>(unregistered.Value).Error.Message);
        Assert.Contains("archived", Assert.IsType<Failure>(archived.Value).Error.Message);
        Assert.Empty(client.Opened);
        Assert.Equal(0, client.Commits);
    }

    private sealed class FakeClient : IGitHubPullRequestProposalClient
    {
        public Exception? Fails { get; set; }

        public List<(string Branch, string Path, string Text, byte[] Bytes, string Title, bool Draft)> Opened { get; } = [];

        public int Commits { get; private set; }

        public Task<GitHubPullRequestRef> OpenAsync(GitHubRepositoryRef repository, string branch, string path, byte[] content, string commitMessage, string title, string body, bool draft, CancellationToken cancellationToken = default)
        {
            if (Fails is { } failure) return Task.FromException<GitHubPullRequestRef>(failure);
            Opened.Add((branch, path, Encoding.UTF8.GetString(content), content, title, draft));
            return Task.FromResult(new GitHubPullRequestRef(42, "https://github.com/JSdotNet/Backlog/pull/42"));
        }

        public Task<string> CommitAsync(GitHubRepositoryRef repository, string branch, string path, byte[] content, string commitMessage, CancellationToken cancellationToken = default)
        {
            if (Fails is { } failure) return Task.FromException<string>(failure);
            Commits++;
            return Task.FromResult("head2");
        }
    }
}
