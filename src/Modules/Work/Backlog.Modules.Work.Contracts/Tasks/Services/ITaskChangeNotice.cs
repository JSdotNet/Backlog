namespace Backlog.Modules.Work.Contracts.Tasks.Services;

/// <summary>
/// The notice a reader of tasks reads again on: raised once per command after tasks were stored on
/// this machine, whoever stored them — a person, an agent, a linked-task sync or a restore. A
/// refused change raises nothing, and neither does a copy the sync took from another device. It
/// carries nothing, and it may arrive on any thread.
/// </summary>
/// <remarks>Raised by the module alone, never by a store, a tool or another context (local ADR 0085 §8).
/// One for the whole host, so a listener in one scope hears a write made through another.</remarks>
public interface ITaskChangeNotice
{
    /// <summary>Raised after a task was written on this machine.</summary>
    event Action? Changed;
}
