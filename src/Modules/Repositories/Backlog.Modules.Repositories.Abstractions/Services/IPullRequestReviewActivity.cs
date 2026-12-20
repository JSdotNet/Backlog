using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Repositories.Abstractions.Services;

/// <summary>
/// When someone the repository trusts last said something on a pull request — a review that
/// comments or asks for changes, a comment on its lines or its conversation — which a ship flow
/// reads as a review comment to answer. Only who spoke and when crosses this port, never the words.
/// </summary>
/// <remarks>Trusted: write, maintain or admin from the collaborator permission endpoint, never
/// <c>authorAssociation</c>, and never a bot (local ADR 0094 §2).</remarks>
public interface IPullRequestReviewActivity
{
    /// <summary>
    /// The latest moment after <paramref name="after"/> that a trusted author said something on
    /// <paramref name="pullRequest"/>, or null when none did, the repository is not registered,
    /// or GitHub could not be read — so an outage raises no event.
    /// </summary>
    Task<DateTimeOffset?> LatestTrustedAsync(
        PullRequestReference pullRequest,
        DateTimeOffset after,
        CancellationToken cancellationToken = default);
}
