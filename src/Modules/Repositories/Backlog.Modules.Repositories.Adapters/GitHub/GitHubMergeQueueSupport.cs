using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Repositories.Adapters.GitHub;

/// <summary>
/// <see cref="IBranchChecks"/> over GitHub: the newest commit on the branch and its combined check
/// state. An unregistered repository, a branch GitHub cannot read, or a commit with no checks
/// answers <see cref="BranchChecks.Unknown"/>.
/// </summary>
public sealed class GitHubBranchChecks(Func<string, GitHubRepositoryRef?> findRepository, IGitHubMergeQueueClient client) : IBranchChecks
{
    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));
    private readonly IGitHubMergeQueueClient _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <inheritdoc />
    public async Task<BranchChecks> ReadAsync(string repository, string branch, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(branch) || _findRepository(repository) is not { } found) return BranchChecks.Unknown;

        try
        {
            var read = await _client.ReadBranchChecksAsync(found, branch, cancellationToken).ConfigureAwait(false);
            return new BranchChecks(read.Head, StateOf(read.State));
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException or HttpRequestException)
        {
            return BranchChecks.Unknown;
        }
    }

    /// <summary>GitHub's rollup state in the four answers the merge queue acts on.</summary>
    internal static BranchCheckState StateOf(string? state) => state?.Trim().ToUpperInvariant() switch
    {
        "SUCCESS" => BranchCheckState.Passing,
        "FAILURE" or "ERROR" => BranchCheckState.Failing,
        "PENDING" or "EXPECTED" => BranchCheckState.Pending,
        _ => BranchCheckState.Unknown,
    };
}

/// <summary>
/// <see cref="IPullRequestReverts"/> over GitHub's own <c>revertPullRequest</c>: the revert opens
/// as a pull request into the branch the original merged into, with a body that says why.
/// </summary>
public sealed class GitHubPullRequestReverts(Func<string, GitHubRepositoryRef?> findRepository, IGitHubMergeQueueClient client) : IPullRequestReverts
{
    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));
    private readonly IGitHubMergeQueueClient _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <inheritdoc />
    public async Task<Result<PullRequestReference>> OpenRevertAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);

        if (_findRepository(pullRequest.RepositoryFullName) is not { } found)
        {
            return Result.Failure<PullRequestReference>(PullRequestErrors.Refused($"{pullRequest.RepositoryFullName} is not a registered repository, so Backlog cannot revert #{pullRequest.Number}."));
        }

        try
        {
            var opened = await _client.RevertPullRequestAsync(
                found,
                pullRequest.Number,
                $"Reverts #{pullRequest.Number}. Opened by Backlog's merge queue (local ADR 0079 §7).",
                cancellationToken).ConfigureAwait(false);

            return Result.Success(new PullRequestReference(found.FullName, opened.Number));
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException or HttpRequestException)
        {
            return Result.Failure<PullRequestReference>(PullRequestErrors.Refused(exception.Message));
        }
    }
}
