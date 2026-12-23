using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Extensions;
using JSdotNet.Domain.Testing;
using JSdotNet.Validation;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.UnitTests.Rules;

/// <summary>
/// The boundary proof for each <c>[Rule&lt;T&gt;]</c> on an Events command (local ADRs 0079 and 0085 §12):
/// the command is validated by <see cref="CommandValidator"/> over the services <c>AddEventsModule()</c>
/// registers, the step the handler pipeline runs before the handler. With the rule knocked out the
/// command passes, so the test fails.
/// Where a record several commands carry holds the rule, the proof runs each of them.
/// </summary>
public sealed class EventCommandRuleProofs
{
    private static async Task IsRefusedAsync(string rule, string message, params object[] commands)
    {
        await using var services = new ServiceCollection().AddEventsModule().BuildServiceProvider();

        foreach (var command in commands)
        {
            var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

            var refused = Assert.IsType<Failure>(result.Value);
            Assert.Equal([(rule, message)], refused.Errors.Select(error => (error.Code, error.Message)));
        }
    }

    [ProofFact("events.knowledge-event.has-a-title", Adapter = typeof(EventToAddHasATitle))]
    public Task An_event_is_not_added_without_a_title() =>
        IsRefusedAsync(
            "events.knowledge-event.has-a-title",
            "A knowledge event needs a title.",
            new AddKnowledgeEvent.Command("  "));

    [ProofFact("events.knowledge-event.has-a-title", Adapter = typeof(EventToRenameHasATitle))]
    public Task An_event_is_not_renamed_to_nothing() =>
        IsRefusedAsync(
            "events.knowledge-event.has-a-title",
            "A knowledge event needs a title.",
            new RenameKnowledgeEvent.Command(Guid.NewGuid(), ""));

    [ProofFact("events.knowledge-event.has-a-title", Adapter = typeof(EventToSpotHasATitle))]
    public Task An_event_is_not_spotted_without_a_title() =>
        IsRefusedAsync(
            "events.knowledge-event.has-a-title",
            "A knowledge event needs a title.",
            new SpotKnowledgeEvent.Command(" ", null, null, null, null, null, null));

