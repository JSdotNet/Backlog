using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.GitHub;

/// <summary>
/// Reads a repository's <c>.devbook/factory.json</c> (local ADR 0094 §22) from its clone when
/// <paramref name="clone"/> can, else from its default branch's tip on GitHub, in the one GraphQL
/// read that also fetches <c>.devbook/config.json</c>. Anything it cannot read answers
/// <see cref="FactoryConfigurationSource.Unreadable"/>, never thrown (.devbook/architecture/adr/guidelines/0007-application-layer.md).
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
            tip = await client.ReadAsync(repository, [FactoryConfigurationFile.StackConfigPath, FactoryConfigurationFile.Path], cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is GitHubException or GitHubNotConfiguredException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return FactoryFileRead.Unreadable;
        }

        if (!tip.Files.TryGetValue(FactoryConfigurationFile.Path, out var file) || !file.Read) return FactoryFileRead.Unreadable;

        var configRead = tip.Files.TryGetValue(FactoryConfigurationFile.StackConfigPath, out var config) && config.Read;
        return new FactoryFileRead(
            file.Text is null ? FactoryConfigurationSource.None : FactoryConfigurationSource.DefaultBranch,
            file.Text,
            tip.HeadOid,
            tip.Branch,
            configRead ? config!.Text : null,
            StackConfigUnreadable: !configRead);
    }

    /// <inheritdoc />
    /// <remarks>The clone alone reads an arbitrary commit; GitHub is asked only for the tip of
    /// the default branch, which the sequencer matches itself, so a commit the clone cannot read
    /// is <see cref="FactoryConfigurationSource.Unreadable"/> here.</remarks>
    public Task<FactoryFileRead> ReadAtCommitAsync(string repositoryAlias, string commit, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        return clone is null
            ? Task.FromResult(FactoryFileRead.Unreadable)
            : clone.ReadAtCommitAsync(repositoryAlias, commit, cancellationToken);
    }
}
