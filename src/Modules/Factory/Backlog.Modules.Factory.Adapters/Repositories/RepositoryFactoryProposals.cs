using System.Globalization;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Factory.Adapters.Repositories;

/// <summary>
/// The Factory's configuration proposals through Repository Management's contracts (local ADR
/// 0042): the file written and the pull request opened through <see cref="IPullRequestProposals"/>,
/// later edits committed onto its branch the same way, and its state read through
/// <see cref="IPullRequests"/>. The repository's alias becomes its <c>owner/name</c> through the
/// registry. Nothing throws for GitHub's sake: a refusal is a failed result, and a state that
/// cannot be read is <see cref="FactoryPendingState.Unknown"/>.
/// </summary>
/// <param name="proposals">Repository Management's file proposals.</param>
/// <param name="pullRequests">Its pull request reads; null reads every state as unknown.</param>
/// <param name="fullNameOf">The registry's <c>owner/name</c> for an alias, or null when it does
/// not know it.</param>
public sealed class RepositoryFactoryProposals(
    IPullRequestProposals proposals,
    IPullRequests? pullRequests,
    Func<string, string?> fullNameOf) : IFactoryProposals
{
    /// <summary>The code of a proposal refused before GitHub was asked.</summary>
    public const string UnregisteredCode = "factory.proposal_unregistered";

    /// <summary>How old a state the map takes: it reads on every open of the tab and every save,
    /// and a younger answer the panes already read costs GitHub nothing.</summary>
    private static readonly PullRequestReadOptions ReadOptions = new(TimeSpan.FromMinutes(1));

    /// <inheritdoc />
    public async Task<Result<FactoryProposal>> OpenAsync(
        string repositoryAlias,
        string branch,
        string configuration,
        string commitMessage,
        string title,
        string body,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryAlias);

        if (fullNameOf(repositoryAlias) is not { Length: > 0 } repository)
        {
            return Result.Failure<FactoryProposal>(new Error(
                UnregisteredCode,
                $"{repositoryAlias} is not a registered GitHub repository, so the edit is kept on this device as a draft."));
        }

        var opened = await proposals.OpenAsync(
            new FileChangeProposal(repository, branch, FactoryConfigurationFile.Path, configuration, commitMessage, title, body),
            cancellationToken).ConfigureAwait(false);

        return opened switch
        {
            Ok<PullRequestReference> ok => Result.Success(new FactoryProposal(
                ok.Value.RepositoryFullName,
                ok.Value.Number,
                $"https://github.com/{ok.Value.RepositoryFullName}/pull/{ok.Value.Number.ToString(CultureInfo.InvariantCulture)}")),
            Error error => Result.Failure<FactoryProposal>(error),
        };
    }

    /// <inheritdoc />
    public Task<Result<string>> CommitAsync(
        FactoryPendingPullRequest pending,
        string configuration,
        string commitMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pending);

        return proposals.CommitAsync(pending.Repository, pending.Branch, FactoryConfigurationFile.Path, configuration, commitMessage, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<FactoryPendingState> ReadStateAsync(FactoryPendingPullRequest pending, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pending);
        if (pullRequests is null) return FactoryPendingState.Unknown;

        PullRequestListing listing;
        try
        {
            listing = await pullRequests.ReadAsync([new PullRequestReference(pending.Repository, pending.Number)], ReadOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A state that cannot be read keeps the pull request pending; the map still draws.
        catch (Exception)
#pragma warning restore CA1031
        {
            return FactoryPendingState.Unknown;
        }

        return listing.PullRequests.FirstOrDefault(pull => pull.Reference.Names(pending.Repository, pending.Number)) is { } pull
            ? pull.State switch
            {
                PullRequestState.Merged => FactoryPendingState.Merged,
                PullRequestState.Closed => FactoryPendingState.Closed,
                _ => FactoryPendingState.Open,
            }
            : FactoryPendingState.Unknown;
    }
}
