using Backlog.Modules.Repositories.Contracts;
using Backlog.UI.Components.Goals;

using PullRequestStatus = Backlog.Modules.Repositories.Contracts.DataTransferObjects.PullRequestStatus;

namespace Backlog.Modules.Repositories.UI.PullRequests;

/// <summary>
/// An open pull request as its status line draws it
/// (<c>.devbook/domain/work/features.goals.md#pull-request-status</c>): checks as
/// <c>passed/total</c> from the head commit's counts, approvals as
/// <c>received/required</c> against what its base branch's rules ask, and "your review"
/// where a pending request names the person the repository is read as. The required total is
/// a verdict only where the rules were read
/// (<see cref="Backlog.Modules.Repositories.Contracts.DataTransferObjects.PullRequestApprovals.RequiredRead"/>).
/// Shared so the pane's row and a task's work-link card draw the same marks.
/// </summary>
public static class PullRequestStatusLines
{
    /// <summary>The status line of a pull request Repositories reported.</summary>
    public static PullRequestStatusModel Of(PullRequestStatus pull)
    {
        ArgumentNullException.ThrowIfNull(pull);

        return new PullRequestStatusModel(
            pull.Number,
            pull.State switch
            {
                PullRequestState.Merged => "merged",
                PullRequestState.Closed => "closed",
                PullRequestState.Draft => "draft",
                PullRequestState.Open => "open"
            },
            pull.CheckCounts is { } counts ? new PullRequestChecks(counts.Passed, counts.Failed, counts.Pending) : null,
            new PullRequestApprovals(pull.Approvals.Approvals, pull.Approvals.Required, pull.Approvals.RequiredRead),
            pull.Title,
            pull.Url,
            pull.ViewerReviewRequested);
    }
}
