namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>
/// Where a drag or a keyboard move puts a Roadmap Item: its new window, and the lane it lands in
/// when it moved rows. The command that carries the move implements it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-hand-move-hands-the-window-to-the-person</remarks>
public interface IRescheduleItemSpec
{
    /// <summary>The window's first day, inclusive.</summary>
    DateOnly Start { get; }

    /// <summary>The window's last day, inclusive; refused when before <see cref="Start"/>.</summary>
    DateOnly End { get; }

    /// <summary>The lane it lands in, or null to leave it filed where it is.</summary>
    string? Lane { get; }
}
