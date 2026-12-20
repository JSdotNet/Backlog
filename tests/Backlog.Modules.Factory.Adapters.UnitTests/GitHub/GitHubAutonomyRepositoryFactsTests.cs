using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.GitHub;

namespace Backlog.Modules.Factory.Adapters.UnitTests.GitHub;

/// <summary>
/// The facts a raise reads from the default branch (local ADR 0094 §24), in the call that also
/// reads <c>.devbook/factory.json</c>: the ceiling the committed <c>.devbook/config.json</c>
/// carries, absent reading <c>assisted</c>, the branch's checks and protection — and every fact unknown when the repository or GitHub cannot answer.
/// </summary>
public sealed class GitHubAutonomyRepositoryFactsTests
{
    private static readonly GitHubRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static GitHubDefaultBranchSafeguards Tip(bool? @protected, bool? requiresChecks, bool configRead, string? config) =>
        new("main", "abc", @protected, requiresChecks, new Dictionary<string, GitHubFileRead>(StringComparer.Ordinal)
        {
            [".devbook/config.json"] = new(configRead, config),
            [".devbook/factory.json"] = new(true, null),
        });

    [Fact]
    public async Task The_ceiling_and_safeguards_come_from_the_default_branch()
    {
        var client = new FakeClient(Tip(true, true, true, """{ "policy": { "autonomy.ceiling": "dark" } }"""));

        var facts = await new GitHubAutonomyRepositoryFacts(_ => Backlog, client).ReadAsync("backlog", Cancellation);

        Assert.Equal(new AutonomyRepositoryFacts(AutonomyLevel.Dark, true, true), facts);
        Assert.Equal([".devbook/config.json", ".devbook/factory.json"], client.AskedPaths);
    }

    [Fact]
    public async Task An_absent_config_reads_assisted()
    {
        var client = new FakeClient(Tip(false, null, true, null));

        var facts = await new GitHubAutonomyRepositoryFacts(_ => Backlog, client).ReadAsync("backlog", Cancellation);

        Assert.Equal(new AutonomyRepositoryFacts(AutonomyLevel.Assisted, null, false), facts);
    }

    [Fact]
    public async Task A_config_that_could_not_be_read_leaves_the_ceiling_unknown()
    {
        var client = new FakeClient(Tip(true, true, false, null));

        var facts = await new GitHubAutonomyRepositoryFacts(_ => Backlog, client).ReadAsync("backlog", Cancellation);

        Assert.Null(facts.Ceiling);
    }

    [Fact]
    public async Task An_unknown_repository_or_a_refused_call_reads_unknown()
    {
        var refused = new FakeClient(null);

        Assert.Equal(AutonomyRepositoryFacts.Unknown, await new GitHubAutonomyRepositoryFacts(_ => null, refused).ReadAsync("elsewhere", Cancellation));
        Assert.Equal(AutonomyRepositoryFacts.Unknown, await new GitHubAutonomyRepositoryFacts(_ => Backlog, refused).ReadAsync("backlog", Cancellation));
    }

    private sealed class FakeClient(GitHubDefaultBranchSafeguards? answer) : IGitHubDefaultBranchSafeguardsClient
    {
        public IReadOnlyList<string> AskedPaths { get; private set; } = [];

        public Task<GitHubDefaultBranchSafeguards> ReadAsync(GitHubRepositoryRef repository, IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default)
        {
            AskedPaths = filePaths;
            return answer is null
                ? throw new GitHubException("refused")
                : Task.FromResult(answer);
        }
    }
}
