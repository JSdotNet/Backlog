using System.Globalization;

using Backlog.Modules.Events.Contracts;

namespace Backlog.Modules.Events.Mcp;

/// <summary>The event <c>add_knowledge_event</c> added. <paramref name="Start"/> and
/// <paramref name="End"/> are ISO 8601 as the tool reads them: <c>yyyy-MM-dd</c>, or with the
/// time and its offset; null when the event has none.</summary>
public sealed record KnowledgeEventPayload(
    Guid Id,
    string Title,
    string State,
    string? Series,
    string? Start,
    string? End,
    string? DateSource)
{
    internal static KnowledgeEventPayload From(KnowledgeEventDto e) => new(
        e.Id,
        e.Title,
        e.State.ToString(),
        e.Series?.Name,
        Iso(e.Start),
        Iso(e.End),
        e.DateSource?.ToString());

    /// <summary>A date as <c>add_knowledge_event</c> reads one: the day, then the time with its
    /// offset when there is one, seconds only when they are not zero.</summary>
    internal static string? Iso(EventDateDto? date)
    {
        if (date is null) return null;

        var day = date.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (date.Time is not { } time) return day;

        var clock = time.ToString(time.Second == 0 ? "HH:mm" : "HH:mm:ss", CultureInfo.InvariantCulture);
        var offset = date.UtcOffset is { } utc
            ? (utc < TimeSpan.Zero ? "-" : "+") + utc.Duration().ToString(@"hh\:mm", CultureInfo.InvariantCulture)
            : string.Empty;

        return $"{day}T{clock}{offset}";
    }
}
