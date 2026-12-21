using Backlog.Modules.Events.Contracts.DataTransferObjects;

namespace Backlog.Modules.Events;

/// <summary>
/// The read side the events read contract projects through (local ADR 0085 §6): the decided events as stored
/// columns and documents, never an aggregate loaded to be read. Answered over <c>backlog.db</c> in
/// <c>Storage/</c>.
/// </summary>
public interface IKnowledgeEventReads
{
    /// <summary>
    /// Every decided event — Considering, Going, Attended or Harvested — not removed, in the order the events
    /// were first saved, as <see cref="Contracts.ListDecidedEvents"/> answers it: the days, the venue, whether
    /// it is online, the key dates in the event's order, and the address on one line (street, then postcode
    /// and town, then country, each part that is there).
    /// </summary>
    Task<IReadOnlyList<DecidedEventDto>> ListDecidedAsync(CancellationToken cancellationToken = default);
}