    [ProofFact("events.knowledge-event.has-a-title", Adapter = typeof(NewEventHasATitle))]
    public Task An_event_with_every_field_is_not_added_without_a_title() =>
        IsRefusedAsync(
            "events.knowledge-event.has-a-title",
            "A knowledge event needs a title.",
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto(" ")));

    [ProofFact("events.event-series.has-a-name", Adapter = typeof(SeriesToStartHasAName))]
    public Task A_series_is_not_started_without_a_name() =>
        IsRefusedAsync(
            "events.event-series.has-a-name",
            "An event series needs a name.",
            new StartEventSeries.Command("  "));

    [ProofFact("events.knowledge-event.time-carries-its-offset", Adapter = typeof(DateToSaveCarriesItsOffset))]
    public Task A_time_without_its_offset_is_refused_at_the_start_and_at_the_end() =>
        IsRefusedAsync(
            "events.knowledge-event.time-carries-its-offset",
            "A time of day carries its UTC offset.",
            new SetEventDates.Command(Guid.NewGuid(), new EventDateDto(new DateOnly(2027, 5, 11), new TimeOnly(9, 0)), null),
            new SetEventDates.Command(Guid.NewGuid(), new EventDateDto(new DateOnly(2027, 5, 11)), new EventDateDto(new DateOnly(2027, 5, 11), new TimeOnly(17, 0))),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Start: new EventDateDto(new DateOnly(2027, 5, 11), new TimeOnly(9, 0)))));

    [ProofFact("events.knowledge-event.end-not-before-start", Adapter = typeof(TypedDatesEndNotBeforeStart))]
    public Task Dates_typed_with_an_end_before_the_start_are_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.end-not-before-start",
            "An event ends on or after its start, and an end needs a start.",
            new SetEventDates.Command(Guid.NewGuid(), new EventDateDto(new DateOnly(2027, 5, 11)), new EventDateDto(new DateOnly(2027, 5, 10))),
            new SetEventDates.Command(Guid.NewGuid(), null, new EventDateDto(new DateOnly(2027, 5, 10))));

    [ProofFact("events.knowledge-event.end-not-before-start", Adapter = typeof(NewEventEndNotBeforeStart))]
    public Task An_event_is_not_added_with_an_end_before_its_start() =>
        IsRefusedAsync(
            "events.knowledge-event.end-not-before-start",
            "An event ends on or after its start, and an end needs a start.",
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Start: new EventDateDto(new DateOnly(2027, 5, 11)), End: new EventDateDto(new DateOnly(2027, 5, 10)))));

    [ProofFact("events.knowledge-event.place-is-venue-or-online", Adapter = typeof(PlaceIsVenueOrOnline))]
    public Task A_place_that_is_neither_a_venue_nor_online_or_both_is_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.place-is-venue-or-online",
            "A place is a venue or online, never both and never neither.",
            new SetEventPlace.Command(Guid.NewGuid(), new PlaceDto("  ", IsOnline: false)),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("  ", IsOnline: false))),
            new SetEventPlace.Command(Guid.NewGuid(), new PlaceDto("Kinepolis", IsOnline: true)),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("Kinepolis", IsOnline: true))));

    [ProofFact("events.knowledge-event.online-place-has-no-address", Adapter = typeof(OnlinePlaceHasNoAddress))]
    public Task An_online_place_with_an_address_is_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.online-place-has-no-address",
            "A place is a venue or online, never both and never neither.",
            new SetEventPlace.Command(Guid.NewGuid(), new PlaceDto(null, IsOnline: true, new AddressDto(null, null, "Antwerp", null))),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Place: new PlaceDto(null, IsOnline: true, new AddressDto(null, null, "Antwerp", null)))));

    [ProofFact("events.knowledge-event.address-has-a-part", Adapter = typeof(AddressToSaveHasAPart))]
    public Task An_address_of_blank_parts_is_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.address-has-a-part",
            "An address needs a street, a postcode, a town or a country.",
            new SetEventPlace.Command(Guid.NewGuid(), new PlaceDto("Kinepolis", IsOnline: false, new AddressDto(" ", null, "", null))),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Place: new PlaceDto("Kinepolis", IsOnline: false, new AddressDto(" ", null, "", null)))));

    [ProofFact("events.knowledge-event.key-date-has-a-label", Adapter = typeof(KeyDateToSaveHasALabel))]
    public Task A_key_date_without_a_label_is_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.key-date-has-a-label",
            "A key date needs a label.",
            new SetEventKeyDates.Command(Guid.NewGuid(), [new KeyDateDto(new DateOnly(2027, 5, 10), "Early bird ends"), new KeyDateDto(new DateOnly(2027, 5, 11), " ")]));

    [ProofFact("events.knowledge-event.cost-not-negative-with-currency", Adapter = typeof(CostToSaveNotNegativeWithCurrency))]
    public Task A_cost_without_its_currency_is_refused() =>
        IsRefusedAsync(
            "events.knowledge-event.cost-not-negative-with-currency",
            "A cost names its currency.",
            new SetEventCost.Command(Guid.NewGuid(), new CostDto(25m, " ")),
            new AddDetailedKnowledgeEvent.Command(new NewKnowledgeEventDto("Techorama", Cost: new CostDto(25m, ""))));

    /// <summary>A spotted event's broken dates are dropped, not refused, so validation passes them
    /// on (<see cref="SpotKnowledgeEvent"/>).</summary>
    [Fact]
    public async Task A_spotted_event_with_broken_dates_reaches_its_handler()
    {
        await using var services = new ServiceCollection().AddEventsModule().BuildServiceProvider();
        var spotted = new SpotKnowledgeEvent.Command(
            "Techorama", null, new EventDateDto(new DateOnly(2027, 5, 11), new TimeOnly(9, 0)), new EventDateDto(new DateOnly(2027, 5, 10)), null, null, null);

        var result = await CommandValidator.ValidateAsync(spotted, services, TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
    }
}
