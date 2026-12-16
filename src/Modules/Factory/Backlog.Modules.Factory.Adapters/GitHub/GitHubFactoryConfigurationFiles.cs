using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.Adapters.GitHub;

/// <summary>
/// Reads a repository's <c>.devbook/factory.json</c> (local ADR 0081 as amended): from its clone
/// when <paramref name="clone"/> can read one, else from the tip of its default branch on GitHub,
/// in the one GraphQL read that also fetches <c>.devbook/config.json</c> for a raise. A
/// repository the registry does not know, a host with no GitHub to ask or no account signed in,
/// or a call GitHub refuses reads <see cref="FactoryConfigurationSource.Unreadable"/>, never
/// thrown (guideline ADR 0015).
/// </summary>
/// <param name="findRepository">The registry's repository for an alias, or null.</param>
/// <param name="client">The default-branch read, or null on a host without GitHub.</param>
/// <param name="clone">The clone read asked first, or null.</param>
public sealed class GitHubFactoryConfigurationFiles(
    Func<string, GitHubRepositoryRef?> findRepository,
    IGitHubDefaultBranchSafeguardsClient? client,
    IFactoryConfigurationFiles? clone) : IFactoryConfigurationFiles
{
    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));

    /// <inheritdoc />
    public async Task<FactoryFileRead> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (clone is not null)
        {
            var cloned = await clone.ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
            if (cloned.Source != FactoryConfigurationSource.Unreadable) return cloned;
        }

        if (client is null || _findRepository(repositoryAlias) is not { } repository) return FactoryFileRead.Unreadable;

        GitHubDefaultBranchSafeguards tip;
        try
        {
            tip = await client.ReadAsync(repository, [AutonomyLevels.ConfigPath, FactoryConfigurationFile.Path], cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is GitHubException or GitHubNotConfiguredException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return FactoryFileRead.Unreadable;
        }

        if (!tip.Files.TryGetValue(FactoryConfigurationFile.Path, out var file) || !file.Read) return FactoryFileRead.Unreadable;

        return file.Text is { } text
            ? new FactoryFileRead(FactoryConfigurationSource.DefaultBranch, text, tip.HeadOid, tip.Branch)
            : new FactoryFileRead(FactoryConfigurationSource.None, null, tip.HeadOid, tip.Branch);
    }
}
