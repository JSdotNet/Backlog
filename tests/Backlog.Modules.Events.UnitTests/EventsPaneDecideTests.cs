using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.Services;

namespace Backlog.Modules.Events.UnitTests;

/// <summary>Deciding, editing and the series, through the pane's port.</summary>
public sealed class EventsPaneDecideTests : EventsPaneFixture
{
    // --- AC-2, AC-3 Forward moves -------------------------------------------------------

    [Fact]
    public async Task A_spotted_event_marked_going_is_going()
    {
        var id = await Add("Techorama Belgium");

        var moved = await Pane.MoveToAsync(id, KnowledgeEventState.Going, Token);

        Assert.Equal(KnowledgeEventState.Going, Assert.IsType<Ok<KnowledgeEventDto>>(moved.Value).Value.State);
        Assert.Equal(KnowledgeEventState.Going, Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.State);
    }

    [Fact]
    public async Task A_going_event_offers_no_way_back_and_refuses_one()
    {
        var id = await Add("Techorama Belgium");
        var going = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.MoveToAsync(id, KnowledgeEventState.Going, Token)).Value).Value;

        var back = await Pane.MoveToAsync(id, KnowledgeEventState.Considering, Token);

        Assert.Equal([KnowledgeEventState.Attended, KnowledgeEventState.Harvested], going.Moves.Forward);
        Assert.Equal("events.knowledge-event.state-moves-only-forward", Assert.IsType<Failure>(back.Value).Error.Code);
        Assert.Equal(KnowledgeEventState.Going, Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.State);
    }

    [Fact]
    public async Task A_harvested_event_moves_nowhere()
    {
        var id = await Add("Techorama Belgium");
        await Pane.MoveToAsync(id, KnowledgeEventState.Harvested, Token);

        var moved = await Pane.MoveToAsync(id, KnowledgeEventState.Harvested, Token);

        Assert.Equal("events.knowledge-event.harvested-and-skipped-are-final", Assert.IsType<Failure>(moved.Value).Error.Code);
    }

    // --- AC-4, AC-5 Skipping ------------------------------------------------------------

    [Fact]
    public async Task A_considering_event_skipped_with_a_reason_shows_the_reason()
    {
        var id = await Add("Update Conference");
        await Pane.MoveToAsync(id, KnowledgeEventState.Considering, Token);

        var skipped = await Pane.SkipAsync(id, "Clashes with the release", Token);

        Assert.Equal(KnowledgeEventState.Skipped, Assert.IsType<Ok<KnowledgeEventDto>>(skipped.Value).Value.State);
        Assert.Equal("Clashes with the release", Assert.IsType<Ok<KnowledgeEventDto>>(skipped.Value).Value.SkipReason);
    }

    [Fact]
    public async Task A_blank_skip_reason_is_refused()
    {
        var id = await Add("Update Conference");

        var skipped = await Pane.SkipAsync(id, " ", Token);

        Assert.Equal("events.knowledge-event.skipped-has-a-reason", Assert.IsType<Failure>(skipped.Value).Error.Code);
        Assert.Equal(KnowledgeEventState.Spotted, Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.State);
    }

    [Fact]
    public async Task A_going_event_called_off_is_skipped_with_its_reason()
    {
        var id = await Dated("Techorama Belgium", new DateOnly(2026, 11, 7));
        var going = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.MoveToAsync(id, KnowledgeEventState.Going, Token)).Value).Value;

        var skipped = await Pane.SkipAsync(id, "Cancelled by the organiser", Token);
        await new HarvestTaskPolicy(Store, Tasks).FileDueAsync(new DateOnly(2026, 11, 10), Token);

        Assert.True(going.Moves.CanSkip);
        Assert.Equal(KnowledgeEventState.Skipped, Assert.IsType<Ok<KnowledgeEventDto>>(skipped.Value).Value.State);
        Assert.Equal("Cancelled by the organiser", Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.SkipReason);
        Assert.Empty(Tasks.Filed);
    }

    [Fact]
    public async Task An_attended_event_cannot_be_skipped()
    {
        var id = await Add("Techorama Belgium");
        var attended = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.MoveToAsync(id, KnowledgeEventState.Attended, Token)).Value).Value;

        var skipped = await Pane.SkipAsync(id, "Too busy", Token);

        Assert.False(attended.Moves.CanSkip);
        Assert.Equal("events.knowledge-event.skipped-only-before-attended", Assert.IsType<Failure>(skipped.Value).Error.Code);
        Assert.Equal(KnowledgeEventState.Attended, Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.State);
    }

    // --- AC-13 The editor ---------------------------------------------------------------

    [Fact]
    public async Task Dates_the_person_types_are_saved_as_typed()
    {
        var id = await Add("dotNET Friday");
        var start = new EventDateDto(new DateOnly(2026, 11, 27), new TimeOnly(16, 30), Cet);

        var dated = await Pane.SetDatesAsync(id, start, null, Token);

        Assert.Equal(start, Assert.IsType<Ok<KnowledgeEventDto>>(dated.Value).Value.Start);
        Assert.Equal(DateSource.Typed, Assert.IsType<Ok<KnowledgeEventDto>>(dated.Value).Value.DateSource);
    }

    [Fact]
    public async Task Clearing_the_dates_clears_their_source()
    {
        var id = await Dated("dotNET Friday", new DateOnly(2026, 11, 27));

        var cleared = await Pane.SetDatesAsync(id, null, null, Token);

        Assert.Null(Assert.IsType<Ok<KnowledgeEventDto>>(cleared.Value).Value.Start);
        Assert.Null(Assert.IsType<Ok<KnowledgeEventDto>>(cleared.Value).Value.DateSource);
    }

    [Fact]
    public async Task An_end_before_the_start_is_refused()
    {
        var id = await Add("Techorama Belgium");

        var dated = await Pane.SetDatesAsync(id, new EventDateDto(new DateOnly(2026, 10, 28)), new EventDateDto(new DateOnly(2026, 10, 26)), Token);

        Assert.Equal("events.knowledge-event.end-not-before-start", Assert.IsType<Failure>(dated.Value).Error.Code);
        Assert.Null(Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.Start);
    }

    [Fact]
    public async Task A_time_with_no_offset_is_refused()
    {
        var id = await Add("dotNET Friday");

        var dated = await Pane.SetDatesAsync(id, new EventDateDto(new DateOnly(2026, 11, 27), new TimeOnly(16, 30)), null, Token);

        Assert.Equal("events.knowledge-event.time-carries-its-offset", Assert.IsType<Failure>(dated.Value).Error.Code);
    }

    [Fact]
    public async Task The_details_round_trip()
    {
        var id = await Add("Techorama Belgium");

        await Pane.SetPlaceAsync(id, new PlaceDto(" Kinepolis Antwerp ", false), Token);
        await Pane.SetLinkAsync(id, "https://techorama.be", Token);
        await Pane.SetWhatToLearnAsync(id, "Aspire in production", Token);
        await Pane.SetKeyDatesAsync(id, [new KeyDateDto(new DateOnly(2026, 3, 1), "Early bird ends")], Token);
        await Pane.SetTicketAsync(id, TicketState.Bought, Token);
        var read = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.SetCostAsync(id, new CostDto(899m, " eur "), Token)).Value).Value;

        Assert.Equal(new PlaceDto("Kinepolis Antwerp", false), read.Place);
        Assert.Equal("https://techorama.be", read.Link);
        Assert.Equal("Aspire in production", read.WhatToLearn);
        Assert.Equal([new KeyDateDto(new DateOnly(2026, 3, 1), "Early bird ends")], read.KeyDates);
        Assert.Equal(TicketState.Bought, read.Ticket);
        Assert.Equal(new CostDto(899m, "EUR"), read.Cost);
    }

    [Fact]
    public async Task An_online_event_reads_as_online()
    {
        var id = await Add("dotNET Friday");

        var read = await Pane.SetPlaceAsync(id, new PlaceDto(null, true), Token);

        Assert.Equal(new PlaceDto(null, true), Assert.IsType<Ok<KnowledgeEventDto>>(read.Value).Value.Place);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Kinepolis", true)]
    public async Task A_place_that_is_neither_or_both_is_refused(string? venue, bool online)
    {
        var id = await Add("Techorama Belgium");

        var read = await Pane.SetPlaceAsync(id, new PlaceDto(venue, online), Token);

        Assert.Equal("events.knowledge-event.place-is-venue-or-online", Assert.IsType<Failure>(read.Value).Error.Code);
    }

    [Fact]
    public async Task A_key_date_without_a_label_is_refused_and_keeps_the_key_dates()
    {
        var id = await Add("Techorama Belgium");
        await Pane.SetKeyDatesAsync(id, [new KeyDateDto(new DateOnly(2026, 3, 1), "Early bird ends")], Token);

        var read = await Pane.SetKeyDatesAsync(id, [new KeyDateDto(new DateOnly(2026, 4, 1), " ")], Token);

        Assert.Equal("events.knowledge-event.key-date-has-a-label", Assert.IsType<Failure>(read.Value).Error.Code);
        Assert.Equal("Early bird ends", Assert.Single(Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.GetAsync(id, Token)).Value).Value.KeyDates).Label);
    }

    [Fact]
    public async Task A_negative_cost_is_refused()
    {
        var id = await Add("Techorama Belgium");

        var read = await Pane.SetCostAsync(id, new CostDto(-1m, "EUR"), Token);

        Assert.Equal("events.knowledge-event.cost-not-negative-with-currency", Assert.IsType<Failure>(read.Value).Error.Code);
    }

    // --- AC-14 The verdict --------------------------------------------------------------

    [Fact]
    public async Task A_verdict_waits_until_the_event_is_attended()
    {
        var id = await Add("Techorama Belgium");
        var going = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.MoveToAsync(id, KnowledgeEventState.Going, Token)).Value).Value;

        var early = await Pane.SetVerdictAsync(id, "Worth it", Token);
        await Pane.MoveToAsync(id, KnowledgeEventState.Attended, Token);
        var attended = await Pane.SetVerdictAsync(id, "Worth it", Token);

        Assert.False(going.VerdictOffered);
        Assert.Equal("events.knowledge-event.verdict-waits-for-the-event", Assert.IsType<Failure>(early.Value).Error.Code);
        Assert.True(Assert.IsType<Ok<KnowledgeEventDto>>(attended.Value).Value.VerdictOffered);
        Assert.Equal("Worth it", Assert.IsType<Ok<KnowledgeEventDto>>(attended.Value).Value.Verdict);
    }

    // --- AC-12 Series -------------------------------------------------------------------

    [Fact]
    public async Task A_new_series_needs_a_name()
    {
        var started = await Pane.StartSeriesAsync(" ", cancellationToken: Token);

        Assert.Equal("events.event-series.has-a-name", Assert.IsType<Failure>(started.Value).Error.Code);
        Assert.Empty(await Pane.ListSeriesAsync(Token));
    }

    [Fact]
    public async Task An_event_added_with_its_series_lists_the_series_other_editions()
    {
        var series = Assert.IsType<Ok<EventSeriesDto>>((await Pane.StartSeriesAsync("Techorama", "Techorama vzw", "https://techorama.be", Token)).Value).Value;
        var last = Assert.IsType<Ok<KnowledgeEventDto>>((await Pane.AddAsync("Techorama 2025", series.Id, Token)).Value).Value;
        await Pane.AddAsync("Unrelated", cancellationToken: Token);

        var added = await Pane.AddAsync("Techorama 2026", series.Id, Token);

        Assert.Equal(series, Assert.IsType<Ok<KnowledgeEventDto>>(added.Value).Value.Series);
        var edition = Assert.Single(Assert.IsType<Ok<KnowledgeEventDto>>(added.Value).Value.OtherEditions);
        Assert.Equal(last.Id, edition.Id);
        Assert.Equal("Techorama", Assert.Single(Assert.Single(await Pane.ListAsync(Token)).Events, e => e.Id == Assert.IsType<Ok<KnowledgeEventDto>>(added.Value).Value.Id).SeriesName);
    }

    [Fact]
    public async Task An_unknown_series_is_refused()
    {
        var id = await Add("Techorama 2026");

        var set = await Pane.SetSeriesAsync(id, Guid.NewGuid(), Token);
        var added = await Pane.AddAsync("Techorama 2027", Guid.NewGuid(), Token);

        Assert.Equal("event_series.not_found", Assert.IsType<Failure>(set.Value).Error.Code);
        Assert.Equal("event_series.not_found", Assert.IsType<Failure>(added.Value).Error.Code);
    }

    [Fact]
    public async Task Series_list_in_name_order()
    {
        await Pane.StartSeriesAsync("Techorama", cancellationToken: Token);
        await Pane.StartSeriesAsync("dotNET Friday", cancellationToken: Token);

        Assert.Equal(["dotNET Friday", "Techorama"], (await Pane.ListSeriesAsync(Token)).Select(s => s.Name));
    }
}
