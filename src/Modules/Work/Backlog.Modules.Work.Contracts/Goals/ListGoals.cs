using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>ListGoals</c> use case's request and answer, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>ListGoalsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListGoals
{
    /// <summary>
    /// Every goal, in the person's order (<see cref="GoalOrder"/>) — the order they were set in
    /// until the person moves one — each with its <see cref="GoalProgressDto"/> read from the
    /// current state of its work. <see cref="GoalProgressDto.DoneInWindow"/> counts the items
    /// done from <paramref name="WindowStart"/> to <paramref name="WindowEnd"/>, both days
    /// included, and is 0 without a window.
    /// </summary>
    public sealed record Query(DateOnly? WindowStart = null, DateOnly? WindowEnd = null);

    /// <summary>A goal with its progress, as the goals list gives it.</summary>
    public sealed record Summary(GoalDto Goal, GoalProgressDto Progress);
}
