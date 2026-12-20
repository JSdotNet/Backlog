namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>The pull request a branch opened, in Work's words: which one it is and
/// where it stands.</summary>
/// <param name="Key">The pull request, by repository and number.</param>
/// <param name="State">Where it stands, as a task row's linked pull request reads.</param>
public sealed record BranchPullRequest(LinkedPullRequestKey Key, LinkedPullRequest State);

/// <summary>
/// The pull request whose head is a branch — a plan's <c>plan/&lt;name&gt;</c> branch, so
/// the Plans view's heading can say where the plan's own pull request stands.
/// <para>
/// A port on Work's surface answered by an adapter over Repositories' contract (local ADR
/// 0102 §11), beside <see cref="ILinkedPullRequestStates"/>: the task list may not name
/// that module, and the read goes through its one cache. A host that composes no
/// Repositories answers nothing.
/// </para>
/// </summary>
public interface IBranchPullRequests
{
    /// <summary>
    /// The pull request whose head is <paramref name="headBranch"/>: the newest open or
    /// draft one, else the newest merged within the recently merged window; null when
    /// neither list holds one. One closed without merging is not listed anywhere, so it
    /// reads as none. Never throws but for cancellation.
    /// </summary>
    /// <param name="headBranch">The head branch, compared without regard to case.</param>
    /// <param name="repositories">The repositories to look in, by <c>owner/name</c>, or
    /// every active one when null.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    Task<BranchPullRequest?> OfHeadBranchAsync(
        string headBranch,
        IReadOnlyCollection<string>? repositories = null,
        CancellationToken cancellationToken = default);

    /// <summary>Raised once a merge act — from anywhere, the Pull requests pane included —
    /// has been read again, so a reader asks again. Raised on whatever thread that read
    /// landed on.</summary>
    event Action? Changed;
}
