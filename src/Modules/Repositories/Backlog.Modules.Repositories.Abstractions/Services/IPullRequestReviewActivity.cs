using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Repositories.Abstractions.Services;

/// <summary>
/// When someone the repository trusts last said something on a pull request — a review that
/// comments or asks for changes, a comment on its lines or on its conversation — which a
/// ship flow reads as a review comment to answer (local ADR 0079 §6). Repositories owns it,
/// beside the pull request's state (local ADR 0042).
/// <para>
/// <b>Trusted</b> is devbook's rule for a ship block: an author with <c>write</c>,
/// <c>maintain</c> or <c>admin</c> permission on the repository, read from the collaborator
/// permission endpoint, never from <c>authorAssociation</c>. A bot account never counts. Only
/// who spoke and when is read: no comment's words cross this port.
/// </para>
/// </summary>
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
