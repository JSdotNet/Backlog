using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Adapters.GitHub;

namespace Backlog.Modules.Repositories.Adapters.UnitTests.GitHub;

/// <summary>
/// Who counts as a trusted reviewer for a ship flow (local ADR 0079 §6, devbook's engine
/// contract <b>Ship blocks</b>): a non-bot author with write, maintain or admin by the
/// collaborator permission endpoint, after the time asked about, the newest such one answered.
/// </summary>
public sealed class GitHubPullRequestReviewActivityTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly GitHubRepositoryRef Repository = new("backlog", "JSdotNet", "Backlog");
    private static readonly PullRequestReference Pull = new("JSdotNet/Backlog", 2280);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeClient _client = new();

    private GitHubPullRequestReviewActivity Activity() =>
        new(name => name == "JSdotNet/Backlog" ? Repository : null, _client);

    [Fact]
    public async Task The_newest_trusted_author_after_the_time_is_the_answer()
    {
        _client.Said = [new("reader", false, Noon.AddHours(3)), new("writer", false, Noon.AddHours(2)), new("admin", false, Noon.AddHours(1))];
        _client.Roles = new() { ["reader"] = "read", ["writer"] = "write", ["admin"] = "admin" };

        Assert.Equal(Noon.AddHours(2), await Activity().LatestTrustedAsync(Pull, Noon, Ct));
    }

    [Fact]
    public async Task Bots_and_activity_at_or_before_the_time_are_never_asked_about()
    {
        _client.Said = [new("renovate[bot]", true, Noon.AddHours(1)), new("writer", false, Noon)];
        _client.Roles = new() { ["renovate[bot]"] = "admin", ["writer"] = "write" };

        Assert.Null(await Activity().LatestTrustedAsync(Pull, Noon, Ct));
        Assert.Empty(_client.Asked);
    }

    [Fact]
    public async Task A_permission_is_asked_once_and_a_failed_ask_is_not_kept()
    {
        _client.Said = [new("writer", false, Noon.AddHours(1))];
        _client.Fail = true;
        var activity = Activity();

        Assert.Null(await activity.LatestTrustedAsync(Pull, Noon, Ct));

        _client.Fail = false;
        _client.Roles = new() { ["writer"] = "maintain" };

        Assert.Equal(Noon.AddHours(1), await activity.LatestTrustedAsync(Pull, Noon, Ct));
        Assert.Equal(Noon.AddHours(1), await activity.LatestTrustedAsync(Pull, Noon, Ct));
        Assert.Equal(["writer", "writer"], _client.Asked);
    }

    [Fact]
    public async Task An_unknown_repository_or_an_unreadable_pull_request_answers_nothing()
    {
        Assert.Null(await Activity().LatestTrustedAsync(new PullRequestReference("Other/Repo", 1), Noon, Ct));

        _client.ReadFails = true;
        Assert.Null(await Activity().LatestTrustedAsync(Pull, Noon, Ct));
    }

    private sealed class FakeClient : IGitHubReviewActivityClient
    {
        public IReadOnlyList<GitHubReviewActivity> Said { get; set; } = [];

        public Dictionary<string, string> Roles { get; set; } = [];

        public bool Fail { get; set; }

        public bool ReadFails { get; set; }

        public List<string> Asked { get; } = [];

        public Task<IReadOnlyList<GitHubReviewActivity>> ReadAsync(GitHubRepositoryRef repository, int number, CancellationToken cancellationToken = default) =>
            ReadFails ? throw new GitHubException("unreadable") : Task.FromResult(Said);

        public Task<string> ReadPermissionAsync(GitHubRepositoryRef repository, string login, CancellationToken cancellationToken = default)
        {
            Asked.Add(login);
            return Fail ? throw new GitHubException("rate limited") : Task.FromResult(Roles.GetValueOrDefault(login, "none"));
        }
    }
}
