namespace Backlog.Modules.Work.Abstractions.Goals.Services;

/// <summary>What a reading asks Work's tasks for (<c>.devbook/domain/work/domain.goal.md#goal</c>),
/// answered in process by the module's own task read: the tasks with one of its ids, in
/// whatever repository, and every task filed under one of its plan tags in one of its
/// repositories, finished or not — and, in any repository, every task completed in its
/// completion range or due in its due range. Each task once; an id no live task has is
/// left out. Plan tags are compared without the
/// <c>+</c> sigil and without regard to case; so are repository aliases.</summary>
/// <param name="AnyRepository">Whether a plan tag brings in its tasks in every repository,
/// <paramref name="RepositoryAliases"/> aside — how a goal's attached plan counts its
/// entries (<c>.devbook/domain/work/domain.goal.md#goal-attachment</c>).</param>
/// <param name="CompletedFrom">With <paramref name="CompletedThrough"/>, also selects every
/// task completed from the one day through the other, both included, in any repository.</param>
/// <param name="CompletedThrough">The last completion day selected; see <paramref name="CompletedFrom"/>.</param>
/// <param name="DueFrom">With <paramref name="DueThrough"/>, also selects every task due from
/// the one day through the other, both included, in any repository — what Planned reads the
/// work due in the next window from.</param>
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
