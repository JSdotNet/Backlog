using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Features.GetInbox;
using Backlog.Modules.Inbox.Features.ListPendingNotes;
using Backlog.Modules.Inbox.Features.ReceiveNote;
using Backlog.Modules.Inbox.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.UnitTests;

/// <summary>
/// A journal note: one day's <c>- HH:MM</c> lines the phone writes (local ADR 0092 §15,
/// .devbook/domain/inbox/domain.md#journal). It syncs as a note does, never shows in
/// the queue, and every pull of it is handed to the journal sink, which the Brain
/// answers by appending the day's new lines.
/// </summary>
public sealed class JournalNoteTests
{
    private static readonly DateTimeOffset Arrival = Items.Noon.AddMinutes(10);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_journal_from_the_phone_reaches_the_desktop_as_a_journal()
    {
        var store = new InMemoryInboxStore();

        var outcome = await Receive(store, Journal("- 09:12 coffee with Sam #personal"));

        Assert.Equal(InboxIntakeOutcome.Received, outcome);
        var item = Assert.Single(store.Items.Values);
        Assert.Equal(ContentKind.Journal, item.Kind);
        Assert.Equal("journal", item.KindSlug);
        Assert.True(item.IsNote);
        Assert.True(item.IsJournal);
        Assert.False(item.NotePushPending);
    }

    [Fact]
    public async Task A_journal_never_shows_in_the_queue()
    {
        var store = new InMemoryInboxStore();
        await Receive(store, Journal("- 09:12 coffee"));
        await Receive(store, new InboxNoteDto(Guid.CreateVersion7(), "A plain note", "body", "mobile", Items.Noon, Items.Noon));

        var snapshot = await new GetInboxQueryHandler(store, store).Handle(new GetInboxQuery(), Cancellation);

        var shown = Assert.Single(snapshot.Items);
        Assert.Equal("A plain note", shown.Title);
    }

    [Fact]
    public async Task A_journal_is_never_waiting_for_triage()
    {
        var store = new InMemoryInboxStore();
        var journal = Journal("- 09:12 coffee");
        await Receive(store, journal);

        // Triage walks the queue's rows, so a journal the snapshot leaves out
        // is never put before the reader for a decision.
        var snapshot = await new GetInboxQueryHandler(store, store).Handle(new GetInboxQuery(), Cancellation);
        Assert.DoesNotContain(snapshot.Items, item => item.Id == journal.Id);
    }

    [Fact]
    public async Task Every_pull_of_a_journal_is_handed_to_the_sink_and_the_note_stays()
    {
        var store = new InMemoryInboxStore();
        var sink = new RecordingSink();
        var journal = Journal("- 09:12 coffee");

        await Receive(store, journal, sink);
        await Receive(store, journal with { BodyMd = "- 09:12 coffee\n- 10:40 [ ] call the bank #work", UpdatedAt = Items.Noon.AddMinutes(5) }, sink);

        Assert.Equal(2, sink.Delivered.Count);
        Assert.All(sink.Delivered, delivered => Assert.Equal("2026-12-01", delivered.Title));
        Assert.Equal("- 09:12 coffee\n- 10:40 [ ] call the bank #work", sink.Delivered[^1].BodyMd);
        Assert.Equal(journal.Id, sink.Delivered[^1].Id);

        var item = store.Items[journal.Id];
        Assert.Equal(InboxStatus.Unprocessed, item.Status);
        Assert.False(item.NotePushPending);
    }

    [Fact]
    public async Task A_photo_is_fetched_before_the_journal_is_handed_over_and_goes_with_it()
    {
        var store = new InMemoryInboxStore();
        var sink = new RecordingSink();
        var photo = TestFile.Jpeg("12-30 IMG_0042.jpg");
        var files = new FakeAttachmentFiles();
        var handler = new ReceiveNoteCommandHandler(store, new FakeTimeProvider(Arrival), new FakeAttachmentSource().Holding(photo), files, journal: sink);
        var replication = new InboxNoteReplication(handler, new ListPendingNotesQueryHandler(store), new MarkNotesPushedCommandHandler(store));

        await replication.ReceiveAsync(Journal("- 12:30 Lunch walk") with { Attachments = [photo.Named] }, Cancellation);

        var file = Assert.Single(Assert.Single(sink.Delivered).Files);
        Assert.Equal("12-30 IMG_0042.jpg", file.Name);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.NotNull(file.LocalPath);
        Assert.True(files.Files.ContainsKey(file.LocalPath));
    }

