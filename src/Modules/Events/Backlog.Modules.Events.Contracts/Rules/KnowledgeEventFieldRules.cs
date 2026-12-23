using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Events.Contracts.Rules;

/// <summary>
/// The knowledge event rules that judge what a command carries and need no event (local ADR 0079):
/// the event and its value objects enforce them, and the commands ask them before an event is
/// loaded (local ADR 0085 §12). Published here because a command's rule adapter sees this assembly
/// and never the aggregate.
/// </summary>
/// <remarks>Rule: .devbook/domain/events/domain.invariants.md#knowledge-event</remarks>
public static class KnowledgeEventFieldRules
{
    private const string PlaceInvalid = "A place is a venue or online, never both and never neither.";

    /// <summary>A knowledge event has a title that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> HasATitle = Rule.Guard<string>(
        "events.knowledge-event.has-a-title",
        title => title.Length > 0,
        "A knowledge event needs a title.");

    /// <summary>An end is on or after the start's day, and an end needs a start; times on one day are not compared.</summary>
    public static readonly Guard<(DateOnly? Start, DateOnly? End)> EndNotBeforeStart =
        Rule.Guard<(DateOnly? Start, DateOnly? End)>(
            "events.knowledge-event.end-not-before-start",
            dates => dates.End is null || (dates.Start is not null && dates.End >= dates.Start),
            "An event ends on or after its start, and an end needs a start.");

    /// <summary>A time of day carries its UTC offset; an offset with no time is kept.</summary>
    public static readonly Guard<(TimeOnly? Time, TimeSpan? UtcOffset)> TimeCarriesItsOffset =
        Rule.Guard<(TimeOnly? Time, TimeSpan? UtcOffset)>(
            "events.knowledge-event.time-carries-its-offset",
            moment => moment.Time is null || moment.UtcOffset is not null,
            "A time of day carries its UTC offset.");

    /// <summary>A place is in person, with a venue name or an address or both, or online with no
    /// venue name: never both and never neither. A blank venue name counts as none.</summary>
    public static readonly Guard<(string? Venue, bool Online, bool HasAddress)> VenueOrOnline =
        Rule.Guard<(string? Venue, bool Online, bool HasAddress)>(
            "events.knowledge-event.place-is-venue-or-online",
            place => place.Online ? place.Venue is null : place.Venue is not null || place.HasAddress,
            PlaceInvalid);

    /// <summary>An online place carries no address, no address lookup and no map point.</summary>
    public static readonly Guard<(bool HasAddress, bool HasLookup, bool HasPoint)> OnlineHasNoAddress =
        Rule.Guard<(bool HasAddress, bool HasLookup, bool HasPoint)>(
            "events.knowledge-event.online-place-has-no-address",
            place => place is (false, false, false),
            PlaceInvalid);

    /// <summary>An address has at least one of street, postcode, town and country that is not blank.</summary>
    public static readonly Guard<(string? Street, string? Postcode, string? Town, string? Country)> AddressHasAPart =
        Rule.Guard<(string? Street, string? Postcode, string? Town, string? Country)>(
            "events.knowledge-event.address-has-a-part",
            address => address is not (null, null, null, null),
            "An address needs a street, a postcode, a town or a country.");

    /// <summary>A key date carries a label that is not empty, kept trimmed.</summary>
    public static readonly Guard<string> KeyDateHasALabel = Rule.Guard<string>(
        "events.knowledge-event.key-date-has-a-label",
        label => label.Length > 0,
        "A key date needs a label.");

    /// <summary>A cost's amount is zero or more, and it names its currency. The MCP tool refuses a
    /// currency with no amount under the same code, through <see cref="EventsErrors.CostInvalid"/>.</summary>
    public static readonly Guard<(decimal Amount, string Currency)> CostNotNegativeWithCurrency =
        Rule.Guard<(decimal Amount, string Currency)>(
            "events.knowledge-event.cost-not-negative-with-currency",
            cost => cost.Amount >= 0 && cost.Currency.Length > 0,
            cost => cost.Amount < 0 ? "A cost is zero or more." : "A cost names its currency.");
}
