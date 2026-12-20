using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Adapters.GitHub;

/// <summary>
/// The facts a raise depends on (local ADR 0094 §24), read from the repository's default branch
/// on GitHub in one call — the same call that reads <c>.devbook/factory.json</c> for the Factory
/// map: the ceiling <c>.devbook/config.json</c> commits there, whether the branch requires pull
/// request checks, and whether it is protected. The ceiling is read from
/// the default branch rather than a clone, so a local edit never raises it. A repository the
/// registry does not know, or a call GitHub refuses, reads every fact as unknown.
/// </summary>
public sealed class GitHubAutonomyRepositoryFacts(
    Func<string, GitHubRepositoryRef?> findRepository,
    IGitHubDefaultBranchSafeguardsClient client) : IAutonomyRepositoryFactsSource
{
    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));
    private readonly IGitHubDefaultBranchSafeguardsClient _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <inheritdoc />
    public async Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        if (_findRepository(repositoryAlias) is not { } repository) return AutonomyRepositoryFacts.Unknown;

        GitHubDefaultBranchSafeguards safeguards;
        try
        {
            safeguards = await _client.ReadAsync(repository, [AutonomyLevels.ConfigPath, FactoryConfigurationFile.Path], cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubException)
        {
            return AutonomyRepositoryFacts.Unknown;
        }

        var config = safeguards.Files.GetValueOrDefault(AutonomyLevels.ConfigPath);
        return new AutonomyRepositoryFacts(
            config is { Read: true } ? AutonomyLevels.ReadCeiling(config.Text) : null,
            safeguards.RequiresStatusChecks,
            safeguards.Protected);
    }
}
