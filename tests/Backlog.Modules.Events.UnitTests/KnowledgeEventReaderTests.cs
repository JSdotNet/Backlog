using System.Text.Json;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Storage;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>
/// The events read contract (local ADR 0101 §7, <c>.devbook/domain/events/context.md</c>): the
/// decided events — Considering, Going, Attended and Harvested — with their days, their place
/// and their key dates, as another context may read them. Spotted and Skipped stay off it, so
/// nothing reaches the Calendar unasked
/// (<c>.devbook/domain/events/requirements.md#events-on-the-calendar</c>, "Spotted stays off").
/// <para>
/// Sent as <see cref="ListDecidedEvents"/> over the store's own read port, which projects the stored
/// documents without loading an aggregate; every read is held to the same events read off the
/// aggregates (<see cref="DecidedEvents"/>), so the two cannot drift apart.
/// </para>
/// </summary>
public sealed class KnowledgeEventReaderTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly List<TemporaryDirectory> _stores = [];

    [Fact]
    public async Task Only_decided_events_are_read_in_the_order_they_were_saved()
    {
        var reader = ReaderOver(
            Event("Harvested talk", KnowledgeEventState.Harvested),
            Event("Spotted meetup", KnowledgeEventState.Spotted),
            Event("Going conference", KnowledgeEventState.Going),
            Event("Skipped webinar", KnowledgeEventState.Skipped),
            Event("Considering workshop", KnowledgeEventState.Considering),
            Event("Attended meetup", KnowledgeEventState.Attended));

        var read = await reader.ListDecidedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Harvested talk", "Going conference", "Considering workshop", "Attended meetup"],
            read.Select(knowledgeEvent => knowledgeEvent.Title));
        Assert.Equal(
            [KnowledgeEventState.Harvested, KnowledgeEventState.Going, KnowledgeEventState.Considering, KnowledgeEventState.Attended],
            read.Select(knowledgeEvent => knowledgeEvent.State));
    }

    [Fact]
    public async Task A_decided_event_carries_its_days_its_venue_and_its_key_dates_in_order()
    {
        var id = Guid.NewGuid();
        var reader = ReaderOver(Event(
            "Techorama",
            KnowledgeEventState.Going,
            id: id,
            start: new DateOnly(2026, 5, 12),
            end: new DateOnly(2026, 5, 14),
            place: Assert.IsType<Ok<Place>>(Place.AtVenue("Antwerp").Value).Value,
            keyDates:
            [
                Assert.IsType<Ok<KeyDate>>(KeyDate.Create(new DateOnly(2026, 3, 3), "Early bird ends").Value).Value,
                Assert.IsType<Ok<KeyDate>>(KeyDate.Create(new DateOnly(2026, 2, 1), "Call for speakers closes").Value).Value
            ]));

        var techorama = Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken));

        Assert.Equal(id, techorama.Id);
        Assert.Equal(new DateOnly(2026, 5, 12), techorama.Start);
        Assert.Equal(new DateOnly(2026, 5, 14), techorama.End);
        Assert.Equal("Antwerp", techorama.Venue);
        Assert.False(techorama.Online);
        Assert.Equal(
            [
                new KeyDateDto(new DateOnly(2026, 3, 3), "Early bird ends"),
                new KeyDateDto(new DateOnly(2026, 2, 1), "Call for speakers closes")
            ],
            techorama.KeyDates);
    }

    [Fact]
    public async Task An_event_with_a_start_and_no_end_reads_with_no_end()
    {
        var reader = ReaderOver(Event("dotNET Friday", KnowledgeEventState.Going, start: new DateOnly(2026, 11, 20)));

        var friday = Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken));

        Assert.Equal(new DateOnly(2026, 11, 20), friday.Start);
        Assert.Null(friday.End);
    }

    [Fact]
    public async Task An_online_event_with_no_dates_reads_online_with_no_venue_and_no_days()
    {
        var reader = ReaderOver(Event("Build", KnowledgeEventState.Considering, place: Place.Online));

        var build = Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken));

        Assert.True(build.Online);
        Assert.Null(build.Venue);
        Assert.Null(build.Start);
        Assert.Null(build.End);
        Assert.Empty(build.KeyDates);
    }

    [Fact]
    public async Task An_event_with_no_place_reads_with_no_venue_and_not_online()
    {
        var reader = ReaderOver(Event("Local meetup", KnowledgeEventState.Attended));

        var meetup = Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken));

        Assert.Null(meetup.Venue);
        Assert.False(meetup.Online);
    }

    [Fact]
    public async Task An_event_held_at_an_address_with_no_venue_name_reads_its_address_on_one_line()
    {
        var reader = ReaderOver(Event("dotNET Friday", KnowledgeEventState.Going, place: AtAddress(venue: null, Nieuwegein)));

        var friday = Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken));

        Assert.Null(friday.Venue);
        Assert.Equal("Wijkerstraatweg 1, 3431 AB Nieuwegein, Netherlands", friday.Address);
    }

    [Fact]
    public async Task An_address_reads_on_one_line_with_only_the_parts_it_has()
    {
        var townOnly = Assert.IsType<Ok<Address>>(Address.Create(null, null, "Antwerpen", null).Value).Value;
        var postcodeOnly = Assert.IsType<Ok<Address>>(Address.Create("Groenendaallaan 394", "2030", null, "Belgium").Value).Value;
        var reader = ReaderOver(
            Event("Techorama", KnowledgeEventState.Going, place: AtAddress("Kinepolis", townOnly)),
            Event("Techorama Netherlands", KnowledgeEventState.Considering, place: AtAddress(null, postcodeOnly)));

        var read = await reader.ListDecidedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [("Kinepolis", "Antwerpen"), (null, "Groenendaallaan 394, 2030, Belgium")],
            read.Select(knowledgeEvent => (knowledgeEvent.Venue, knowledgeEvent.Address)));
    }

    [Fact]
    public async Task An_event_with_a_venue_name_alone_reads_with_no_address()
    {
        var reader = ReaderOver(Event("Techorama", KnowledgeEventState.Going, place: Assert.IsType<Ok<Place>>(Place.AtVenue("Antwerp").Value).Value));

        Assert.Null(Assert.Single(await reader.ListDecidedAsync(TestContext.Current.CancellationToken)).Address);
    }

    private static readonly Address Nieuwegein =
        Assert.IsType<Ok<Address>>(Address.Create("Wijkerstraatweg 1", "3431 AB", "Nieuwegein", "Netherlands").Value).Value;

    private static Place AtAddress(string? venue, Address address) =>
        Assert.IsType<Ok<Place>>(Place.Create(venue, online: false, address, AddressLookup.NotLookedUpYet, point: null).Value).Value;

    private Reader ReaderOver(params KnowledgeEvent[] events)
    {
        var store = new TemporaryDirectory("knowledge-event-reads");
        _stores.Add(store);
        return new Reader(store.Path, events);
    }

    /// <summary>The order "as first saved", whatever the ids: each event is saved a second after the one
    /// before it, and an event saved again keeps its first stamp.</summary>
    [Fact]
    public async Task The_stored_projection_reads_as_the_aggregate_does()
    {
        var reader = ReaderOver(
            Event("Later id saved first", KnowledgeEventState.Going, id: Guid.Parse("ffffffff-0000-0000-0000-000000000001"),
                start: new DateOnly(2026, 11, 18), end: new DateOnly(2026, 11, 19),
                place: AtAddress("Kinepolis", Nieuwegein),
                keyDates: [Assert.IsType<Ok<KeyDate>>(KeyDate.Create(new DateOnly(2026, 10, 1), "CFP closes").Value).Value]),
            Event("Removed decided", KnowledgeEventState.Considering, removed: true),
            Event("Earlier id saved second", KnowledgeEventState.Attended, id: Guid.Parse("00000000-0000-0000-0000-000000000001"),
                place: Assert.IsType<Ok<Place>>(Place.Create(null, online: true).Value).Value),
            Event("Spotted", KnowledgeEventState.Spotted));

        var read = await reader.ListDecidedAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Later id saved first", "Earlier id saved second"], read.Select(knowledgeEvent => knowledgeEvent.Title));
    }

    /// <summary>A stored document that parses but does not read as an event — a null in one of its lists
    /// — is skipped by the store's own reads, so the decided projection skips it too.</summary>
    [Theory]
    [InlineData("keyDates")]
    [InlineData("notes")]
    [InlineData("tasks")]
    public async Task A_document_the_store_cannot_read_as_an_event_is_off_the_decided_events(string list)
    {
        var token = TestContext.Current.CancellationToken;
        var directory = new TemporaryDirectory("knowledge-event-reads");
        _stores.Add(directory);
        var store = new SqliteKnowledgeEventRepository(directory.Path, new FakeTimeProvider(Noon));
        var kept = Event("Kept", KnowledgeEventState.Going);
        var broken = Event("Broken", KnowledgeEventState.Going);
        await store.SaveAsync(kept, token);
        await store.SaveAsync(broken, token);

        await using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={store.DatabasePath}"))
        {
            await connection.OpenAsync(token);
            await using var read = connection.CreateCommand();
            read.CommandText = "SELECT document FROM events_knowledge_events WHERE id = $id;";
            read.Parameters.AddWithValue("$id", broken.Id.ToString("D"));
            var document = System.Text.Json.Nodes.JsonNode.Parse((string)(await read.ExecuteScalarAsync(token))!)!.AsObject();
            document[list] = new System.Text.Json.Nodes.JsonArray((System.Text.Json.Nodes.JsonNode?)null);

            await using var write = connection.CreateCommand();
            write.CommandText = "UPDATE events_knowledge_events SET document = $document WHERE id = $id;";
            write.Parameters.AddWithValue("$document", document.ToJsonString());
            write.Parameters.AddWithValue("$id", broken.Id.ToString("D"));
            await write.ExecuteNonQueryAsync(token);
        }

        Assert.Equal([kept.Id], (await store.ListAsync(token)).Select(e => e.Id));
        Assert.Equal([kept.Id], (await store.ListDecidedAsync(token)).Select(e => e.Id));
        Assert.Equal([kept.Id], (await store.ListListedAsync(token)).Select(e => e.Id));
    }

    /// <summary>The pane's list reads, over the store's read port, what it read off the aggregates: each
    /// event not removed, in the order first saved, with its series, its days and its place.</summary>
    [Fact]
    public async Task The_listed_events_read_as_the_aggregates_do()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = new TemporaryDirectory("knowledge-event-reads");
        _stores.Add(directory);
        var clock = new FakeTimeProvider(Noon);
        var store = new SqliteKnowledgeEventRepository(directory.Path, clock);
        KnowledgeEvent[] events =
        [
            Event("Techorama", KnowledgeEventState.Going, start: new DateOnly(2026, 5, 12), end: new DateOnly(2026, 5, 14), place: AtAddress("Kinepolis", Nieuwegein)),
            Event("Removed", KnowledgeEventState.Considering, removed: true),
            Event("Skipped webinar", KnowledgeEventState.Skipped, place: Place.Online),
            Event("Undated", KnowledgeEventState.Spotted)
        ];
        foreach (var knowledgeEvent in events)
        {
            await store.SaveAsync(knowledgeEvent, token);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        var listed = await store.ListListedAsync(token);

        Assert.Equal(
            JsonSerializer.Serialize(events.Where(e => !e.IsRemoved).Select(Services.KnowledgeEventViews.Listed)),
            JsonSerializer.Serialize(listed));
    }

    public void Dispose()
    {
        foreach (var store in _stores)
        {
            SqliteDatabaseFile.ReleasePool(SqliteDatabaseFile.PathFor(store.Path));
            store.Dispose();
        }
    }

    private static KnowledgeEvent Event(
        string title,
        KnowledgeEventState state,
        Guid? id = null,
        DateOnly? start = null,
        DateOnly? end = null,
        Place? place = null,
        IEnumerable<KeyDate>? keyDates = null,
        bool removed = false) =>
        KnowledgeEvent.Restore(
            id ?? Guid.NewGuid(),
            title,
            series: null,
            start: start is { } first ? Assert.IsType<Ok<EventDate>>(EventDate.Create(first, time: null, utcOffset: null).Value).Value : null,
            end: end is { } last ? Assert.IsType<Ok<EventDate>>(EventDate.Create(last, time: null, utcOffset: null).Value).Value : null,
            dateSource: start is null ? null : DateSource.Typed,
            place: place,
            link: null,
            state: state,
            skipReason: state == KnowledgeEventState.Skipped ? "Too far" : null,
            whatToLearn: null,
            keyDates: keyDates ?? [],
            ticket: null,
            cost: null,
            notes: [],
            tasks: [],
            verdict: null,
            removed: removed);

    /// <summary>
    /// The events saved, in the order given, to a store of their own, and read back by sending
    /// <see cref="ListDecidedEvents"/> to its handler over the store's read port; each read is checked
    /// against the same events read off the aggregates before it is answered.
    /// </summary>
    private sealed class Reader(string directory, IReadOnlyList<KnowledgeEvent> events)
    {
        public async Task<IReadOnlyList<DecidedEventDto>> ListDecidedAsync(CancellationToken cancellationToken)
        {
            var clock = new FakeTimeProvider(Noon);
            var store = new SqliteKnowledgeEventRepository(directory, clock);
            foreach (var knowledgeEvent in events)
            {
                await store.SaveAsync(knowledgeEvent, cancellationToken);
                clock.Advance(TimeSpan.FromSeconds(1));
            }

            var read = (await new ListDecidedEventsHandler(store).Handle(new ListDecidedEvents.Query(), cancellationToken)).Events;

            Assert.Equal(JsonSerializer.Serialize(DecidedEvents.Of(events)), JsonSerializer.Serialize(read));
            return read;
        }
    }
}
