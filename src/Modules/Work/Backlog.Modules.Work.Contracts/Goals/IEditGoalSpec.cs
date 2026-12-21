namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>
/// What an edit asks of a goal: its title, its outcome and its due date, all three replaced as
/// one change. The command that carries the edit implements it, so the goal takes the command
/// itself and nothing is unpacked between them.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/work/domain.goal.invariants.md#goal</remarks>
public interface IEditGoalSpec
{
    /// <summary>The new title; refused when blank (<c>work.goal.has-a-title</c>).</summary>
    string? Title { get; }

    /// <summary>The new outcome, one line, or null or blank to clear it (<c>work.goal.outcome-is-one-line</c>).</summary>
    string? Outcome { get; }

    /// <summary>The new due date, or null to clear it.</summary>
    DateOnly? DueDate { get; }
}
