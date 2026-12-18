namespace Backlog.Modules.Events.Abstractions.DataTransferObjects;

/// <summary>One decided knowledge event as another context reads it: its days, place and key dates.</summary>
/// <remarks>Term: .devbook/domain/events/domain.md#knowledge-event</remarks>
/// <param name="Start">The first day, or null while the dates are unknown.</param>
/// <param name="End">The last day, or null: a start with no end lasts its start day.</param>
/// <param name="Venue">The venue's name, or null when online, unplaced, or held at an address alone.</param>
/// <param name="Online">Whether it happens online rather than at a venue.</param>
/// <param name="KeyDates">The dates that matter before it, in the event's order.</param>
/// <param name="Address">The address on one line (street, postcode and town, country), or null.</param>
public sealed record DecidedEventDto(
    Guid Id,
    string Title,
    KnowledgeEventState State,
    DateOnly? Start,
    DateOnly? End,
    string? Venue,
    bool Online,
    IReadOnlyList<KeyDateDto> KeyDates,
    string? Address = null);
