namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>
/// What a move asks of an impediment: the state it should move to, and who it is with at that
/// step. The command that carries the move implements it, so the impediment takes the command
/// itself; the day is the clock's, passed beside it.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/work/domain.impediment.invariants.md#impediment</remarks>
public interface IMoveImpedimentSpec
{
    /// <summary>The state to move to, along the state order (<see cref="ImpedimentMoves"/>).</summary>
    ImpedimentState State { get; }

    /// <summary>Who it is with at that step, in words, or null.</summary>
    string? With { get; }
}
