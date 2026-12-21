using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>CreateGoal</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>CreateGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateGoal
{
    /// <summary>Sets a new goal, holding nothing yet, with or without a due date
    /// (<c>.devbook/domain/work/features.goals.md#setting-a-goal</c>). Refused without a title
    /// (<c>work.goal.has-a-title</c>), or with an outcome of more than one line
    /// (<c>work.goal.outcome-is-one-line</c>).</summary>
    /// <param name="Outcome">One line, or null or blank for none.</param>
    /// <param name="DueDate">The due date, or null for none.</param>
    public sealed record Command(string Title, string? Outcome, DateOnly? DueDate);

    /// <summary>The goal as it was set.</summary>
    public sealed record Response(GoalDto Goal);
}
