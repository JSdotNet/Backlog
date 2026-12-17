using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Insights.Abstractions.Services;

namespace Backlog.Modules.Insights.Adapters.GitHub;

/// <summary>
/// Answers <see cref="IRepositoryDirectory"/> from the repositories already
/// configured in Settings.
/// </summary>
/// <remarks>
/// Read on every access, not cached, so a repository added in Settings while the
/// Insights view is open is offered the next time the filter renders.
/// </remarks>
internal sealed class SettingsRepositoryDirectory(GitHubSettingsStore settings) : IRepositoryDirectory
{
    public IReadOnlyList<InsightsRepository> Repositories =>
        [.. settings.Current.Repositories.Select(repository =>
            new InsightsRepository(repository.Alias, repository.FullName))];
}
