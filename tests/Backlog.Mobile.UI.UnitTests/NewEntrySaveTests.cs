using System.Net;

using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.Services;
using Backlog.Mobile.UI.TalkNotes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The editor's save by type (scope §11 Q3): a new entry's words go where its type
/// says — a stamped line in today's journal, an Inbox capture, a note, or a meeting —
/// each written on the phone first. Blank words save nothing, and a write that fails
/// throws so the page keeps the words.
/// </summary>
public sealed class NewEntrySaveTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 12, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly TalkNoteFiles _files = new(TestFolders.Create());
    private readonly TestAttachmentPicker _picker = new();
    private readonly FailingDeviceStore _store = new();
    private readonly DeviceOutbox _outbox;
    private readonly NoteViewProjection _notes;
    private readonly NewEntrySave _save;

    public NewEntrySaveTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);

        // Nothing answers, so every write stays in the outbox where the test reads it.
        var sync = new CloudSyncClient(new HttpClient(new Unreachable()) { BaseAddress = new Uri("https://sync.test") });
        _outbox = new DeviceOutbox(
            _store,
            [new CaptureOutboxKind(sync), new TalkNoteOutboxKind(sync, _files), new NoteOutboxKind(sync, _files)],
            _clock);
        _notes = new NoteViewProjection(new InMemoryNoteViewStore(), _outbox, sync, _clock);
        _save = new NewEntrySave(_notes, _outbox, new TalkNoteComposer(_files, _outbox, _clock), _files);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _notes.Dispose();
        _outbox.Dispose();
    }

    [Fact]
    public async Task A_journal_entry_is_a_stamped_line_in_todays_journal()
    {
        var id = await _save.SaveAsync(NewEntryType.Journal, "  Coffee with Sam ", [], Cancellation);

        var journal = _notes.Journal(new DateOnly(2026, 12, 1));
        Assert.NotNull(journal);
        Assert.Equal(journal.Id, id);
        Assert.Equal("- 09:12 Coffee with Sam", journal.Body);
    }

    [Fact]
    public async Task A_journal_entry_s_file_is_attached_under_the_line_s_time()
    {
        var file = await StageAsync("receipt.md");

        await _save.SaveAsync(NewEntryType.Journal, "Lunch receipt", [file], Cancellation);

        var journal = _notes.Journal(new DateOnly(2026, 12, 1))!;
        Assert.Equal(["09-12 receipt.md"], journal.Attachments.Select(attachment => attachment.Name));
    }

    [Fact]
    public async Task A_capture_with_words_alone_is_queued_as_one_Inbox_capture()
    {
        var id = await _save.SaveAsync(NewEntryType.Capture, "Ask for the slides", [], Cancellation);

        var entry = Assert.Single(_outbox.Entries);
        Assert.Equal(CaptureOutboxKind.Token, entry.Kind);
        Assert.Equal(entry.Id, id);
        Assert.Equal("Ask for the slides", CaptureOutboxKind.Read(entry).Title);
        Assert.Empty(_notes.Notes());
    }

    [Fact]
    public async Task A_capture_with_a_file_is_queued_as_a_talk_note_carrying_it()
    {
        var file = await StageAsync("handout.md");

        await _save.SaveAsync(NewEntryType.Capture, "Handout from the talk", [file], Cancellation);

        var entry = Assert.Single(_outbox.Entries);
        Assert.Equal(TalkNoteOutboxKind.Token, entry.Kind);
        var capture = TalkNoteOutboxKind.Read(entry).Capture;
        Assert.Equal("Handout from the talk", capture.Title);
        Assert.Equal(["handout.md"], capture.Attachments!.Select(attachment => attachment.Name));
    }

    [Fact]
    public async Task A_note_is_created_with_the_words_as_its_body()
    {
        var file = await StageAsync("agenda.md");

        var id = await _save.SaveAsync(NewEntryType.Note, "Release plan\nship on Friday", [file], Cancellation);

        var note = _notes.Find(id!.Value);
        Assert.NotNull(note);
        Assert.False(note.IsMeeting);
        Assert.False(note.IsJournal);
        Assert.Equal("Release plan\nship on Friday", note.Body);
        Assert.Equal(["agenda.md"], note.Attachments.Select(attachment => attachment.Name));
    }

    [Fact]
    public async Task A_meeting_is_created_in_one_write_with_the_words_as_its_body()
    {
        var id = await _save.SaveAsync(NewEntryType.Meeting, "Agreed the scope", [], Cancellation);

        var meeting = _notes.Find(id!.Value);
        Assert.NotNull(meeting);
        Assert.True(meeting.IsMeeting);
        Assert.Equal("Agreed the scope", meeting.Body);
        Assert.Single(_outbox.Entries);
    }

    [Theory]
    [InlineData(NewEntryType.Journal)]
    [InlineData(NewEntryType.Capture)]
    [InlineData(NewEntryType.Note)]
    [InlineData(NewEntryType.Meeting)]
    public async Task Blank_words_save_nothing(NewEntryType type)
    {
        var id = await _save.SaveAsync(type, "  \n ", [], Cancellation);

        Assert.Null(id);
        Assert.Empty(_outbox.Entries);
        Assert.Empty(_notes.Notes());
        Assert.Empty(_notes.Journals());
    }

    [Theory]
    [InlineData(NewEntryType.Journal)]
    [InlineData(NewEntryType.Capture)]
    [InlineData(NewEntryType.Note)]
    [InlineData(NewEntryType.Meeting)]
    public async Task A_write_that_fails_throws_and_saves_nothing(NewEntryType type)
    {
        _store.Fail = true;

        await Assert.ThrowsAsync<IOException>(() => _save.SaveAsync(type, "Kept on the page", [], Cancellation));

        Assert.Empty(_outbox.Entries);
        Assert.Empty(_notes.Notes());
    }

    /// <summary>A file moved into the outbox folder for a write that then failed is let
    /// go, so nothing is left there that no entry will ever send.</summary>
    [Theory]
    [InlineData(NewEntryType.Journal)]
    [InlineData(NewEntryType.Note)]
    public async Task A_failed_write_lets_its_prepared_file_go(NewEntryType type)
    {
        var file = await StageAsync("notes.md");
        _store.Fail = true;

        await Assert.ThrowsAsync<IOException>(() => _save.SaveAsync(type, "With a file", [file], Cancellation));

        Assert.False(File.Exists(_files.OutboxPath(file.Id)));
    }

    private Task<DraftAttachment> StageAsync(string name) =>
        _files.StageAsync(_picker.Text(name, "text/markdown", $"contents of {name}"), 0, Cancellation);

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }

    /// <summary>The phone's database refusing a write, as a full or locked disk does.</summary>
    private sealed class FailingDeviceStore : IDeviceStore
    {
        private readonly InMemoryDeviceStore _inner = new();

        public bool Fail { get; set; }

        public IReadOnlyList<OutboxEntry> ReadOutbox() => _inner.ReadOutbox();

        public Task AddAsync(OutboxEntry entry, CancellationToken cancellationToken = default) =>
            Fail ? Task.FromException(new IOException("The database is locked.")) : _inner.AddAsync(entry, cancellationToken);

        public Task UpdateAsync(OutboxEntry entry, CancellationToken cancellationToken = default) => _inner.UpdateAsync(entry, cancellationToken);

        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default) => _inner.RemoveAsync(id, cancellationToken);

        public CachedInbox? ReadInbox() => _inner.ReadInbox();

        public Task SaveInboxAsync(CachedInbox inbox, CancellationToken cancellationToken = default) => _inner.SaveInboxAsync(inbox, cancellationToken);
    }
}
