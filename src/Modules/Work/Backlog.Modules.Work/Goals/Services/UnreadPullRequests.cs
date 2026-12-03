using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The module's own answer to <see cref="IGoalPullRequestReader"/> until a host
/// registers one that reads GitHub: every pull request
/// <see cref="Abstractions.Goals.LinkedPullRequestState.Unknown"/>, with no checks, no
/// approvals and no author. A task is then done by its status alone.
/// </summary>
public sealed class UnreadPullRequests : IGoalPullRequestReader
{
    public Task<IReadOnlyList<GoalPullRequestDto>> ReadAsync(
        IReadOnlyList<PullRequestRefDto> pullRequests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pullRequests);
        return Task.FromResult<IReadOnlyList<GoalPullRequestDto>>([.. pullRequests.Select(GoalPullRequestDto.Unread)]);
    }
}
