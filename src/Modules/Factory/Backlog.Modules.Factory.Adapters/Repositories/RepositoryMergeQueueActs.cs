using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Factory.Adapters.Repositories;

/// <summary>
/// What the merge queue does on GitHub, through Repositories' published surface (local ADR 0042):
/// the merge is <see cref="IPullRequests.MergeAsync"/> — the repository's preferred merge method,
/// as every other merge in Backlog — the target's checks are <see cref="IBranchChecks"/>, and the
/// revert is <see cref="IPullRequestReverts"/>.
/// </summary>
public sealed class RepositoryMergeQueueActs(IPullRequests pullRequests, IBranchChecks branches, IPullRequestReverts reverts) : IMergeQueueActs
{
    /// <summary>A read that takes nothing kept: the head the merge is pinned to is GitHub's word
    /// of a moment ago, not the minute-old answer the panes share.</summary>
    private static readonly PullRequestReadOptions Fresh = new(TimeSpan.Zero);

    /// <inheritdoc />
    public async Task<string?> MergeAsync(string repository, int pullRequest, string head, CancellationToken cancellationToken = default)
    {
        var reference = new PullRequestReference(repository, pullRequest);
        var listing = await pullRequests.ReadAsync([reference], Fresh, cancellationToken).ConfigureAwait(false);

        if (listing.PullRequests.FirstOrDefault(pull => pull.Reference.Names(repository, pullRequest)) is not { StatusRead: true, Handle.HeadSha: { } now })
        {
            return $"{reference.Key} could not be read just before the merge.";
        }

        if (!ShipHeads.Same(now, head)) return $"{reference.Key} moved to {now} after {head} was cleared, so it goes through the checks again.";

        return await pullRequests.MergeAsync(reference, cancellationToken).ConfigureAwait(false) switch
        {
            Ok => null,
            Error error => error.Message,
            Failure { Error: var error } => error.Message,
        };
    }

    /// <inheritdoc />
    public async Task<TargetChecks> ReadTargetAsync(string repository, string branch, CancellationToken cancellationToken = default) =>
        (await branches.ReadAsync(repository, branch, cancellationToken).ConfigureAwait(false)).State switch
        {
            BranchCheckState.Passing => TargetChecks.Green,
            BranchCheckState.Failing => TargetChecks.Red,
            BranchCheckState.Pending => TargetChecks.Pending,
            _ => TargetChecks.Unknown,
        };

    /// <inheritdoc />
    public async Task<(int? Number, string? Refusal)> OpenRevertAsync(string repository, int pullRequest, CancellationToken cancellationToken = default) =>
        await reverts.OpenRevertAsync(new PullRequestReference(repository, pullRequest), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<PullRequestReference> opened => (opened.Value.Number, null),
            Error error => (null, error.Message),
            Failure { Error: var error } => (null, error.Message),
        };
}
