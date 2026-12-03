using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Adapters.GitHub;

/// <summary>
/// Answers <see cref="IRepositoryDirectory"/> from the repositories already
/// configured in Settings.
/// </summary>
/// <remarks>
/// The Insights view does not own the repository list and must not become a second
/// place it is configured, so it asks for one. Reading the store on every access
/// rather than caching a snapshot is deliberate: somebody can add a repository in
/// Settings while the Insights view is open, and the filter should offer it the next
/// time it renders.
/// </remarks>
internal sealed class SettingsRepositoryDirectory(GitHubSettingsStore settings) : IRepositoryDirectory
{
    public IReadOnlyList<InsightsRepository> Repositories =>
        [.. settings.Current.Repositories.Select(repository =>
            new InsightsRepository(repository.Alias, repository.FullName))];
}
