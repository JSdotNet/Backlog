namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>GetGoal</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>GetGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetGoal
{
    /// <summary>One goal by its id; refused for a goal that is not there (<c>work.goal_not_found</c>).</summary>
    public sealed record Query(Guid GoalId);
}
