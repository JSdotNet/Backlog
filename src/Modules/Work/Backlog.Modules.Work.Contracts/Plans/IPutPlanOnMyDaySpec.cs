namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>
/// Which plan goes on which day's My Day, or comes off it (local ADR 0097 §15). The command that
/// carries the choice implements it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/work/domain.invariants.md#invariant-every-item-carrying-the-tag-takes-the-date</remarks>
public interface IPutPlanOnMyDaySpec
{
    /// <summary>The plan tag, its <c>+</c> optional.</summary>
    string Tag { get; }

    /// <summary>The day picked for, or null to take the plan off My Day.</summary>
    DateOnly? On { get; }
}
