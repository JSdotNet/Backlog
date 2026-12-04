using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone Inbox as today's stream: All holds the day's journal lines, captures,
/// notes and meetings and folds earlier days' waiting captures into a tray; the other
/// chips narrow to one kind.
/// </summary>
public sealed class PhoneInboxListTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly PhoneCaptureRow Capture =
        new(new InboxItem(Guid.CreateVersion7(), "Buy filters", "mobile", Noon.AddMinutes(-30)), Pending: null);

    private static readonly NoteViewRow Note = Row("Release plan", "ship on Friday", Noon.AddMinutes(-10), noteKind: null);

    private static readonly NoteViewRow Meeting = Row("Weekly sync", "agreed the scope", Noon, noteKind: "meeting");

    // The day's stream, read on a phone ten hours ahead of UTC: noon UTC is 22:00 on
    // the 7th there, and 15:00 UTC on the 6th is already 01:00 on the 7th.
    private static readonly TimeZoneInfo Phone = TimeZoneInfo.CreateCustomTimeZone("Phone+10", TimeSpan.FromHours(10), "Phone+10", "Phone+10");
    private static readonly DateOnly Today = new(2026, 10, 7);

    private static readonly PhoneCaptureRow LateNightCapture =
        new(new InboxItem(Guid.CreateVersion7(), "Late-night idea", "mobile", new DateTimeOffset(2026, 10, 6, 15, 0, 0, TimeSpan.Zero)), Pending: null);

    private static readonly PhoneCaptureRow EarlierCapture =
        new(new InboxItem(Guid.CreateVersion7(), "Old capture", "mobile", new DateTimeOffset(2026, 10, 6, 10, 0, 0, TimeSpan.Zero)), Pending: null);

    private static readonly NoteViewRow EarlierNote = Row("Old note", "from yesterday", new DateTimeOffset(2026, 10, 6, 10, 0, 0, TimeSpan.Zero), noteKind: null);

    private static readonly NoteViewRow TodaysJournal = Journal(
        "2026-10-07",
        "- 08:00 [>] Sent one\n- 21:45 Coffee with Ana #work\n  a continuation, not a line\n- 22:05 [ ] Book flights #phone",
        photos: ["21-45 cup.jpg"]);

    private static PhoneInboxStream Stream(PhoneInboxFilter filter, NoteViewRow? journal = null) =>
        PhoneInboxList.Of(
            [Capture, LateNightCapture, EarlierCapture],
            [Note, Meeting, EarlierNote],
            journal ?? TodaysJournal,
            filter,
            Today,
            Phone);

    [Fact]
    public void All_is_todays_lines_captures_notes_and_meetings_newest_first()
    {
        var rows = Stream(PhoneInboxFilter.All).Rows;

        Assert.Equal(
            ["Book flights", "Weekly sync", "Release plan", "Coffee with Ana", "Buy filters", "Sent one", "Late-night idea"],
            rows.Select(row => row.Title));
        Assert.Equal(
            [PhoneInboxKind.JournalLine, PhoneInboxKind.Meeting, PhoneInboxKind.Note, PhoneInboxKind.JournalLine,
             PhoneInboxKind.Capture, PhoneInboxKind.JournalLine, PhoneInboxKind.Capture],
            rows.Select(row => row.Kind));
    }

    [Fact]
    public void All_gathers_captures_from_earlier_days_into_the_tray_not_the_stream()
    {
        var stream = Stream(PhoneInboxFilter.All);

        Assert.Equal(["Old capture"], stream.Earlier.Select(row => row.Item.Title));
        Assert.DoesNotContain(stream.Rows, row => row.Title == "Old capture");
    }

    [Fact]
    public void Journal_is_todays_lines_only_and_has_no_tray()
    {
        var stream = Stream(PhoneInboxFilter.Journal);

        Assert.Equal(["Book flights", "Coffee with Ana", "Sent one"], stream.Rows.Select(row => row.Title));
        Assert.Empty(stream.Earlier);
    }

    [Fact]
    public void Captures_is_every_capture_on_its_way_newest_first_and_has_no_tray()
    {
        var stream = Stream(PhoneInboxFilter.Captures);

        Assert.Equal(["Buy filters", "Late-night idea", "Old capture"], stream.Rows.Select(row => row.Title));
        Assert.Empty(stream.Earlier);
    }

    [Theory]
    [InlineData(PhoneInboxFilter.Notes, new[] { "Release plan", "Old note" })]
    [InlineData(PhoneInboxFilter.Meetings, new[] { "Weekly sync" })]
    public void Notes_and_meetings_hold_every_item_of_their_kind_whatever_its_day(PhoneInboxFilter filter, string[] expected)
    {
        Assert.Equal(expected, Stream(filter).Rows.Select(row => row.Title));
    }

    [Fact]
    public void A_line_is_placed_at_its_stamp_on_the_phones_clock_today()
    {
        var line = Stream(PhoneInboxFilter.Journal).Rows.Single(row => row.Title == "Coffee with Ana");

        Assert.Equal(new DateTimeOffset(2026, 10, 7, 21, 45, 0, TimeSpan.FromHours(10)), line.At);
    }

    [Fact]
    public void A_line_carries_the_marks_it_was_written_with()
    {
        var lines = Stream(PhoneInboxFilter.Journal).Rows.ToDictionary(row => row.Title, row => row.Line!);

        Assert.Equal("work", lines["Coffee with Ana"].Entry.Life);
        Assert.True(lines["Coffee with Ana"].HasPhoto);
        Assert.True(lines["Book flights"].Entry.IsTask);
        Assert.Null(lines["Book flights"].Entry.Life);
        Assert.False(lines["Book flights"].HasPhoto);
        Assert.True(lines["Sent one"].Entry.IsSent);
        Assert.Equal("21:45", lines["Coffee with Ana"].Entry.Time);
    }

    [Fact]
    public void Each_line_has_its_own_key_that_holds_from_one_read_to_the_next()
    {
        var first = Stream(PhoneInboxFilter.Journal).Rows.Select(row => row.Id).ToList();
        var second = Stream(PhoneInboxFilter.Journal).Rows.Select(row => row.Id).ToList();

        Assert.Equal(first, second);
        Assert.Equal(3, first.Distinct().Count());
        Assert.DoesNotContain(TodaysJournal.Id, first);
    }

    [Fact]
    public void Another_days_journal_gives_no_lines()
    {
        var yesterdays = Journal("2026-10-06", "- 09:00 Yesterday's line", photos: []);

        Assert.Empty(Stream(PhoneInboxFilter.Journal, yesterdays).Rows);
    }

    [Fact]
    public void The_journal_note_itself_is_never_a_row()
    {
        var stream = PhoneInboxList.Of([], [Note, TodaysJournal], TodaysJournal, PhoneInboxFilter.All, Today, Phone);

        Assert.DoesNotContain(stream.Rows, row => row.Id == TodaysJournal.Id);
        Assert.Equal(4, stream.Rows.Count);
    }

    [Fact]
    public void No_journal_yet_gives_no_lines()
    {
        var stream = PhoneInboxList.Of([Capture], [], journal: null, PhoneInboxFilter.All, Today, Phone);

        Assert.Equal(["Buy filters"], stream.Rows.Select(row => row.Title));
    }

    private static NoteViewRow Journal(string day, string body, IReadOnlyList<string> photos)
    {
        var at = new DateTimeOffset(2026, 10, 7, 12, 30, 0, TimeSpan.Zero);
        IReadOnlyList<AttachmentMetadata> files = [.. photos.Select(name => new AttachmentMetadata(Guid.CreateVersion7(), name, "image/jpeg", 10, "sha"))];
        var row = Row(day, body, at, noteKind: NoteFold.JournalKind);
        return row with { Note = row.Note with { Attachments = files.Count > 0 ? files : null } };
    }

    private static NoteViewRow Row(string title, string body, DateTimeOffset at, string? noteKind) =>
        new(Guid.CreateVersion7(), at, DeletedAt: null, ServerTimestamp: 1, new TaskPayload(
            title, body, "note", "draft", "medium", 0, null, at, "mobile", null, null, null, null, null, null, null, null, null, null,
            [], [], [], [], [], [], NoteKind: noteKind));
}
