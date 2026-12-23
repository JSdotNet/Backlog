namespace Backlog.Modules.Work.Contracts.Goals.Services;

/// <summary>
/// The notice a goal screen reads again on: raised after a goal was stored on this machine,
/// whoever stored it — a person's change or an agent's, once the command that changed it
/// commits, or a copy the sync took from another device (<see cref="IGoalReplication.ApplyAsync"/>).
/// A refused change stored nothing and raises nothing. It names no goal and carries nothing,
/// and it may arrive on any thread.
/// </summary>
/// <remarks>Raised by the module alone, never by a store, a tool or another context (local ADR 0085 §8).</remarks>
public interface IGoalChangeNotice
{
    /// <summary>Raised after a goal was stored.</summary>
    event Action? Changed;
}
