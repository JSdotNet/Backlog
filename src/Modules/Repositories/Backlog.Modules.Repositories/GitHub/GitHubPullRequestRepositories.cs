using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;

namespace Backlog.Modules.Repositories.GitHub;

/// <summary>Repositories' <see cref="IPullRequestRepositories"/> over the GitHub settings file the
/// integration reads, as it stands at each ask (local ADR 0085 §5).</summary>
public sealed class GitHubPullRequestRepositories(GitHubIntegration gitHub) : IPullRequestRepositories
{
    private readonly GitHubIntegration _gitHub = gitHub ?? throw new ArgumentNullException(nameof(gitHub));

    public IReadOnlyList<PullRequestRepository> Registered =>
        [.. _gitHub.Repositories.Select(repository => new PullRequestRepository(repository.FullName, repository.Alias, repository.PullRequestLabels))];

    public event Action? Changed
    {
        add => _gitHub.Settings.Changed += value;
        remove => _gitHub.Settings.Changed -= value;
    }
}
