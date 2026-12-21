using System.Globalization;

using Backlog.Modules.Events.Contracts;

namespace Backlog.Modules.Events.Mcp;

/// <summary>What <c>add_knowledge_event</c> reads out of the text arguments a model sends: dates, a ticket
/// word, a place and a cost, in the module's terms, or the refusal a word that reads as none of them gets.</summary>
internal static class EventToolArguments
{
    private static readonly string[] DateTimeWithOffset =
    [
        "yyyy-MM-dd'T'HH:mmzzz",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm'Z'",
        "yyyy-MM-dd'T'HH:mm:ss'Z'"
    ];

    private static readonly string[] DateTimeWithoutOffset = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];

    /// <summary>
    /// A date as ISO 8601: a day alone; a day and a time with its offset, or <c>Z</c>; or a day and
    /// a time with none, which gets <paramref name="zone"/>'s offset for that day, as the editor's
    /// time field does (<c>EventPresentation.DayOf</c>, in the pane's UI project, which this
    /// adapter may not reference). Null for no text; <c>events.date_unreadable</c> for any other.
    /// </summary>
    internal static Result<EventDateDto?> ReadDate(string? text, string argument, TimeZoneInfo zone)
    {
        if (string.IsNullOrWhiteSpace(text)) return Result.Success<EventDateDto?>(null);

        var trimmed = text.Trim();
        var invariant = CultureInfo.InvariantCulture;

        if (DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", invariant, DateTimeStyles.None, out var day))
            return Result.Success<EventDateDto?>(new EventDateDto(day));

        if (DateTimeOffset.TryParseExact(trimmed, DateTimeWithOffset, invariant, DateTimeStyles.AssumeUniversal, out var at))
            return Result.Success<EventDateDto?>(new EventDateDto(DateOnly.FromDateTime(at.DateTime), TimeOnly.FromDateTime(at.DateTime), at.Offset));

        if (DateTime.TryParseExact(trimmed, DateTimeWithoutOffset, invariant, DateTimeStyles.None, out var local))
            return Result.Success<EventDateDto?>(new EventDateDto(DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local), zone.GetUtcOffset(local)));

        return Result.Failure<EventDateDto?>(Error.Validation(
            "events.date_unreadable",
            $"{argument} '{text}' is no ISO 8601 date: yyyy-MM-dd, or yyyy-MM-ddTHH:mm with or without an offset."));
    }

    /// <summary>A ticket word without regard to case, <c>_</c>, <c>-</c> or spaces: not_bought,
    /// bought, not_needed. Null for no word; <c>events.unknown_ticket</c> for any other.</summary>
    internal static Result<TicketState?> ReadTicket(string? word)
    {
        if (string.IsNullOrWhiteSpace(word)) return Result.Success<TicketState?>(null);

        var joined = string.Concat(word.Where(c => c is not ('_' or '-' or ' ')));

        return !int.TryParse(joined, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            && Enum.TryParse<TicketState>(joined, ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            ? Result.Success<TicketState?>(parsed)
            : Result.Failure<TicketState?>(Error.Validation(
                "events.unknown_ticket",
                $"'{word}' is no ticket state: not_bought, bought, or not_needed."));
    }

    /// <summary>Online, a venue, both — handed on for the module's <c>events.knowledge-event.place-is-venue-or-online</c> — or null
    /// for neither.</summary>
    internal static PlaceDto? PlaceOf(bool? online, string? venue) =>
        online is true || !string.IsNullOrWhiteSpace(venue)
            ? new PlaceDto(string.IsNullOrWhiteSpace(venue) ? null : venue, online is true)
            : null;

    /// <summary>An amount and its currency. An amount with no currency is handed on for the
    /// module's <c>events.knowledge-event.cost-not-negative-with-currency</c>; a currency with no amount is no cost a request can carry,
    /// so it is refused here in the module's words.</summary>
    internal static Result<CostDto?> CostOf(decimal? amount, string? currency)
    {
        if (amount is { } value) return Result.Success<CostDto?>(new CostDto(value, currency ?? string.Empty));

        return string.IsNullOrWhiteSpace(currency)
            ? Result.Success<CostDto?>(null)
            : Result.Failure<CostDto?>(EventsErrors.CostInvalid("A cost names its amount."));
    }
}
