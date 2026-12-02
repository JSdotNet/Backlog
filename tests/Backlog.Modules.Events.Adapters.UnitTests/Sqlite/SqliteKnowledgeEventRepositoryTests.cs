using System.Globalization;
using Backlog.Infrastructure.Sqlite;

using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;

using Backlog.SharedKernel.Results;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Events.Adapters.UnitTests.Sqlite;

/// <summary>
/// The stored knowledge events: one row per event in <c>events_knowledge_events</c>, the whole
/// event as one JSON document (local ADR 0050 §2, the shape ADR 0039 §3 gives an owned
/// document). What goes in comes back out field for field, saving again keeps one row with its
/// first-saved stamp and a later <c>updated_at</c>, and a row that will not parse is skipped
/// rather than failing the read.
/// </summary>
public sealed class SqliteKnowledgeEventRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Amsterdam = TimeSpan.FromHours(1);

    private readonly TemporaryDirectory _temp = new("knowledge-event-tests");
    private string _dir => _temp.Path;
    private readonly TemporaryDirectory _otherTemp = new("knowledge-event-tests");
    private string _other => _otherTemp.Path;
    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly SqliteKnowledgeEventRepository _repository;

    public SqliteKnowledgeEventRepositoryTests() => _repository = new SqliteKnowledgeEventRepository(_dir, _clock);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>An attended event with every field the aggregate carries set, built through its
    /// public rules rather than restored, so what is stored is what the module writes.</summary>
    private static KnowledgeEvent Attended()
    {
        var knowledgeEvent = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.NewGuid(), "Techorama 2026").Value).Value;

        knowledgeEvent.SetSeries(Guid.NewGuid());
        Assert.IsType<Ok>(knowledgeEvent.SetDates(
            Assert.IsType<Ok<EventDate>>(EventDate.Create(new DateOnly(2026, 10, 26), new TimeOnly(8, 30), Amsterdam).Value).Value,
            Assert.IsType<Ok<EventDate>>(EventDate.Create(new DateOnly(2026, 10, 28), null, null).Value).Value,
            DateSource.EventPage).Value);
        knowledgeEvent.SetPlace(Assert.IsType<Ok<Place>>(Place.AtVenue("Kinepolis Utrecht").Value).Value);
        knowledgeEvent.SetLink("https://techorama.nl/2026");
        knowledgeEvent.SetWhatToLearn("Aspire in production; what .NET 11 changes for MAUI");
        knowledgeEvent.SetKeyDates(
        [
            Assert.IsType<Ok<KeyDate>>(KeyDate.Create(new DateOnly(2026, 6, 30), "Early bird ends").Value).Value,
            Assert.IsType<Ok<KeyDate>>(KeyDate.Create(new DateOnly(2026, 9, 1), "Registration closes").Value).Value,
        ]);
        knowledgeEvent.SetTicket(TicketState.Bought);
        knowledgeEvent.SetCost(Assert.IsType<Ok<Cost>>(Cost.Create(1295.50m, "eur").Value).Value);
        Assert.IsType<Ok>(knowledgeEvent.LinkNote(NoteLink.Create(NoteLinkKind.Brain, "knowledge/aspire.md", "Aspire")).Value);
        Assert.IsType<Ok>(knowledgeEvent.LinkNote(NoteLink.Create(NoteLinkKind.Talk, "inbox-42", null)).Value);
        Assert.IsType<Ok>(knowledgeEvent.LinkTask(EventTaskLink.Create("task-hotel", TaskPurpose.Prep)).Value);
        Assert.IsType<Ok>(knowledgeEvent.LinkHarvestTask("task-harvest").Value);
        Assert.IsType<Ok>(knowledgeEvent.MoveTo(KnowledgeEventState.Attended).Value);
        Assert.IsType<Ok>(knowledgeEvent.SetVerdict("Worth it for the Aspire track alone").Value);

        return knowledgeEvent;
    }

    private static KnowledgeEvent TitleOnly(string title = "dotNET Friday") =>
        Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.NewGuid(), title).Value).Value;

    [Fact]
    public async Task A_first_run_has_no_event()
    {
        Assert.Empty(await _repository.ListAsync(Cancellation));
        Assert.Null(await _repository.GetAsync(Guid.NewGuid(), Cancellation));
    }

    [Fact]
    public async Task A_fully_populated_event_reads_back_field_for_field()
    {
        var stored = Attended();

        await _repository.SaveAsync(stored, Cancellation);
        var read = await _repository.GetAsync(stored.Id, Cancellation);

        Assert.NotNull(read);
        Assert.Equal(stored.Id, read.Id);
        Assert.Equal("Techorama 2026", read.Title);
        Assert.Equal(stored.Series, read.Series);
        Assert.Equal(new DateOnly(2026, 10, 26), read.Start!.Date);
        Assert.Equal(new TimeOnly(8, 30), read.Start.Time);
        Assert.Equal(Amsterdam, read.Start.UtcOffset);
        Assert.Equal(stored.End, read.End);
        Assert.Null(read.End!.Time);
        Assert.Equal(DateSource.EventPage, read.DateSource);
        Assert.Equal("Kinepolis Utrecht", read.Place!.Venue);
        Assert.False(read.Place.IsOnline);
        Assert.Equal("https://techorama.nl/2026", read.Link);
        Assert.Equal(KnowledgeEventState.Attended, read.State);
        Assert.Null(read.SkipReason);
        Assert.Equal("Aspire in production; what .NET 11 changes for MAUI", read.WhatToLearn);
        Assert.Equal(
            [(new DateOnly(2026, 6, 30), "Early bird ends"), (new DateOnly(2026, 9, 1), "Registration closes")],
            read.KeyDates.Select(keyDate => (keyDate.Date, keyDate.Label)));
        Assert.Equal(TicketState.Bought, read.Ticket);
        Assert.Equal(1295.50m, read.Cost!.Amount);
        Assert.Equal("EUR", read.Cost.Currency);
        Assert.Equal(
            [(NoteLinkKind.Brain, "knowledge/aspire.md", "Aspire"), (NoteLinkKind.Talk, "inbox-42", "")],
            read.Notes.Select(note => (note.Kind, note.Reference, note.Title)));
        Assert.Equal(
            [("task-hotel", TaskPurpose.Prep), ("task-harvest", TaskPurpose.Harvest)],
            read.Tasks.Select(task => (task.TaskId, task.Purpose)));
        Assert.Equal("Worth it for the Aspire track alone", read.Verdict!.Text);
    }

    [Fact]
    public async Task A_title_only_event_reads_back_spotted_with_every_other_field_empty()
    {
        var stored = TitleOnly();

        await _repository.SaveAsync(stored, Cancellation);
        var read = await _repository.GetAsync(stored.Id, Cancellation);

        Assert.NotNull(read);
        Assert.Equal("dotNET Friday", read.Title);
        Assert.Equal(KnowledgeEventState.Spotted, read.State);
        Assert.Null(read.Series);
        Assert.Null(read.Start);
        Assert.Null(read.End);
        Assert.Null(read.DateSource);
        Assert.Null(read.Place);
        Assert.Null(read.Link);
        Assert.Null(read.SkipReason);
        Assert.Null(read.WhatToLearn);
        Assert.Empty(read.KeyDates);
        Assert.Null(read.Ticket);
        Assert.Null(read.Cost);
        Assert.Empty(read.Notes);
        Assert.Empty(read.Tasks);
        Assert.Null(read.Verdict);
    }

    [Fact]
    public async Task A_skipped_online_event_keeps_its_reason_and_its_place()
    {
        var stored = TitleOnly("A webinar on nothing in particular");
        stored.SetPlace(Place.Online);
        Assert.IsType<Ok>(stored.Skip("Clashes with the sprint review").Value);

        await _repository.SaveAsync(stored, Cancellation);
        var read = await _repository.GetAsync(stored.Id, Cancellation);

        Assert.Equal(KnowledgeEventState.Skipped, read!.State);
        Assert.Equal("Clashes with the sprint review", read.SkipReason!.Text);
        Assert.Same(Place.Online, read.Place);
    }

    private static Address Jaarbeurs() =>
        Assert.IsType<Ok<Address>>(Address.Create("Jaarbeursplein 6", "3521 AL", "Utrecht", "Netherlands").Value).Value;

    /// <summary>An in-person event at <paramref name="address"/>, set through the aggregate's
    /// rules so its lookup starts as not looked up yet.</summary>
    private static KnowledgeEvent At(string? venue, Address address)
    {
        var knowledgeEvent = TitleOnly("Techorama 2026");
        knowledgeEvent.SetPlace(Assert.IsType<Ok<Place>>(Place.Create(venue, online: false, address, AddressLookup.NotLookedUpYet, point: null).Value).Value);
        return knowledgeEvent;
    }

    [Fact]
    public async Task A_placed_address_reads_back_with_its_venue_lookup_and_point()
    {
        var address = Jaarbeurs();
        var stored = At("Jaarbeurs", address);
        var point = Assert.IsType<Ok<MapPoint>>(MapPoint.Create(52.08842, 5.11553).Value).Value;
        Assert.IsType<Ok>(stored.RecordLookup(address, AddressLookup.Placed, point).Value);

        await _repository.SaveAsync(stored, Cancellation);
        var read = await _repository.GetAsync(stored.Id, Cancellation);

        Assert.Equal(stored.Place, read!.Place);
        Assert.Equal("Jaarbeurs", read.Place!.Venue);
        Assert.Equal(address, read.Place.Address);
        Assert.Equal(AddressLookup.Placed, read.Place.Lookup);
        Assert.Equal(52.08842, read.Place.Point!.Latitude);
        Assert.Equal(5.11553, read.Place.Point.Longitude);
    }

    [Theory]
    [InlineData(AddressLookup.NotLookedUpYet)]
    [InlineData(AddressLookup.NotFound)]
    public async Task An_address_with_no_venue_name_reads_back_with_its_lookup_and_no_point(AddressLookup lookup)
    {
        var address = Assert.IsType<Ok<Address>>(Address.Create(null, null, "Utrecht", null).Value).Value;
        var stored = At(venue: null, address);
        Assert.IsType<Ok>(stored.RecordLookup(address, lookup, point: null).Value);

        await _repository.SaveAsync(stored, Cancellation);
        var read = await _repository.GetAsync(stored.Id, Cancellation);

        Assert.Null(read!.Place!.Venue);
        Assert.False(read.Place.IsOnline);
        Assert.Equal(address, read.Place.Address);
        Assert.Equal(lookup, read.Place.Lookup);
        Assert.Null(read.Place.Point);
    }

    /// <summary>A row written before the address was added holds a venue and nothing more, and
    /// reads as the venue it was.</summary>
    [Fact]
    public async Task An_old_row_with_a_venue_alone_reads_as_that_venue()
    {
        await _repository.SaveAsync(TitleOnly("Schema seed"), Cancellation);
        var id = Guid.NewGuid();
        await InsertRawAsync(id.ToString("D"), $$$"""{"version":1,"id":"{{{id:D}}}","title":"Techorama 2025","state":"Going","place":{"venue":"Kinepolis Antwerp","online":false}}""");

        var read = await _repository.GetAsync(id, Cancellation);

        Assert.Equal(Assert.IsType<Ok<Place>>(Place.AtVenue("Kinepolis Antwerp").Value).Value, read!.Place);
        Assert.Null(read.Place!.Address);
        Assert.Null(read.Place.Lookup);
        Assert.Null(read.Place.Point);
    }

    /// <summary>A row that holds an address and leaves its lookup out reads as an address not
    /// looked up yet — what any new address is.</summary>
    [Fact]
    public async Task A_row_with_an_address_and_no_lookup_reads_as_not_looked_up_yet()
    {
        await _repository.SaveAsync(TitleOnly("Schema seed"), Cancellation);
        var id = Guid.NewGuid();
        await InsertRawAsync(id.ToString("D"), $$$$"""{"version":1,"id":"{{{{id:D}}}}","title":"Techorama 2025","state":"Going","place":{"online":false,"address":{"town":"Utrecht"}}}""");

        var read = await _repository.GetAsync(id, Cancellation);

        Assert.Equal("Utrecht", read!.Place!.Address!.Town);
        Assert.Equal(AddressLookup.NotLookedUpYet, read.Place.Lookup);
        Assert.Null(read.Place.Point);
    }

    [Fact]
    public async Task Saving_again_keeps_one_row_its_first_saved_stamp_and_a_later_updated_at()
    {
        var knowledgeEvent = TitleOnly();
        await _repository.SaveAsync(knowledgeEvent, Cancellation);

        _clock.SetUtcNow(Noon.AddMinutes(5));
        Assert.IsType<Ok>(knowledgeEvent.Rename("dotNET Friday Q4").Value);
        await _repository.SaveAsync(knowledgeEvent, Cancellation);

        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM events_knowledge_events;"));
        Assert.Equal(Stamp(Noon), await ScalarAsync("SELECT created_at FROM events_knowledge_events;"));
        Assert.Equal(Stamp(Noon.AddMinutes(5)), await ScalarAsync("SELECT updated_at FROM events_knowledge_events;"));
        Assert.Equal("dotNET Friday Q4", (await _repository.GetAsync(knowledgeEvent.Id, Cancellation))!.Title);
    }

    [Fact]
    public async Task The_list_holds_every_event_in_the_order_they_were_first_saved()
    {
        var first = TitleOnly("First");
        var second = TitleOnly("Second");

        await _repository.SaveAsync(first, Cancellation);
        _clock.SetUtcNow(Noon.AddMinutes(1));
        await _repository.SaveAsync(second, Cancellation);
        _clock.SetUtcNow(Noon.AddMinutes(2));
        await _repository.SaveAsync(first, Cancellation);

        Assert.Equal([first.Id, second.Id], (await _repository.ListAsync(Cancellation)).Select(knowledgeEvent => knowledgeEvent.Id));
    }

    /// <summary>The removal is saved as a tombstone, so replication still carries it, but the
    /// pane's reads never answer it.</summary>
    [Fact]
    public async Task A_removed_event_is_neither_listed_nor_got()
    {
        var kept = TitleOnly("Kept");
        var removed = TitleOnly("Added twice");
        await _repository.SaveAsync(kept, Cancellation);
        await _repository.SaveAsync(removed, Cancellation);

        Assert.IsType<Ok>(removed.Remove().Value);
        await _repository.SaveAsync(removed, Cancellation);

        Assert.Null(await _repository.GetAsync(removed.Id, Cancellation));
        Assert.Equal([kept.Id], (await _repository.ListAsync(Cancellation)).Select(knowledgeEvent => knowledgeEvent.Id));
        Assert.Equal("2", await ScalarAsync("SELECT COUNT(*) FROM events_knowledge_events;"));
    }

    [Fact]
    public async Task Only_a_removed_event_is_known_as_removed()
    {
        var kept = TitleOnly("Kept");
        var removed = TitleOnly("Added twice");
        await _repository.SaveAsync(kept, Cancellation);
        Assert.IsType<Ok>(removed.Remove().Value);
        await _repository.SaveAsync(removed, Cancellation);

        Assert.True(await _repository.IsRemovedAsync(removed.Id, Cancellation));
        Assert.False(await _repository.IsRemovedAsync(kept.Id, Cancellation));
        Assert.False(await _repository.IsRemovedAsync(Guid.NewGuid(), Cancellation));
        Assert.True(await new RootedSqliteKnowledgeEventRepository(() => _dir, _clock).IsRemovedAsync(removed.Id, Cancellation));
    }

    /// <summary>A row written before <c>removed</c> was added has no such field, and reads as an
    /// event that was not removed.</summary>
    [Fact]
    public async Task An_old_row_without_removed_reads_as_not_removed()
    {
        await _repository.SaveAsync(TitleOnly("Schema seed"), Cancellation);
        var id = Guid.NewGuid();
        await InsertRawAsync(id.ToString("D"), $$"""{"version":1,"id":"{{id:D}}","title":"Techorama 2025","state":"Going"}""");

        var read = await _repository.GetAsync(id, Cancellation);

        Assert.NotNull(read);
        Assert.False(read.IsRemoved);
        Assert.Contains(id, (await _repository.ListAsync(Cancellation)).Select(knowledgeEvent => knowledgeEvent.Id));
        Assert.False(await _repository.IsRemovedAsync(id, Cancellation));
    }

    [Fact]
    public async Task A_row_that_is_not_json_is_skipped()
    {
        var kept = TitleOnly();
        await _repository.SaveAsync(kept, Cancellation);
        await InsertRawAsync(BadId, "{not json");

        Assert.Equal([kept.Id], (await _repository.ListAsync(Cancellation)).Select(knowledgeEvent => knowledgeEvent.Id));
        Assert.Null(await _repository.GetAsync(Guid.Parse(BadId), Cancellation));
    }

    private const string BadId = "11111111-1111-1111-1111-111111111111";

    /// <summary>Documents that parse as JSON but do not read as a knowledge event: a later
    /// shape, no title, a state outside the fixed set, a time with no offset, a blank note
    /// reference, a negative cost, an empty address, a point off the globe, a point on an address
    /// not placed, and an online place with an address.</summary>
    [Theory]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Empty address","state":"Spotted","place":{"online":false,"address":{},"lookup":"NotLookedUpYet"}}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Off the globe","state":"Spotted","place":{"online":false,"address":{"town":"Utrecht"},"lookup":"Placed","point":{"latitude":91,"longitude":5}}}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Point not placed","state":"Spotted","place":{"online":false,"address":{"town":"Utrecht"},"lookup":"NotFound","point":{"latitude":52,"longitude":5}}}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Online address","state":"Spotted","place":{"online":true,"address":{"town":"Utrecht"},"lookup":"NotLookedUpYet"}}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Odd lookup","state":"Spotted","place":{"online":false,"address":{"town":"Utrecht"},"lookup":42}}""")]
    [InlineData("""{"version":9,"id":"11111111-1111-1111-1111-111111111111","title":"Later shape","state":"Spotted"}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"  ","state":"Spotted"}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Odd state","state":42}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"No offset","state":"Spotted","start":{"date":"2026-10-26","time":"08:30:00"},"dateSource":"Typed"}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Blank note","state":"Spotted","notes":[{"kind":"Brain","reference":" "}]}""")]
    [InlineData("""{"version":1,"id":"11111111-1111-1111-1111-111111111111","title":"Negative cost","state":"Spotted","cost":{"amount":-1,"currency":"EUR"}}""")]
    public async Task A_row_that_parses_but_does_not_read_as_a_knowledge_event_is_skipped(string document)
    {
        var kept = TitleOnly();
        await _repository.SaveAsync(kept, Cancellation);
        await InsertRawAsync(BadId, document);

        Assert.Equal([kept.Id], (await _repository.ListAsync(Cancellation)).Select(knowledgeEvent => knowledgeEvent.Id));
        Assert.Null(await _repository.GetAsync(Guid.Parse(BadId), Cancellation));
    }

    /// <summary>The table is set up under its own stamp (local ADR 0006), and only its own: the
    /// series table is the series store's to create (inherited ADR 0014).</summary>
    [Fact]
    public async Task The_table_is_set_up_under_its_own_stamp_and_no_other()
    {
        await _repository.ListAsync(Cancellation);

        Assert.Equal("1", await ScalarAsync("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'events_knowledge_events';"));
        Assert.Equal(SqliteKnowledgeEventRepository.Schema.Fingerprint, await ScalarAsync("SELECT fingerprint FROM schema_stamps WHERE owner = 'events_knowledge_events';"));
        Assert.Equal("0", await ScalarAsync("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'events_series';"));
    }

    [Fact]
    public async Task The_rooted_repository_follows_its_folder()
    {
        var root = _dir;
        var rooted = new RootedSqliteKnowledgeEventRepository(() => root);
        var knowledgeEvent = TitleOnly();
        await rooted.SaveAsync(knowledgeEvent, Cancellation);

        root = _other;

        Assert.Empty(await rooted.ListAsync(Cancellation));
        Assert.NotNull(await _repository.GetAsync(knowledgeEvent.Id, Cancellation));
    }

    private static string Stamp(DateTimeOffset stamp) => stamp.ToString("O", CultureInfo.InvariantCulture);

    private async Task InsertRawAsync(string id, string document)
    {
        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(_repository.DatabasePath));
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO events_knowledge_events (id, state, created_at, updated_at, document) VALUES ($id, 'Spotted', '2026-01-01', '2026-01-01', $document);";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$document", document);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(_repository.DatabasePath));
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync(Cancellation), CultureInfo.InvariantCulture)!;
    }

    /// <summary>Lets go of this test's own databases only — clearing every pool would reach the
    /// tests running beside it (see <c>SqlitePoolClearingTests</c>).</summary>
    public void Dispose()
    {
        foreach (var dir in new[] { _dir, _other })
        {
            SqliteDatabaseFile.ReleasePool(SqliteDatabaseFile.PathFor(dir));
        }

        _temp.Dispose();
        _otherTemp.Dispose();
    }
}
