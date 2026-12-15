using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// One proving test per rule a knowledge event's value objects declare — <see cref="EventDate"/>,
/// <see cref="Place"/>, <see cref="Address"/>, <see cref="MapPoint"/>, <see cref="KeyDate"/> and
/// <see cref="Cost"/> (local ADR 0079 §4). Each id is the <c>rule:</c> of its invariant in
/// <c>.devbook/domain/events/domain.invariants.md#knowledge-event</c>.
/// </summary>
public sealed class KnowledgeEventValueRuleProofs
{
    [ProofFact("events.knowledge-event.time-carries-its-offset")]
    public void A_time_without_its_utc_offset_is_refused()
    {
        var result = EventDate.Create(new DateOnly(2027, 1, 14), new TimeOnly(16, 30), utcOffset: null);

        Assert.True(result is Error { Code: "events.knowledge-event.time-carries-its-offset" } or Failure { Error: { Code: "events.knowledge-event.time-carries-its-offset" } });
    }

    [ProofFact("events.knowledge-event.place-is-venue-or-online")]
    public void A_place_that_is_both_a_venue_and_online_is_refused()
    {
        var result = Place.Create("Kinepolis Antwerp", online: true);

        Assert.True(result is Error { Code: "events.knowledge-event.place-is-venue-or-online" } or Failure { Error: { Code: "events.knowledge-event.place-is-venue-or-online" } });
    }

    [ProofFact("events.knowledge-event.online-place-has-no-address")]
    public void An_online_place_with_an_address_is_refused()
    {
        var result = Place.Create(venue: null, online: true, AddressIn("Antwerpen"), AddressLookup.NotLookedUpYet, point: null);

        Assert.True(result is Error { Code: "events.knowledge-event.online-place-has-no-address" } or Failure { Error: { Code: "events.knowledge-event.online-place-has-no-address" } });
    }

    [ProofFact("events.knowledge-event.point-when-placed")]
    public void A_placed_lookup_without_a_point_is_refused()
    {
        var result = Place.Create("4Dotnet", online: false, AddressIn("Nieuwegein"), AddressLookup.Placed, point: null);

        Assert.True(result is Error { Code: "events.knowledge-event.point-when-placed" } or Failure { Error: { Code: "events.knowledge-event.point-when-placed" } });
    }

    [ProofFact("events.knowledge-event.address-has-a-part")]
    public void An_address_with_every_part_blank_is_refused()
    {
        var result = Address.Create(" ", null, "", "  ");

        Assert.True(result is Error { Code: "events.knowledge-event.address-has-a-part" } or Failure { Error: { Code: "events.knowledge-event.address-has-a-part" } });
    }

    [ProofFact("events.knowledge-event.map-point-lies-on-the-globe")]
    public void A_latitude_past_the_pole_is_refused()
    {
        var result = MapPoint.Create(90.5, 5.0880);

        Assert.True(result is Error { Code: "events.knowledge-event.map-point-lies-on-the-globe" } or Failure { Error: { Code: "events.knowledge-event.map-point-lies-on-the-globe" } });
    }

    [ProofFact("events.knowledge-event.key-date-has-a-label")]
    public void A_key_date_without_a_label_is_refused()
    {
        var result = KeyDate.Create(new DateOnly(2027, 3, 1), "   ");

        Assert.True(result is Error { Code: "events.knowledge-event.key-date-has-a-label" } or Failure { Error: { Code: "events.knowledge-event.key-date-has-a-label" } });
    }

    [ProofFact("events.knowledge-event.cost-not-negative-with-currency")]
    public void A_negative_cost_is_refused()
    {
        var result = Cost.Create(-1m, "EUR");

        Assert.True(result is Error { Code: "events.knowledge-event.cost-not-negative-with-currency" } or Failure { Error: { Code: "events.knowledge-event.cost-not-negative-with-currency" } });
    }

    /// <summary>The MCP tool refuses a currency with no amount under the cost rule's own code.</summary>
    [Fact]
    public void The_tools_cost_refusal_carries_the_cost_rules_id()
    {
        Assert.Equal(EventsErrors.CostInvalidCode, Cost.NotNegativeWithCurrency.Id);
    }

    private static Address AddressIn(string town) =>
        Assert.IsType<Ok<Address>>(Address.Create("Kon. Wilhelminalaan", null, town, "NL").Value).Value;
}
