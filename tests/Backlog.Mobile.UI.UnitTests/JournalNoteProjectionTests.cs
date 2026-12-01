using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.TalkNotes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone's journal (local ADR 0076 §7,
/// .devbook/domain/inbox/features.md#journal-on-the-phone): one journal note a day,
/// titled with the day, each line stamped <c>- HH:MM</c> and added as its last line,
/// saved on the phone first and pushed as a note document of the journal kind. It is
/// no Inbox note: the Inbox's note list leaves it out.
/// </summary>
public sealed class JournalNoteProjectionTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 12, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly ScriptedTaskService _service = new();
    private readonly DeviceOutbox _outbox;
    private readonly NoteViewProjection _notes;

    public JournalNoteProjectionTests()
    {
        var sync = new CloudSyncClient(new HttpClient(new Handler(_service)) { BaseAddress = new Uri("https://sync.test") });
        _outbox = new DeviceOutbox(new InMemoryDeviceStore(), [new NoteOutboxKind(sync, new TalkNoteFiles(TestFolders.Create()))], _clock);
        _notes = new NoteViewProjection(new InMemoryNoteViewStore(), _outbox, sync, _clock);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _notes.Dispose();
        _outbox.Dispose();
    }

    [Fact]
    public async Task The_day_s_first_line_creates_its_journal_note_and_the_next_lines_append()
    {
        var first = await _notes.AppendJournalLineAsync("coffee with Sam", "personal", cancellationToken: Cancellation);
        _clock.Advance(TimeSpan.FromMinutes(88));
        var second = await _notes.AppendJournalLineAsync("call the bank", "work", isTask: true, cancellationToken: Cancellation);

        Assert.Equal(first!.Id, second!.Id);
        Assert.True(second.IsJournal);
        Assert.Equal("2026-12-01", second.Title);
        Assert.Equal("- 09:12 coffee with Sam #personal\n- 10:40 [ ] call the bank #work", second.Body);
        Assert.Same(second, _notes.Journal(new DateOnly(2026, 12, 1)));

        await _outbox.WhenIdleAsync();

        var pushed = _service.Pushed.Last(change => change.Id == second.Id);
        Assert.Equal(NoteFold.NoteType, pushed.Task.Type);
        Assert.Equal(NoteFold.JournalKind, pushed.Task.NoteKind);
        Assert.Equal(second.Body, pushed.Task.ContentMd);
    }

    [Fact]
    public async Task A_new_day_starts_a_new_journal_note()
    {
        var today = await _notes.AppendJournalLineAsync("late", cancellationToken: Cancellation);
        _clock.Advance(TimeSpan.FromDays(1));
        var tomorrow = await _notes.AppendJournalLineAsync("early", cancellationToken: Cancellation);

        Assert.NotEqual(today!.Id, tomorrow!.Id);
        Assert.Equal(["2026-12-02", "2026-12-01"], _notes.Journals().Select(row => row.Title));
    }

    [Fact]
    public async Task A_journal_is_not_among_the_inbox_s_notes()
    {
        await _notes.AppendJournalLineAsync("coffee", cancellationToken: Cancellation);
        var note = await _notes.CreateAsync("Standup", null, cancellationToken: Cancellation);

        Assert.Equal(note, Assert.Single(_notes.Notes()));
        Assert.Single(_notes.Journals());
    }

    [Fact]
    public async Task Blank_words_write_nothing()
    {
        Assert.Null(await _notes.AppendJournalLineAsync("  \n ", cancellationToken: Cancellation));
        Assert.Empty(_notes.Journals());
    }

    [Fact]
    public void A_line_is_one_line_with_its_task_mark_and_life_tag()
    {
        Assert.Equal("- 07:05 [ ] buy a hinge", JournalLine.Format(new TimeOnly(7, 5), "  buy a\n hinge ", isTask: true));
        Assert.Equal("- 21:30 read #personal", JournalLine.Format(new TimeOnly(21, 30), "read", "Personal"));
        Assert.Equal("- 21:30 read #work", JournalLine.Format(new TimeOnly(21, 30), "read #work", "work"));
        Assert.Equal("- 21:30 read", JournalLine.Format(new TimeOnly(21, 30), "read", "elsewhere"));
        Assert.Null(JournalLine.Format(new TimeOnly(1, 0), " "));
    }

    private sealed class Handler(ScriptedTaskService service) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            service.AnswerAsync(request, cancellationToken);
    }
}
