using Backlog.Modules.Capture.Contracts;
using Backlog.Modules.Capture.Contracts.DataTransferObjects;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.Services;
using Backlog.Modules.Capture.Ports;
using Backlog.SharedKernel.Changes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Capture.UnitTests;

/// <summary>
/// One run over the sources the reader has switched on.
/// <para>
/// The run owns every rule between an adapter and the Inbox: which of what an
/// adapter found is new — decided by handing each entry over under a
/// deterministic id and counting only the ones the receiving side had not seen
/// — what each source's line says, and how one source's failure stays that
/// source's. The adapters and the delivery are fakes here, so what is under
/// test is the run and nothing it talks to.
/// </para>
/// </summary>
public sealed class RunCaptureHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 14, 8, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Nothing_enabled_reports_an_empty_run()
    {
        var handler = Handler(new FakeSettings(), new FakeDelivery());

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.True(reported.NothingEnabled);
        Assert.Empty(reported.Sources);
        Assert.Equal(0, reported.TotalNewItems);
        Assert.Equal(Now, reported.RanAt);
    }

    [Fact]
    public async Task An_enabled_source_with_no_adapter_reports_zero_new_items_and_says_so()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        var handler = Handler(settings, new FakeDelivery());

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        var source = Assert.Single(reported.Sources);
        Assert.Equal(CaptureSourceKind.YouTube, source.Kind);
        Assert.Equal(0, source.NewItems);
        Assert.Contains("YouTube", source.Message, StringComparison.Ordinal);
        Assert.Contains("no adapter", source.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(reported.NothingEnabled);
    }

    [Fact]
    public async Task Only_enabled_sources_are_run()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        settings.SetEnabled(CaptureSourceKind.Email, true);
        var handler = Handler(settings, new FakeDelivery());

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(
            [CaptureSourceKind.Website, CaptureSourceKind.Email],
            reported.Sources.Select(source => source.Kind).ToArray());
    }

    [Fact]
    public async Task A_registered_adapter_is_called_with_its_source()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        settings.SetTargets(CaptureSourceKind.YouTube, ["https://www.youtube.com/@dotnet"]);
        var adapter = new RecordingAdapter(CaptureSourceKind.YouTube, Entry("a"), Entry("b"), Entry("c"));
        var handler = Handler(settings, new FakeDelivery(), adapter);

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.NotNull(adapter.Received);
        Assert.Equal(["https://www.youtube.com/@dotnet"], adapter.Received.Targets);

        var source = Assert.Single(reported.Sources);
        Assert.Equal(3, source.NewItems);
        Assert.Equal(3, reported.TotalNewItems);
        Assert.Equal("YouTube: 3 new items.", source.Message);
    }

    [Fact]
    public async Task Each_entry_is_delivered_under_a_deterministic_id_with_what_the_adapter_found()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var delivery = new FakeDelivery();
        var published = Now.AddDays(-2);
        var entry = new CapturedEntry("https://example.org/post/1", "A post", "https://example.org/post/1", "The body.", published);
        var handler = Handler(settings, delivery, new RecordingAdapter(CaptureSourceKind.Website, entry));

        await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);

        var item = Assert.Single(delivery.Delivered);
        Assert.Equal(CaptureIds.For(CaptureSourceKind.Website, "https://example.org/post/1"), item.Id);
        Assert.Equal(CaptureSourceKind.Website, item.Kind);
        Assert.Equal("A post", item.Title);
        Assert.Equal("https://example.org/post/1", item.SourceUrl);
        Assert.Equal("The body.", item.BodyMd);
        Assert.Equal(published, item.CapturedAt);
    }

    [Fact]
    public async Task An_entry_the_source_did_not_date_is_stamped_with_now()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var delivery = new FakeDelivery();
        var handler = Handler(settings, delivery, new RecordingAdapter(CaptureSourceKind.Website, new CapturedEntry("undated", "Undated", null, null, PublishedAt: null)));

        await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);

        Assert.Equal(Now, Assert.Single(delivery.Delivered).CapturedAt);
    }

    /// <summary>The whole point of the id: the second run over the same feed
    /// hands the same ids over, the receiving side already has them, and the
    /// run counts nothing new.</summary>
    [Fact]
    public async Task Entries_the_receiving_side_already_holds_are_not_counted_as_new()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        var delivery = new FakeDelivery();
        var handler = Handler(settings, delivery, new RecordingAdapter(CaptureSourceKind.YouTube, Entry("a"), Entry("b")));

        var first = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var firstRun = Assert.IsType<Ok<RunCapture.Response>>(first.Value).Value;
        var second = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var secondRun = Assert.IsType<Ok<RunCapture.Response>>(second.Value).Value;

        Assert.Equal(2, firstRun.TotalNewItems);
        Assert.Equal(0, secondRun.TotalNewItems);
        Assert.Equal("YouTube: 0 new items.", Assert.Single(secondRun.Sources).Message);
        Assert.Equal(4, delivery.Offered.Count);
    }

    [Fact]
    public async Task An_entry_with_no_title_is_skipped_rather_than_delivered()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var delivery = new FakeDelivery();
        var handler = Handler(settings, delivery, new RecordingAdapter(
            CaptureSourceKind.Website,
            new CapturedEntry("blank", "   ", null, null, null),
            Entry("kept")));

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal("Entry kept", Assert.Single(delivery.Offered).Title);
        Assert.Equal(1, reported.TotalNewItems);
    }

    [Fact]
    public async Task An_entry_the_receiving_side_ignored_is_not_counted()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var delivery = new FakeDelivery { Answer = CaptureDeliveryOutcome.Ignored };
        var handler = Handler(settings, delivery, new RecordingAdapter(CaptureSourceKind.Website, Entry("a")));

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(0, reported.TotalNewItems);
    }

    [Fact]
    public async Task The_adapters_notes_follow_the_count_on_the_sources_line()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var adapter = new RecordingAdapter(
            CaptureSourceKind.Website,
            new CaptureSourceFindings([Entry("a")], ["https://x: no feed found", "https://y: timed out"]));
        var handler = Handler(settings, new FakeDelivery(), adapter);

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(
            "Website: 1 new item · https://x: no feed found · https://y: timed out.",
            Assert.Single(reported.Sources).Message);
    }

    [Fact]
    public async Task An_adapter_that_throws_does_not_fail_the_run()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var handler = Handler(settings, new FakeDelivery(), new ThrowingAdapter(CaptureSourceKind.YouTube, "The feed timed out."));

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(2, reported.Sources.Count);

        var failed = reported.Sources.Single(source => source.Kind == CaptureSourceKind.YouTube);
        Assert.Equal(0, failed.NewItems);
        Assert.Contains("The feed timed out.", failed.Message, StringComparison.Ordinal);

        // The source after the one that failed still got its turn.
        var website = reported.Sources.Single(source => source.Kind == CaptureSourceKind.Website);
        Assert.Contains("no adapter", website.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A delivery failing part-way is reported on that source's line
    /// with the count so far intact: the entries before it did land, and a
    /// line saying nothing did would leave the pane unrefreshed over items that
    /// are there.</summary>
    [Fact]
    public async Task A_delivery_that_throws_is_that_sources_line_and_keeps_the_count_delivered_before_it()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var delivery = new FakeDelivery { ThrowOn = "b", ThrowMessage = "The store is locked." };
        var handler = Handler(
            settings,
            delivery,
            new RecordingAdapter(CaptureSourceKind.YouTube, Entry("a"), Entry("b"), Entry("c")),
            new RecordingAdapter(CaptureSourceKind.Website, Entry("d")));

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        var failed = reported.Sources.Single(source => source.Kind == CaptureSourceKind.YouTube);
        Assert.Equal(1, failed.NewItems);
        Assert.Equal("YouTube: 1 new item · The store is locked.", failed.Message);

        var website = reported.Sources.Single(source => source.Kind == CaptureSourceKind.Website);
        Assert.Equal(1, website.NewItems);
        Assert.Equal(2, reported.TotalNewItems);
    }

    /// <summary>The run is written down as it is reported — one entry per
    /// source it looked at, with that source's count and line — so the panel's
    /// "last capture" reads the same sentence the pane showed.</summary>
    [Fact]
    public async Task The_run_is_written_to_the_log_as_it_was_reported()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        settings.SetEnabled(CaptureSourceKind.Website, true);
        var log = new FakeLog();
        var handler = Handler(settings, new FakeDelivery(), log, new RecordingAdapter(CaptureSourceKind.YouTube, Entry("a"), Entry("b")));

        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        var run = Assert.Single(log.Recorded);
        Assert.Same(reported, run);
        Assert.Equal(Now, run.RanAt);
        Assert.Collection(
            run.Sources,
            youtube => Assert.Equal((CaptureSourceKind.YouTube, 2, "YouTube: 2 new items."), (youtube.Kind, youtube.NewItems, youtube.Message)),
            website => Assert.Equal((CaptureSourceKind.Website, 0), (website.Kind, website.NewItems)));
    }

    /// <summary>An empty run is still a run that happened; the log gets it
    /// and keeps nothing per source, since no source was looked at.</summary>
    [Fact]
    public async Task A_run_with_nothing_enabled_is_still_written_down_as_empty()
    {
        var log = new FakeLog();
        var handler = Handler(new FakeSettings(), new FakeDelivery(), log);

        await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(log.Recorded).NothingEnabled);
    }

    [Fact]
    public async Task Cancellation_ends_the_run_rather_than_becoming_a_sources_line()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        using var cancellation = new CancellationTokenSource();
        var handler = Handler(settings, new FakeDelivery(), new CancellingAdapter(CaptureSourceKind.YouTube, cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => handler.Handle(new RunCapture.Command(), cancellation.Token));
    }

    /// <summary>The Capture button's run writes the Inbox as the system, one change set for the
    /// run (local ADR 0086 §7), whatever the gesture that pressed it had open.</summary>
    [Fact]
    public async Task A_run_writes_as_the_system_in_one_change_set()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        var adapter = new ChangeSetReadingAdapter(CaptureSourceKind.YouTube);

        using (ChangeContext.Begin(ChangeActor.Person, "pressing Capture"))
        {
            await Handler(settings, new FakeDelivery(), adapter).Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        }

        Assert.Equal(ChangeActor.System, adapter.Read?.Actor);
        Assert.Equal("running capture", adapter.Read?.Label);
        Assert.Null(ChangeContext.Current);
    }

    /// <summary>An import the person asked for is their change set, unless the gesture that asked
    /// opened one already.</summary>
    [Fact]
    public async Task An_import_is_the_persons_change_set_unless_one_is_open()
    {
        var only = new MonitoredSource(CaptureSourceKind.Import, Enabled: true, Targets: ["todo.md"]);
        var alone = new ChangeSetReadingAdapter(CaptureSourceKind.Import);
        await Handler(new FakeSettings(), new FakeDelivery(), alone).Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);

        var within = new ChangeSetReadingAdapter(CaptureSourceKind.Import);
        using (ChangeContext.Begin(ChangeActor.Agent, "an agent's import"))
        {
            await Handler(new FakeSettings(), new FakeDelivery(), within).Handle(RunCapture.Command.Import("todo.md"), TestContext.Current.CancellationToken);
        }

        Assert.Equal((ChangeActor.Person, "importing into the Inbox"), (alone.Read?.Actor, alone.Read?.Label));
        Assert.Equal((ChangeActor.Agent, "an agent's import"), (within.Read?.Actor, within.Read?.Label));
    }

    /// <summary>An import is run with its file whatever the settings say, and
    /// on its own: the switched-on monitors are not looked at.</summary>
    [Fact]
    public async Task A_run_given_one_source_looks_at_that_source_alone()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.YouTube, true);
        var youtube = new RecordingAdapter(CaptureSourceKind.YouTube, Entry("v"));
        var import = new RecordingAdapter(CaptureSourceKind.Import, Entry("a"));
        var log = new FakeLog();
        var only = new MonitoredSource(CaptureSourceKind.Import, Enabled: true, Targets: ["C:/exports/todo.md"]);

        var result = await Handler(settings, new FakeDelivery(), log, youtube, import).Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Null(youtube.Received);
        Assert.Same(only, import.Received);
        Assert.Equal(CaptureSourceKind.Import, Assert.Single(reported.Sources).Kind);
        Assert.Same(reported, Assert.Single(log.Recorded));
    }

    [Fact]
    public async Task An_imports_line_names_its_tool_and_counts_what_was_already_known()
    {
        var delivery = new FakeDelivery();
        var findings = new CaptureSourceFindings([Entry("a"), Entry("b"), Entry("c")], []) { Label = "Import (microsoft-todo)" };
        var import = new RecordingAdapter(CaptureSourceKind.Import, findings);
        var only = new MonitoredSource(CaptureSourceKind.Import, true, ["todo.md"]);
        var handler = Handler(new FakeSettings(), delivery, import);

        var first = await handler.Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);
        var firstRun = Assert.IsType<Ok<RunCapture.Response>>(first.Value).Value;
        var second = await handler.Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);
        var secondRun = Assert.IsType<Ok<RunCapture.Response>>(second.Value).Value;

        Assert.Equal("Import (microsoft-todo): 3 new items · 0 already known.", Assert.Single(firstRun.Sources).Message);
        Assert.Equal("Import (microsoft-todo): 0 new items · 3 already known.", Assert.Single(secondRun.Sources).Message);
        Assert.Equal(0, secondRun.TotalNewItems);
    }

    [Fact]
    public async Task An_import_is_taken_whole_however_many_items_it_holds()
    {
        var entries = Enumerable.Range(1, 30).Select(number => Entry($"{number}")).ToArray();
        var import = new RecordingAdapter(CaptureSourceKind.Import, entries);
        var only = new MonitoredSource(CaptureSourceKind.Import, true, ["todo.md"]);
        var delivery = new FakeDelivery();

        var result = await Handler(new FakeSettings(), delivery, import)
            .Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(entries.Select(entry => entry.Title), delivery.Delivered.Select(item => item.Title));
        Assert.Equal("Import: 30 new items · 0 already known.", Assert.Single(reported.Sources).Message);
    }

    [Fact]
    public async Task An_item_whose_list_is_missing_counts_as_new_and_the_line_names_the_list()
    {
        var facts = new CaptureFacts(null, [], null, "Someday/Maybe");
        var findings = new CaptureSourceFindings(
            [Entry("a") with { Facts = facts }, Entry("b") with { Facts = facts }],
            ["Item 3 \"Buy oat milk\": its meta block is never closed — add a line with just ``` after its last key"]);
        var import = new RecordingAdapter(CaptureSourceKind.Import, findings);
        var delivery = new FakeDelivery { Answer = CaptureDeliveryOutcome.DeliveredUnfiled };

        var result = await Handler(new FakeSettings(), delivery, import)
            .Handle(new RunCapture.Command(new MonitoredSource(CaptureSourceKind.Import, true, ["todo.md"])), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        var line = Assert.Single(reported.Sources);
        Assert.Equal(2, line.NewItems);
        Assert.Equal(
            "Import: 2 new items · 0 already known · Item 3 \"Buy oat milk\": its meta block is never closed — add a line with just ``` after its last key · no list is called \"Someday/Maybe\", so what was meant for it landed unfiled.",
            line.Message);
    }

    /// <summary>The facts an adapter read travel to the delivery untouched.</summary>
    [Fact]
    public async Task An_entrys_facts_are_handed_to_the_delivery()
    {
        var facts = new CaptureFacts("youtube", ["home"], "maria", "Errands");
        var import = new RecordingAdapter(CaptureSourceKind.Import, Entry("a") with { Facts = facts });
        var delivery = new FakeDelivery();

        await Handler(new FakeSettings(), delivery, import)
            .Handle(new RunCapture.Command(new MonitoredSource(CaptureSourceKind.Import, true, ["todo.md"])), TestContext.Current.CancellationToken);

        var item = Assert.Single(delivery.Delivered);
        Assert.Same(facts, item.Facts);
        Assert.Equal(CaptureIds.For(CaptureSourceKind.Import, "a"), item.Id);
    }

    /// <summary>An event page's dates, place and watched page ride on the
    /// entry's facts and reach the delivery as they were read — the Inbox side
    /// is the one that knows what to keep of them.</summary>
    [Fact]
    public async Task An_entrys_event_facts_reach_the_delivery_unchanged()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.EventPage, true);
        var facts = new CaptureFacts(ContentKind: null, Tags: [], Person: null, List: null)
        {
            Event = new CaptureEventFacts(
                new CaptureEventDate(new DateOnly(2026, 11, 27), new TimeOnly(16, 30), TimeSpan.FromHours(1)),
                new CaptureEventDate(new DateOnly(2026, 11, 27)),
                "Nieuwegein",
                "https://dotnetfriday.nl/",
                "DotnetFriday")
        };
        var adapter = new RecordingAdapter(CaptureSourceKind.EventPage, Entry("eventbrite:2003121143262") with { Facts = facts });
        var delivery = new FakeDelivery();

        await Handler(settings, OfferingEverything, delivery, new FakeLog(), adapter).Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);

        var item = Assert.Single(delivery.Delivered);
        Assert.Same(facts, item.Facts);
        Assert.Equal(
            new CaptureEventFacts(
                new CaptureEventDate(new DateOnly(2026, 11, 27), new TimeOnly(16, 30), TimeSpan.FromHours(1)),
                new CaptureEventDate(new DateOnly(2026, 11, 27)),
                "Nieuwegein",
                "https://dotnetfriday.nl/",
                "DotnetFriday"),
            item.Facts!.Event);
    }

    /// <summary>The <c>events</c> flag off withdraws the event page source: the
    /// Capture button's run does not read it, and the choice stored for it is
    /// left exactly as it was for the day the area comes back.</summary>
    [Fact]
    public async Task A_source_that_is_not_offered_is_not_run_and_its_stored_choice_is_kept()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.Website, true);
        settings.SetEnabled(CaptureSourceKind.EventPage, true);
        settings.SetTargets(CaptureSourceKind.EventPage, ["https://dotnetfriday.nl/"]);
        var eventPage = new RecordingAdapter(CaptureSourceKind.EventPage, Entry("e"));
        var website = new RecordingAdapter(CaptureSourceKind.Website, Entry("w"));
        var availability = new FakeAvailability(withdrawn: CaptureSourceKind.EventPage);

        var result = await Handler(settings, availability, new FakeDelivery(), new FakeLog(), eventPage, website)
            .Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Null(eventPage.Received);
        Assert.NotNull(website.Received);
        Assert.Equal(CaptureSourceKind.Website, Assert.Single(reported.Sources).Kind);

        var stored = settings.Current.For(CaptureSourceKind.EventPage);
        Assert.True(stored.Enabled);
        Assert.Equal(["https://dotnetfriday.nl/"], stored.Targets);
    }

    /// <summary>Offered again, the same stored source is read on the next press.</summary>
    [Fact]
    public async Task A_source_offered_again_is_run_from_the_choice_that_was_kept()
    {
        var settings = new FakeSettings();
        settings.SetEnabled(CaptureSourceKind.EventPage, true);
        var eventPage = new RecordingAdapter(CaptureSourceKind.EventPage, Entry("e"));
        var availability = new FakeAvailability(withdrawn: CaptureSourceKind.EventPage);
        var handler = Handler(settings, availability, new FakeDelivery(), new FakeLog(), eventPage);

        await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        Assert.Null(eventPage.Received);

        availability.Withdrawn.Clear();
        var result = await handler.Handle(new RunCapture.Command(), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.NotNull(eventPage.Received);
        Assert.Equal(CaptureSourceKind.EventPage, Assert.Single(reported.Sources).Kind);
    }

    /// <summary>A run given one source is run as asked: what is offered is the
    /// Capture button's question about the stored sources, not a filter on an
    /// import somebody started with a file.</summary>
    [Fact]
    public async Task A_run_given_one_source_is_not_filtered_by_what_is_offered()
    {
        var import = new RecordingAdapter(CaptureSourceKind.Import, Entry("a"));
        var only = new MonitoredSource(CaptureSourceKind.Import, Enabled: true, Targets: ["todo.md"]);
        var availability = new FakeAvailability(withdrawn: CaptureSourceKind.Import);

        var result = await Handler(new FakeSettings(), availability, new FakeDelivery(), new FakeLog(), import)
            .Handle(new RunCapture.Command(only), TestContext.Current.CancellationToken);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Same(only, import.Received);
        Assert.Equal(CaptureSourceKind.Import, Assert.Single(reported.Sources).Kind);
    }

    /// <summary>A feed is not news on the day it is added: a site whose feed
    /// lists every page it has would fill the Inbox in one press. The first
    /// look at a target hands over its newest few and passes over the rest for
    /// good.</summary>
    [Fact]
    public async Task The_first_look_at_a_target_delivers_its_newest_entries_and_passes_over_the_rest()
    {
        var delivery = new FakeDelivery();
        var ledger = new FakeLedger();
        var website = new RecordingAdapter(CaptureSourceKind.Website, Feed(Site, 8));

        var result = await Run(Website(Site), delivery, ledger, website);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal(["Entry 0", "Entry 1", "Entry 2", "Entry 3", "Entry 4"], delivery.Delivered.Select(item => item.Title).ToArray());
        Assert.Equal(3, ledger.PassedOverAt(CaptureSourceKind.Website, Site)!.Count);
        var line = Assert.Single(reported.Sources);
        Assert.Equal(5, line.NewItems);
        Assert.Equal(
            $"Website: 5 new items · {Site}: first look, so only the newest 5 of its 8 entries — the rest were already there.",
            line.Message);
    }

    /// <summary>After the first look only what arrived since counts: what was
    /// delivered is already known, and what was passed over stays passed over.</summary>
    [Fact]
    public async Task A_later_run_delivers_only_what_the_target_added_since()
    {
        var delivery = new FakeDelivery();
        var ledger = new FakeLedger();
        await Run(Website(Site), delivery, ledger, new RecordingAdapter(CaptureSourceKind.Website, Feed(Site, 8)));

        var fresh = Entry("fresh") with { Target = Site, PublishedAt = Now };
        var result = await Run(Website(Site), delivery, ledger, new RecordingAdapter(CaptureSourceKind.Website, [fresh, .. Feed(Site, 8)]));
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;

        Assert.Equal("Entry fresh", delivery.Delivered[^1].Title);
        Assert.Equal(6, delivery.Delivered.Count);
        Assert.Equal("Website: 1 new item.", Assert.Single(reported.Sources).Message);
    }

    /// <summary>A site that publishes its whole archive at once after the first
    /// look — a rebuild, a feed that changed its ids — still lands a bounded
    /// number per run, the newest, and the line says what was passed over.</summary>
    [Fact]
    public async Task A_run_takes_at_most_twenty_new_entries_from_one_target()
    {
        var delivery = new FakeDelivery();
        var ledger = new FakeLedger();
        ledger.Record(CaptureSourceKind.Website, Site, []);
        var website = new RecordingAdapter(CaptureSourceKind.Website, Feed(Site, 30));

        var result = await Run(Website(Site), delivery, ledger, website);
        var reported = Assert.IsType<Ok<RunCapture.Response>>(result.Value).Value;
        var again = await Run(Website(Site), delivery, ledger, website);
        var againRun = Assert.IsType<Ok<RunCapture.Response>>(again.Value).Value;

        Assert.Equal(20, delivery.Delivered.Count);
        Assert.Equal("Entry 0", delivery.Delivered[0].Title);
        Assert.Equal("Entry 19", delivery.Delivered[^1].Title);
        Assert.Equal(
            $"Website: 20 new items · {Site}: more than 20 new entries at once, so the older ones were passed over.",
            Assert.Single(reported.Sources).Message);
        Assert.Equal("Website: 0 new items.", Assert.Single(againRun.Sources).Message);
    }

    [Fact]
    public async Task Each_target_gets_its_own_first_look()
    {
        var delivery = new FakeDelivery();
        var other = "https://other.example.org";
        var website = new RecordingAdapter(CaptureSourceKind.Website, [.. Feed(Site, 8), .. Feed(other, 8, prefix: "o")]);

        await Run(Website(Site, other), delivery, new FakeLedger(), website);

        Assert.Equal(10, delivery.Delivered.Count);
    }

    /// <summary>A page with no feed today may grow one; the day it does is
    /// still its first look, not a reason to take everything.</summary>
    [Fact]
    public async Task A_target_that_gave_no_entries_has_not_had_its_first_look()
    {
        var delivery = new FakeDelivery();
        var ledger = new FakeLedger();
        await Run(Website(Site), delivery, ledger, new RecordingAdapter(CaptureSourceKind.Website, new CaptureSourceFindings([], [$"{Site}: no feed found"])));
        Assert.Null(ledger.PassedOverAt(CaptureSourceKind.Website, Site));

        await Run(Website(Site), delivery, ledger, new RecordingAdapter(CaptureSourceKind.Website, Feed(Site, 8)));

        Assert.Equal(5, delivery.Delivered.Count);
    }

    [Fact]
    public async Task The_first_look_takes_the_newest_by_date_whatever_order_the_feed_lists_them()
    {
        var delivery = new FakeDelivery();
        var website = new RecordingAdapter(CaptureSourceKind.Website, [.. Feed(Site, 8).Reverse()]);

        await Run(Website(Site), delivery, new FakeLedger(), website);

        Assert.Equal(["Entry 0", "Entry 1", "Entry 2", "Entry 3", "Entry 4"], delivery.Delivered.Select(item => item.Title).ToArray());
    }

    private const string Site = "https://www.example.org";

    private static MonitoredSource Website(params string[] targets) => new(CaptureSourceKind.Website, true, targets);

    /// <summary><paramref name="count"/> entries at one target, newest first by
    /// an hour each, the way a feed lists them.</summary>
    private static CapturedEntry[] Feed(string target, int count, string prefix = "") =>
        [.. Enumerable.Range(0, count).Select(index =>
            Entry($"{prefix}{index}") with { Target = target, PublishedAt = Now.AddHours(-1 - index) })];

    private static Task<JSdotNet.Results.Result<RunCapture.Response>> Run(
        MonitoredSource source, ICaptureDelivery delivery, ICaptureTargetLedger ledger, params ICaptureSourceAdapter[] adapters) =>
        new RunCaptureHandler(new FakeSettings(), OfferingEverything, adapters, delivery, new FakeLog(), ledger, new FakeTimeProvider(Now))
            .Handle(new RunCapture.Command(source), TestContext.Current.CancellationToken);

    private static RunCaptureHandler Handler(ICaptureSourceSettings settings, ICaptureDelivery delivery, params ICaptureSourceAdapter[] adapters) =>
        Handler(settings, delivery, new FakeLog(), adapters);

    private static RunCaptureHandler Handler(ICaptureSourceSettings settings, ICaptureDelivery delivery, ICaptureRunLog log, params ICaptureSourceAdapter[] adapters) =>
        Handler(settings, OfferingEverything, delivery, log, adapters);

    private static RunCaptureHandler Handler(
        ICaptureSourceSettings settings,
        ICaptureSourceAvailability availability,
        ICaptureDelivery delivery,
        ICaptureRunLog log,
        params ICaptureSourceAdapter[] adapters) =>
        new(settings, availability, adapters, delivery, log, new FakeLedger(), new FakeTimeProvider(Now));

    /// <summary>Every kind offered: the run's rules without the area gate in
    /// front of them, which the tests that are about the gate swap in.</summary>
    private static FakeAvailability OfferingEverything => new();

    /// <summary>Which kinds are withdrawn, held in a set a test can change
    /// between two presses.</summary>
    private sealed class FakeAvailability(params CaptureSourceKind[] withdrawn) : ICaptureSourceAvailability
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public HashSet<CaptureSourceKind> Withdrawn { get; } = [.. withdrawn];

        public bool IsOffered(CaptureSourceKind kind) => !Withdrawn.Contains(kind);
    }

    /// <summary>The ledger as a dictionary. Keeping it across a restart is the
    /// store's business and is tested with the store.</summary>
    private sealed class FakeLedger : ICaptureTargetLedger
    {
        private readonly Dictionary<(CaptureSourceKind, string), HashSet<Guid>> _targets = [];

        public IReadOnlySet<Guid>? PassedOverAt(CaptureSourceKind kind, string target) =>
            _targets.GetValueOrDefault((kind, target));

        public void Record(CaptureSourceKind kind, string target, IReadOnlyCollection<Guid> passedOver) =>
            _targets[(kind, target)] = [.. passedOver];
    }

    /// <summary>The log as a list of what was handed to it. Reading it back
    /// per source is the store's business and is tested with the store.</summary>
    private sealed class FakeLog : ICaptureRunLog
    {
        public event Action? Changed
        {
            add { }
            remove { }
        }

        public List<RunCapture.Response> Recorded { get; } = [];

        public CaptureRunLogEntry? LastRunFor(CaptureSourceKind kind) => null;

        public IReadOnlyList<CaptureRunLogEntry> EntriesFor(CaptureSourceKind kind) => [];

        public void Record(RunCapture.Response run) => Recorded.Add(run);
    }

    private static CapturedEntry Entry(string id) =>
        new(id, $"Entry {id}", $"https://example.org/{id}", null, Now.AddHours(-1));

    private sealed class FakeSettings : ICaptureSourceSettings
    {
        public event Action? Changed;

        public CaptureSourceSettings Current { get; private set; } = new();

        public string SettingsPath => "memory";

        public string? SetEnabled(CaptureSourceKind kind, bool enabled)
        {
            Current = Current with
            {
                Sources = [.. Current.Sources.Select(source =>
                    source.Kind == kind ? source with { Enabled = enabled } : source)]
            };
            Changed?.Invoke();
            return null;
        }

        public string? SetTargets(CaptureSourceKind kind, IReadOnlyList<string> targets)
        {
            Current = Current with
            {
                Sources = [.. Current.Sources.Select(source =>
                    source.Kind == kind ? source with { Targets = targets } : source)]
            };
            Changed?.Invoke();
            return null;
        }
    }

    /// <summary>The receiving side, remembered rather than stored: an id seen
    /// before is already known, which is exactly the Inbox's rule.</summary>
    private sealed class FakeDelivery : ICaptureDelivery
    {
        private readonly HashSet<Guid> _known = [];

        public List<CaptureItem> Offered { get; } = [];

        public List<CaptureItem> Delivered { get; } = [];

        public CaptureDeliveryOutcome? Answer { get; init; }

        public string? ThrowOn { get; init; }

        public string ThrowMessage { get; init; } = "Delivery failed.";

        public Task<CaptureDeliveryOutcome> DeliverAsync(CaptureItem item, CancellationToken cancellationToken = default)
        {
            Offered.Add(item);

            if (ThrowOn is not null && item.Title == $"Entry {ThrowOn}") throw new InvalidOperationException(ThrowMessage);
            if (Answer is { } answer) return Task.FromResult(answer);
            if (!_known.Add(item.Id)) return Task.FromResult(CaptureDeliveryOutcome.AlreadyKnown);

            Delivered.Add(item);
            return Task.FromResult(CaptureDeliveryOutcome.Delivered);
        }
    }

    private sealed class RecordingAdapter(CaptureSourceKind kind, CaptureSourceFindings findings) : ICaptureSourceAdapter
    {
        public RecordingAdapter(CaptureSourceKind kind, params CapturedEntry[] entries)
            : this(kind, new CaptureSourceFindings(entries, []))
        {
        }

        public CaptureSourceKind Kind => kind;

        public MonitoredSource? Received { get; private set; }

        public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default)
        {
            Received = source;
            return Task.FromResult(findings);
        }
    }

    /// <summary>An adapter that finds nothing and notes the change set it ran in.</summary>
    private sealed class ChangeSetReadingAdapter(CaptureSourceKind kind) : ICaptureSourceAdapter
    {
        public CaptureSourceKind Kind => kind;

        public ChangeSet? Read { get; private set; }

        public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default)
        {
            Read = ChangeContext.Current;
            return Task.FromResult(new CaptureSourceFindings([], []));
        }
    }

    private sealed class ThrowingAdapter(CaptureSourceKind kind, string message) : ICaptureSourceAdapter
    {
        public CaptureSourceKind Kind => kind;

        public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException(message);
    }

    private sealed class CancellingAdapter(CaptureSourceKind kind, CancellationTokenSource cancellation) : ICaptureSourceAdapter
    {
        public CaptureSourceKind Kind => kind;

        public Task<CaptureSourceFindings> RunAsync(MonitoredSource source, CancellationToken cancellationToken = default)
        {
            cancellation.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CaptureSourceFindings.Empty);
        }
    }
}