    [Fact]
    public async Task A_plain_note_is_never_handed_to_the_sink()
    {
        var store = new InMemoryInboxStore();
        var sink = new RecordingSink();

        await Receive(store, new InboxNoteDto(Guid.CreateVersion7(), "A plain note", "- 09:12 coffee", "mobile", Items.Noon, Items.Noon), sink);

        Assert.Empty(sink.Delivered);
    }

    [Fact]
    public async Task A_failing_sink_never_fails_the_pull()
    {
        var store = new InMemoryInboxStore();

        var outcome = await Receive(store, Journal("- 09:12 coffee"), new ThrowingSink());

        Assert.Equal(InboxIntakeOutcome.Received, outcome);
        Assert.Single(store.Items.Values);
    }

    [Fact]
    public async Task On_start_the_last_week_s_journals_not_archived_are_handed_to_the_sink_oldest_day_first()
    {
        var store = new InMemoryInboxStore();
        var today = Journal("- 09:12 coffee");
        var yesterday = Journal("- 22:10 late walk") with { Title = "2026-11-30" };
        var archived = Journal("- 08:00 gone") with { Title = "2026-11-29" };
        var weekAgo = Journal("- 07:00 just in") with { Title = "2026-11-24" };
        var older = Journal("- 07:00 long ago") with { Title = "2026-11-23" };
        await Receive(store, today);
        await Receive(store, yesterday);
        await Receive(store, archived);
        await Receive(store, weekAgo);
        await Receive(store, older);
        await Receive(store, new InboxNoteDto(Guid.CreateVersion7(), "A plain note", "- 09:12 coffee", "mobile", Items.Noon, Items.Noon));
        store.Items[archived.Id].Archive(Arrival);
        var sink = new RecordingSink();

        var handed = await CatchUp(store, sink).CatchUpAsync(Cancellation);

        // A week back and today; an older day is left alone.
        Assert.Equal(3, handed);
        Assert.Equal(["2026-11-24", "2026-11-30", "2026-12-01"], sink.Delivered.Select(note => note.Title));
        Assert.Equal("- 22:10 late walk", sink.Delivered[1].BodyMd);
    }

    [Fact]
    public async Task The_start_up_catch_up_survives_a_failing_sink_and_a_host_without_one()
    {
        var store = new InMemoryInboxStore();
        await Receive(store, Journal("- 09:12 coffee"));
        await Receive(store, Journal("- 10:00 standup") with { Title = "2026-11-30" });

        Assert.Equal(0, await CatchUp(store, new ThrowingSink()).CatchUpAsync(Cancellation));
        Assert.Equal(0, await CatchUp(store, sink: null).CatchUpAsync(Cancellation));
    }

    [Fact]
    public async Task Start_runs_the_catch_up_once()
    {
        var store = new InMemoryInboxStore();
        await Receive(store, Journal("- 09:12 coffee"));
        var sink = new RecordingSink();
        using var catchUp = CatchUp(store, sink);

        catchUp.Start();
        catchUp.Start();
        await catchUp.Run!;

        Assert.Single(sink.Delivered);
    }

    private static InboxJournalCatchUp CatchUp(InMemoryInboxStore store, IInboxJournalSink? sink)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 7, 30, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        var services = new ServiceCollection()
            .AddSingleton<IInboxItemRepository>(store)
            .AddSingleton<TimeProvider>(clock);
        if (sink is not null) services.AddSingleton(sink);
        return new InboxJournalCatchUp(services.BuildServiceProvider());
    }

    private static InboxNoteDto Journal(string body) =>
        new(Guid.CreateVersion7(), "2026-12-01", body, "mobile", Items.Noon, Items.Noon, Kind: "journal");

    private static async Task<InboxIntakeOutcome> Receive(InMemoryInboxStore store, InboxNoteDto note, IInboxJournalSink? sink = null)
    {
        var replication = new InboxNoteReplication(
            new ReceiveNoteCommandHandler(store, new FakeTimeProvider(Arrival), journal: sink),
            new ListPendingNotesQueryHandler(store),
            new MarkNotesPushedCommandHandler(store));

        return await replication.ReceiveAsync(note, Cancellation);
    }

    private sealed class RecordingSink : IInboxJournalSink
    {
        public List<InboxJournalNote> Delivered { get; } = [];

        public Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default)
        {
            Delivered.Add(note);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingSink : IInboxJournalSink
    {
        public Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default) =>
            throw new IOException("The Brain's folder is gone.");
    }
}
