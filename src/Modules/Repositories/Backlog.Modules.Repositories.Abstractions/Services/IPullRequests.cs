using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Repositories.Abstractions.Services;

/// <summary>
/// Repositories' one contract for pull-request state: every reader reads pull requests through
/// it and every act goes through it, so one pull request is read once and answers the same
/// everywhere. Behind it is one cache on the terms of local ADR 0102 §10; an archived repository
/// is never read (local ADR 0102). Nothing here throws for GitHub's sake: a refused repository is
/// a <see cref="RepositoryReadFailure"/> beside the others' answers, and a refused act a failed
/// <see cref="Result"/> worded for a person. Cancellation still throws.
/// </summary>
public interface IPullRequests
{
    /// <summary>At least one repository is registered, so there is anything to read.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// The open and draft pull requests of <paramref name="repositories"/>, by
    /// <c>owner/name</c>, or of every active repository when null — newest update first,
    /// each with its <see cref="PullRequestStatus.StackParent"/> set. An archived
    /// repository is skipped with no failure. Each row also answers a later
    /// <see cref="ReadAsync"/> of its number.
    /// </summary>
    Task<PullRequestListing> ListOpenAsync(
        IReadOnlyCollection<string>? repositories = null,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>The pull requests merged within the recently merged window, newest merge
    /// first, of <paramref name="repositories"/> or of every active repository when
    /// null.</summary>
    Task<MergedPullRequestListing> ListMergedAsync(
        IReadOnlyCollection<string>? repositories = null,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The pull requests <paramref name="pullRequests"/> name, in any state, in the order
    /// asked. One whose repository answered without it is absent with no failure. An
    /// archived repository's are answered from what is kept, and nothing is read for
    /// them.
    /// </summary>
    Task<PullRequestListing> ReadAsync(
        IReadOnlyCollection<PullRequestReference> pullRequests,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>What is kept for <paramref name="pullRequests"/>, however old — in memory,
    /// or remembered across a restart — reading nothing. What a first frame, and a
    /// reader with GitHub out of reach, draws.</summary>
    PullRequestListing Kept(IReadOnlyCollection<PullRequestReference> pullRequests);

    /// <summary>Merges the pull request now.</summary>
    Task<Result> MergeAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default);

    /// <summary>Hands the pull request to GitHub's auto-merge, or withdraws that request.</summary>
    Task<Result> SetAutoMergeAsync(PullRequestReference pullRequest, bool enable, CancellationToken cancellationToken = default);

    /// <summary>Brings the pull request's branch up to date with its base.</summary>
    Task<Result> UpdateBranchAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default);

    /// <summary>Takes a draft out of draft.</summary>
    Task<Result> MarkReadyForReviewAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default);

    /// <summary>Runs the failed GitHub Actions runs behind the head commit's failed checks
    /// again, each once and all of them; a partial refusal says how many went through.</summary>
    Task<Result> RerunFailedAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default);

    /// <summary>
    /// Raised after a command has acted and its repository has been read again — whether
    /// the act went through or was refused — on whatever thread the re-read landed on.
    /// Every command above acts on the status kept for the pull request, reading it
    /// first when none is, and fails with no GitHub call for an archived repository.
    /// </summary>
    event Action<PullRequestsChanged>? Changed;
}
