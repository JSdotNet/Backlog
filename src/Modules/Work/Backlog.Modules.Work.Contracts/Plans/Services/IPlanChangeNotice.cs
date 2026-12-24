namespace Backlog.Modules.Work.Contracts.Plans.Services;

/// <summary>
/// The notice a plan screen reads again on: raised after the plan was stored on this machine,
/// whoever stored it — a person's change, an import, the keep-up projection or a repository alias
/// move, once the command that changed it commits, or a copy the sync took from another device
/// (<see cref="IRoadmapReplication.ApplyAsync"/>). A refused change stored nothing and raises
/// nothing. It carries nothing, and it may arrive on any thread.
/// </summary>
/// <remarks>Raised by the module alone, never by a store, a tool or another context (local ADR 0085 §8).
/// One for the whole host, so a listener in one scope hears a write made through another.</remarks>
public interface IPlanChangeNotice
{
    /// <summary>Raised after the plan was stored.</summary>
    event Action? Changed;
}
