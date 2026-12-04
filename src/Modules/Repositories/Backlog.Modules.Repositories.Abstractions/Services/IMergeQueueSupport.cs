using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Repositories.Abstractions.Services;

/// <summary>What a branch's newest commit says about its checks, in the four answers the merge
/// queue acts on (local ADR 0079 §7).</summary>
public enum BranchCheckState
{
    /// <summary>The branch could not be read, or its head has no checks at all.</summary>
    Unknown = 0,

    /// <summary>A check on the head is still running or expected.</summary>
    Pending = 1,

    /// <summary>Every check on the head passed.</summary>
    Passing = 2,

    /// <summary>A check on the head failed or errored.</summary>
    Failing = 3,
}

/// <summary>A branch's head commit and what its checks say.</summary>
/// <param name="Head">The head commit, or null where the read did not carry it.</param>
/// <param name="State">The checks on that head.</param>
public sealed record BranchChecks(string? Head, BranchCheckState State)
{
    /// <summary>The answer when the branch could not be read.</summary>
    public static BranchChecks Unknown { get; } = new(null, BranchCheckState.Unknown);
}

/// <summary>
/// The checks on a branch's newest commit — what the merge queue watches on a target branch for
/// two hours after each merge (local ADR 0079 §7). Repositories owns it, beside the pull
/// request's own checks (local ADR 0042). Never throws for GitHub's sake: an outage answers
/// <see cref="BranchChecks.Unknown"/>, which turns nothing red.
/// </summary>
public interface IBranchChecks
{
    /// <summary>The checks on <paramref name="branch"/>'s head in <paramref name="repository"/>,
    /// by <c>owner/name</c>.</summary>
    Task<BranchChecks> ReadAsync(string repository, string branch, CancellationToken cancellationToken = default);
}

/// <summary>
/// Opens the pull request that reverts a merged one, as GitHub's own Revert button does, so the
/// merge queue can undo a merge that turned its target red or that the person asked to revert
/// (local ADR 0079 §7). The revert is merged afterwards through <see cref="IPullRequests.MergeAsync"/>
/// like any other pull request.
/// </summary>
public interface IPullRequestReverts
{
    /// <summary>
    /// Opens a pull request reverting <paramref name="pullRequest"/> into the branch it merged
    /// into, and answers the new one. A refusal is a failed result worded for a person; nothing
    /// throws for GitHub's sake.
    /// </summary>
    Task<Result<PullRequestReference>> OpenRevertAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default);
}
