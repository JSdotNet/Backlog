namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>MoveGoal</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>MoveGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class MoveGoal
{
    /// <summary>Puts the goal at <paramref name="ToIndex"/> in the person's order — counted
    /// among the goals <see cref="ListGoals"/> lists, clamped to them — so the order travels.
    /// Nothing the goal holds changes, and a goal moved to the place it holds writes nothing.
    /// Refused for a goal that is not there (<c>work.goal_not_found</c>).</summary>
    public sealed record Command(Guid GoalId, int ToIndex);
}
