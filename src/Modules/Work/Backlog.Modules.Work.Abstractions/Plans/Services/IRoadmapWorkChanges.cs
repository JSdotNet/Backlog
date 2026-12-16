namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>
/// Says that the backlog work the roadmap draws may have changed underneath it: a backlog
/// entry an item gathers was written. A signal with no payload; the listener reads what
/// changed through its own ports.
/// </summary>
/// <remarks>A task write is no plan write, so <see cref="IRoadmapPlanning.Changed"/> alone
/// would leave the band stale until reloaded.</remarks>
public interface IRoadmapWorkChanges
{
    /// <summary>Raised after a change, on whatever thread made it.</summary>
    event Action? Changed;
}
