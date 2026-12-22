using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;

namespace Backlog.Modules.Events;

/// <summary>
/// The read side the events' queries project through (local ADR 0085 §6): the decided events as stored
/// columns and documents, and the pane's list as the store reads its rows, never an aggregate handed to a
/// reader. Answered over <c>backlog.db</c> in <c>Storage/</c>.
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

    /// <summary>
    /// Every event not removed, in the order the events were first saved, as the pane's list reads each:
    /// its title, state, series, days and place. <see cref="Contracts.ListKnowledgeEvents"/> sorts them into
    /// its sections and numbers the map from these.
    /// </summary>
    Task<IReadOnlyList<ListedKnowledgeEvent>> ListListedAsync(CancellationToken cancellationToken = default);
}

/// <summary>One event as the pane's list is worked out from: the summary's fields, with the series as its id
/// for the list to name.</summary>
public sealed record ListedKnowledgeEvent(
    Guid Id,
    string Title,
    KnowledgeEventState State,
    Guid? Series,
    EventDateDto? Start,
    EventDateDto? End,
    PlaceDto? Place);
