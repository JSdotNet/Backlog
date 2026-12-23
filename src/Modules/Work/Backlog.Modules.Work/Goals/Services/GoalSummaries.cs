using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// Counts each goal's items from the current state of its work (<see cref="GoalItems"/>), for the
/// goals a query read through <see cref="IGoalReads"/>: one read of Tasks and one of the pull
/// requests for every goal at once, so a list of ten goals asks each owner once. Nothing read is
/// kept. Shared by <c>ListGoals</c> and <c>list_goals</c>, so both count alike.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.goal.md#goal-progress. <see cref="CountAsync"/> is
/// virtual so tests can hand in fixed progress, as <see cref="GoalTasks.ReadAsync"/> is.</remarks>
public class GoalSummaries(GoalTasks tasks, IGoalPullRequestReader pullRequests)
{
    /// <summary>Each of <paramref name="all"/> with its progress, in the order given; the items
    /// done inside <paramref name="window"/> counted beside it when one is given.</summary>
    public virtual async Task<IReadOnlyList<ListGoals.Summary>> CountAsync(
        IReadOnlyList<GoalDto> all,
        DayWindow? window,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(all);
        if (all.Count == 0) return [];

        IReadOnlyList<GoalsTaskDto> read = all.Any(goal => goal.Attachments.Any(attachment => attachment.Item.Kind != GoalAttachmentKind.PullRequest))
            ? await tasks.ReadAsync(GoalItems.TaskQuery(all), cancellationToken).ConfigureAwait(false)
            : [];

        var counted = all.ToDictionary(goal => goal.Id, goal => GoalItems.TasksOf(goal, all, read));
        var asked = all.SelectMany(goal => GoalItems.PullRequestsOf(goal, counted[goal.Id]))
            .DistinctBy(pull => $"{pull.Repository}#{pull.Number}", StringComparer.OrdinalIgnoreCase)
            .ToList();

        IReadOnlyList<LinkedPullRequestDto> answers = asked.Count == 0
            ? []
            : [.. (await pullRequests.ReadAsync(asked, cancellationToken).ConfigureAwait(false)).Select(LinkedPullRequestDto.Of)];

        return
        [
            .. all.Select(goal => new ListGoals.Summary(
                goal,
                GoalItems.Count(GoalItems.Items(goal, all, read, answers), window?.First, window?.Last)))
        ];
    }
}
