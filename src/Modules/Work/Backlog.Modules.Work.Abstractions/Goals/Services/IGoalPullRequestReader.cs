using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>
/// The state, merge day, checks and approvals of the pull requests goals count and
/// attached tasks link (<c>.devbook/domain/work/features.goals.md#pull-request-status</c>).
/// <para>
/// Read by repository and number through Repositories' contract (local ADR 0102 §11). With no
/// adapter registered, every pull request reads <see cref="LinkedPullRequestState.Unknown"/>
/// with no checks and no approvals, so a task is done by its status alone.
/// </para>
/// </summary>
public interface IGoalPullRequestReader
{
    /// <summary>One answer per pull request asked about, in the same order, carrying the
    /// caller's own spelling of the repository and number.</summary>
    Task<IReadOnlyList<GoalPullRequestDto>> ReadAsync(
        IReadOnlyList<PullRequestRefDto> pullRequests,
        CancellationToken cancellationToken = default);
}
