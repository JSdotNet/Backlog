namespace Backlog.Modules.Work.Contracts.Goals.Services;

/// <summary>
/// The notice an impediment screen reads again on: raised after an impediment was stored on
/// this machine, whoever stored it — a person's change, an agent's, or a copy the sync took
/// from another device. It names no impediment and carries nothing, and it may arrive on any
/// thread.
/// </summary>
/// <remarks>Raised by the module alone, after the save, never by a store, a tool or another
/// context (local ADR 0085 §8).</remarks>
public interface IImpedimentChangeNotice
{
    /// <summary>Raised after an impediment was stored.</summary>
    event Action? Changed;
}
