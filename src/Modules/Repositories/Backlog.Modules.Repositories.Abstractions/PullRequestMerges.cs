using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Repositories.Abstractions;

/// <summary>
/// The one merge act a pull request is offered, whichever screen offers it: the pull
/// requests list, or a task's row. One vocabulary for both, because both are asking the
/// same question of the same status (local ADR 0042).
/// </summary>
public enum PullRequestMergeChoice
{
    /// <summary>GitHub reports it mergeable now, and refuses to queue auto-merge in
    /// that state.</summary>
    Now,

    /// <summary>Hand it to GitHub's native auto-merge, which merges it once its
    /// checks and other requirements pass.</summary>
    WhenReady,

    /// <summary>Withdraw the auto-merge request GitHub is already holding.</summary>
    CancelAutoMerge
}

/// <summary>
/// Which merge a pull request is offered — the rule the pull requests list and a task's
/// row share, so the two never offer different merges for one pull request.
/// </summary>
public static class PullRequestMerges
{
    /// <summary>
    /// The merge offered, or null for none: none when not open, a draft, in conflict or stacked on
    /// another; withdraw when held for auto-merge, whatever else holds; merge now when mergeable,
    /// since GitHub refuses to queue auto-merge then; otherwise merge when ready.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/domain.md#readiness-verdict</remarks>
    public static PullRequestMergeChoice? For(PullRequestStatus pull)
    {
        ArgumentNullException.ThrowIfNull(pull);

        return !pull.IsOpen ? null
            : pull.AutoMergeEnabled ? PullRequestMergeChoice.CancelAutoMerge
            : pull.IsDraft || pull.HasConflicts || pull.StackParent is not null ? null
            : pull.MergeReady ? PullRequestMergeChoice.Now
            : PullRequestMergeChoice.WhenReady;
    }
}
