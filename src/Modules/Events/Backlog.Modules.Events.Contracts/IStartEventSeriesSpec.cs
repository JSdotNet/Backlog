namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// What a new event series is made from: its name, its organiser and its page. The command that starts one
/// implements it, so the series takes the command itself (local ADR 0085 §7).
/// </summary>
/// <remarks>Term: .devbook/domain/events/domain.md#event-series</remarks>
public interface IStartEventSeriesSpec
{
    /// <summary>The series' name; a blank one is refused.</summary>
    string Name { get; }

    /// <summary>Who runs the series, in free text, or null.</summary>
    string? Organiser { get; }

    /// <summary>The series' page, or null.</summary>
    string? Link { get; }
}
