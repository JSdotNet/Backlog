using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Adapters.GitHub;

/// <summary>
/// The facts a raise depends on (local ADR 0081 §3), read from the repository's default branch
/// on GitHub in one call: the ceiling <c>.devbook/config.json</c> commits there, whether the
/// branch requires pull request checks, and whether it is protected. The ceiling is read from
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
            safeguards = await _client.ReadAsync(repository, AutonomyLevels.ConfigPath, cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubException)
        {
            return AutonomyRepositoryFacts.Unknown;
        }

        return new AutonomyRepositoryFacts(
            safeguards.FileRead ? AutonomyLevels.ReadCeiling(safeguards.FileText) : null,
            safeguards.RequiresStatusChecks,
            safeguards.Protected);
    }
}
