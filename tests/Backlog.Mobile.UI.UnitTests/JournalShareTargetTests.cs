using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The <b>Journal</b> entry of the phone's share sheet
/// (.devbook/domain/inbox/features.md#share-to-journal): shared text or a link becomes a
/// <c>- HH:MM</c> line in today's journal note, a shared photo is attached to it under
/// the line's time and the line reads its file name, and the write is kept on the phone
/// first, as the Inbox's journal field's is. The app then lands on the Inbox, where the
/// line heads today's stream. The capture entry is left as it was.
/// </summary>
public sealed class JournalShareTargetTests
{
    /// <summary>Monday 30 November, twelve past nine, on a phone whose local zone is UTC.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 11, 30);

    [Fact]
    public void A_shared_link_becomes_a_timed_line_in_today_s_journal_and_lands_on_the_inbox()
    {
        var tasks = new ScriptedTaskService();
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open();

        host.Share.ShareToJournal("https://youtu.be/abc123", "How to fold a fitted sheet");

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));
        var journal = host.Service<NoteViewProjection>().Journal(Today);
        Assert.NotNull(journal);
        Assert.Equal("- 09:12 How to fold a fitted sheet https://youtu.be/abc123", journal.Body);
        Assert.EndsWith("/inbox", host.Navigation.Uri, StringComparison.Ordinal);

        // A journal line is no capture: nothing reaches the Inbox.
        Assert.Equal(0, host.Inbox.Created);
        app.WaitForAssertion(() => Assert.Equal(journal.Id, Assert.Single(tasks.Pushed).Id));
    }

    [Fact]
    public void A_share_before_the_app_was_drawn_is_added_to_the_journal_once()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));

        host.Share.ShareToJournal("Read the quarterly report");
        var app = host.Open();

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));
        Assert.Equal("- 09:12 Read the quarterly report", host.Service<NoteViewProjection>().Journal(Today)!.Body);
    }

    [Fact]
    public void A_second_share_is_appended_under_the_first()
    {
        var clock = new FakeTimeProvider(Now);
        using var host = ShellHost.Paired(clock: clock);
        var app = host.Open();

        host.Share.ShareToJournal("https://example.test/one");
        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));

        clock.Advance(TimeSpan.FromMinutes(23));
        host.Share.ShareToJournal("https://example.test/two");

        app.WaitForAssertion(() => Assert.Equal(2, app.FindAll("[data-testid='inbox-line']").Count));
        Assert.Equal(
            "- 09:12 https://example.test/one\n- 09:35 https://example.test/two",
            host.Service<NoteViewProjection>().Journal(Today)!.Body);
    }

    [Fact]
    public void A_shared_photo_is_attached_and_its_line_reads_the_file_name()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open();

        var photo = host.Picker.File("IMG_2041.jpg", "image/jpeg", File.ReadAllBytes(TestFolders.Fixture("slide-photo.jpg")));
        host.Share.ShareToJournal(text: null, photo: photo);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='inbox-line-photo']")));
        var journal = host.Service<NoteViewProjection>().Journal(Today)!;
        Assert.Equal("- 09:12 IMG_2041.jpg", journal.Body);
        Assert.Equal("09-12 IMG_2041.jpg", Assert.Single(journal.Attachments).Name);
    }

    [Fact]
    public void A_shared_photo_whose_journal_write_fails_leaves_no_copy_in_the_outbox_folder()
    {
        var store = new RefusingAddStore { Refuse = true };
        using var host = ShellHost.Paired(store: store, clock: new FakeTimeProvider(Now));
        var app = host.Open();

        var photo = host.Picker.File("IMG_2041.jpg", "image/jpeg", File.ReadAllBytes(TestFolders.Fixture("slide-photo.jpg")));
        host.Share.ShareToJournal(text: null, photo: photo);

        app.WaitForAssertion(() => Assert.Contains(
            "Couldn't add what was shared to the journal",
            app.Find("[data-testid='share-status']").TextContent,
            StringComparison.Ordinal));
        var outbox = host.Service<Backlog.Mobile.UI.TalkNotes.TalkNoteFiles>().OutboxFolder;
        Assert.True(!Directory.Exists(outbox) || Directory.GetFiles(outbox).Length == 0);
    }

    [Fact]
    public void A_shared_file_that_is_no_photo_is_not_kept_and_says_why()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open();

        host.Share.ShareToJournal(text: null, photo: host.Picker.File("minutes.pdf", "application/pdf", [1, 2, 3]));

        app.WaitForAssertion(() => Assert.Contains(
            "is not a photo",
            app.Find("[data-testid='share-status']").TextContent,
            StringComparison.Ordinal));
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
    }

    [Fact]
    public void A_share_with_no_signal_is_kept_on_the_phone_and_waits_to_sync()
    {
        var tasks = new ScriptedTaskService { State = InboxServiceState.Unreachable };
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open();

        host.Share.ShareToJournal("Jotted on the train");

        app.WaitForAssertion(() => Assert.Single(app.FindAll("[data-testid='inbox-line']")));
        var journal = host.Service<NoteViewProjection>().Journal(Today)!;
        Assert.Equal("- 09:12 Jotted on the train", journal.Body);
        app.WaitForAssertion(() => Assert.True(NoteOutboxKind.Holds(host.Outbox, journal.Id)));
    }

    [Fact]
    public void A_share_through_the_capture_entry_still_captures_to_the_inbox()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now));
        var app = host.Open();

        host.Share.Share("https://example.test/article");

        app.WaitForAssertion(() => Assert.Equal(1, host.Inbox.Created));
        Assert.Null(host.Service<NoteViewProjection>().Journal(Today));
    }

    /// <summary>A device store whose outbox refuses new entries while
    /// <see cref="Refuse"/> is set, as a full or locked database does.</summary>
    internal sealed class RefusingAddStore : IDeviceStore
    {
        private readonly InMemoryDeviceStore _inner = new();

        public bool Refuse { get; set; }

        public IReadOnlyList<OutboxEntry> ReadOutbox() => _inner.ReadOutbox();

        public Task AddAsync(OutboxEntry entry, CancellationToken cancellationToken = default) =>
            Refuse ? Task.FromException(new IOException("The database is full.")) : _inner.AddAsync(entry, cancellationToken);

        public Task UpdateAsync(OutboxEntry entry, CancellationToken cancellationToken = default) => _inner.UpdateAsync(entry, cancellationToken);

        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default) => _inner.RemoveAsync(id, cancellationToken);

        public CachedInbox? ReadInbox() => _inner.ReadInbox();

        public Task SaveInboxAsync(CachedInbox inbox, CancellationToken cancellationToken = default) => _inner.SaveInboxAsync(inbox, cancellationToken);
    }
}
