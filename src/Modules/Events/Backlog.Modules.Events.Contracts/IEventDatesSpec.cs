namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// What a change of an event's dates asks: the start, the end, and where they came from, or none of the
/// three to clear them. The command that carries the change implements it, so the event takes the command
/// itself and nothing is unpacked between them (local ADR 0085 §7).
/// </summary>
/// <remarks>Term: .devbook/domain/events/domain.md#event-date</remarks>
public interface IEventDatesSpec
{
    /// <summary>The first day, with its time and offset when known, or null.</summary>
    EventDateDto? Start { get; }

    /// <summary>The last day, or null: a start with no end lasts its start day.</summary>
    EventDateDto? End { get; }

    /// <summary>Where the dates came from — typed, or read from the event page — or null with no dates.</summary>
    DateSource? Source { get; }
}
