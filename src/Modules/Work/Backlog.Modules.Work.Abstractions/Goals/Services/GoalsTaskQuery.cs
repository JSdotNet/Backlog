namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>What a goals reading asks Work's tasks for: the tasks with one of its ids, every
/// task under one of its plan tags in one of its repositories, finished or not, and every task
/// completed or due in its ranges, in any repository. Each task once; an id no live task has is
/// left out. Plan tags (less the <c>+</c>) and repository aliases compare without regard to case.</summary>
/// <param name="AnyRepository">Whether a plan tag brings in its tasks in every repository, as a goal's attached plan counts them (.devbook/domain/work/domain.goal.md#goal-attachment).</param>
/// <param name="CompletedFrom">With <paramref name="CompletedThrough"/>, also selects every task completed in that range, both days included.</param>
/// <param name="CompletedThrough">The last completion day selected; see <paramref name="CompletedFrom"/>.</param>
/// <param name="DueFrom">With <paramref name="DueThrough"/>, also selects every task due in that range, both days included.</param>
/// <param name="DueThrough">The last due day selected; see <paramref name="DueFrom"/>.</param>
public sealed record GoalsTaskQuery(
    IReadOnlyCollection<Guid> TaskIds,
    IReadOnlyCollection<string> PlanTags,
    IReadOnlyCollection<string> RepositoryAliases,
    bool AnyRepository = false,
    DateOnly? CompletedFrom = null,
    DateOnly? CompletedThrough = null,
    DateOnly? DueFrom = null,
    DateOnly? DueThrough = null)
{
    /// <summary>Whether <paramref name="completedOn"/> falls in the completion range, when one is given.</summary>
    public bool CompletedInRange(DateOnly? completedOn) =>
        CompletedFrom is { } from && CompletedThrough is { } through && completedOn is { } on && on >= from && on <= through;

    /// <summary>Whether <paramref name="dueOn"/> falls in the due range, when one is given.</summary>
    public bool DueInRange(DateOnly? dueOn) =>
        DueFrom is { } from && DueThrough is { } through && dueOn is { } on && on >= from && on <= through;
}
