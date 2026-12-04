using System.Buffers.Binary;
using System.Globalization;

using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Mobile.UI.Services;

/// <summary>The kind chip pressed above the phone Inbox: one at a time, All by default
/// (<c>.devbook/design/interaction-guidelines.md#phone-inbox</c>).</summary>
public enum PhoneInboxFilter
{
    All,
    Journal,
    Captures,
    Notes,
    Meetings
}

/// <summary>What a row of the phone Inbox is: a capture this phone made, a note or
/// meeting from <c>note_view</c>, or a line of today's journal.</summary>
public enum PhoneInboxKind
{
    Capture,
    Note,
    Meeting,
    JournalLine
}

/// <summary>One of this phone's captures: what the service has, or a capture still in
/// the outbox — in which case <paramref name="Pending"/> is its entry — with the phone's
/// own edits laid over it. <paramref name="Change"/> is the newest edit or Delete of it
/// still on its way.</summary>
public sealed record PhoneCaptureRow(InboxItem Item, OutboxEntry? Pending, OutboxEntry? Change = null)
{
    /// <summary>What the row is waiting for: the capture itself, else a change to it.</summary>
    public OutboxEntry? Waiting => Pending ?? Change;
}

/// <summary>
/// One line of today's journal as the Inbox stream shows it: read-only, so it carries
/// what the line says and nothing to act on.
/// </summary>
/// <param name="Id">The row's key, the same on every read: the journal note's id with
/// the line's place in it folded in. Lines are only ever appended, so a line keeps its
/// place and its key.</param>
/// <param name="Entry">The line as <see cref="JournalLine.Parse"/> reads it, its marks
/// included.</param>
/// <param name="At">Its stamp, today on the phone's clock.</param>
/// <param name="HasPhoto">A photo was sent with it (<see cref="JournalLine.PhotoTimes"/>).</param>
public sealed record PhoneJournalLine(Guid Id, JournalEntry Entry, DateTimeOffset At, bool HasPhoto);

/// <summary>One row of the phone Inbox: a capture, a note, or a journal line — only one.</summary>
public sealed record PhoneInboxRow
{
    private PhoneInboxRow(PhoneCaptureRow? capture, NoteViewRow? note, PhoneJournalLine? line)
    {
        Capture = capture;
        Note = note;
        Line = line;
    }

    public static PhoneInboxRow Of(PhoneCaptureRow capture) => new(capture ?? throw new ArgumentNullException(nameof(capture)), null, null);

    public static PhoneInboxRow Of(NoteViewRow note) => new(null, note ?? throw new ArgumentNullException(nameof(note)), null);

    public static PhoneInboxRow Of(PhoneJournalLine line) => new(null, null, line ?? throw new ArgumentNullException(nameof(line)));

    public PhoneCaptureRow? Capture { get; }

    public NoteViewRow? Note { get; }

    public PhoneJournalLine? Line { get; }

    public Guid Id => Capture?.Item.Id ?? Note?.Id ?? Line!.Id;

    public PhoneInboxKind Kind =>
        Capture is not null ? PhoneInboxKind.Capture
        : Line is not null ? PhoneInboxKind.JournalLine
        : Note!.IsMeeting ? PhoneInboxKind.Meeting
        : PhoneInboxKind.Note;

    public string Title => Capture?.Item.Title ?? Note?.Title ?? Line!.Entry.Text;

    /// <summary>What the list is ordered by: when a capture was made, when a note last
    /// changed, the stamp a journal line was written with.</summary>
    public DateTimeOffset At => Capture?.Item.CapturedAt ?? Note?.UpdatedAt ?? Line!.At;
}

/// <summary>
/// The phone Inbox as one read gives it: the rows under the chip pressed, and — on All
/// only — the captures from earlier days the desktop has not taken in yet, which the
/// Inbox folds into one tray row above the stream rather than into it.
/// </summary>
/// <param name="Rows">The stream, newest first.</param>
/// <param name="Earlier">The earlier days' waiting captures, newest first; empty under
/// every chip but All.</param>
public sealed record PhoneInboxStream(IReadOnlyList<PhoneInboxRow> Rows, IReadOnlyList<PhoneCaptureRow> Earlier);

/// <summary>
/// The phone Inbox's one list (<c>.devbook/domain/inbox/features.md#notes-on-the-phone</c>):
/// the captures this phone made that the desktop has not taken in, beside every note and
/// meeting the phone holds, newest first, narrowed by the kind chip pressed. The phone
/// keeps no rule beyond that; the rows are the callers'.
/// </summary>
public static class PhoneInboxList
{
    /// <summary>
    /// The phone Inbox as today's stream (<c>/inbox</c>), read on the phone's clock in
    /// <paramref name="zone"/>.
    /// <list type="bullet">
    /// <item><b>All</b>: today's journal lines, today's captures, and the notes and
    /// meetings that changed today, newest first. Captures from earlier days still on
    /// their way come back apart, as <see cref="PhoneInboxStream.Earlier"/>.</item>
    /// <item><b>Journal</b>: today's lines only.</item>
    /// <item><b>Captures</b>, <b>Notes</b>, <b>Meetings</b>: every item of the kind,
    /// whatever its day, newest first.</item>
    /// </list>
    /// <paramref name="journal"/> is today's journal note, or null when there is none
    /// yet; a note of another day gives no lines, because the phone shows no other day's
    /// journal. The journal note itself is never a row: it is no Inbox note to the person
    /// (local ADR 0076 §7).
    /// </summary>
    public static PhoneInboxStream Of(
        IEnumerable<PhoneCaptureRow> captures,
        IEnumerable<NoteViewRow> notes,
        NoteViewRow? journal,
        PhoneInboxFilter filter,
        DateOnly today,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(captures);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(zone);

        var captureRows = captures.ToList();
        var noteRows = notes.Where(note => !note.IsJournal).Select(PhoneInboxRow.Of);
        var lineRows = LinesOf(journal, today, zone).Select(PhoneInboxRow.Of);

        // A stamp ahead of today, from a clock that ran fast, is today's rather than
        // a day the stream never shows.
        bool FallsToday(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime) >= today;

        IEnumerable<PhoneInboxRow> rows = filter switch
        {
            PhoneInboxFilter.Journal => lineRows,
            PhoneInboxFilter.Captures => captureRows.Select(PhoneInboxRow.Of),
            PhoneInboxFilter.Notes or PhoneInboxFilter.Meetings => noteRows.Where(row => Shows(filter, row.Kind)),
            _ => lineRows
                .Concat(captureRows.Where(capture => FallsToday(capture.Item.CapturedAt)).Select(PhoneInboxRow.Of))
                .Concat(noteRows.Where(row => FallsToday(row.At))),
        };

        IReadOnlyList<PhoneCaptureRow> earlier = filter is PhoneInboxFilter.All
            ? [.. captureRows.Where(capture => !FallsToday(capture.Item.CapturedAt)).OrderByDescending(capture => capture.Item.CapturedAt)]
            : [];

        return new PhoneInboxStream([.. rows.OrderByDescending(row => row.At)], earlier);
    }

    private static IEnumerable<PhoneJournalLine> LinesOf(NoteViewRow? journal, DateOnly today, TimeZoneInfo zone)
    {
        if (journal is null || !string.Equals(journal.Title, JournalLine.TitleOf(today), StringComparison.Ordinal)) return [];

        var photos = JournalLine.PhotoTimes(journal.Attachments.Select(file => file.Name));

        return JournalLine.Parse(journal.Body).Select((entry, index) =>
        {
            var local = today.ToDateTime(TimeOnly.ParseExact(entry.Time, "HH:mm", CultureInfo.InvariantCulture));
            var at = new DateTimeOffset(local, zone.GetUtcOffset(local));
            return new PhoneJournalLine(KeyOf(journal.Id, index), entry, at, photos.Contains(entry.Time));
        });
    }

    /// <summary>The note's id with the line's place folded into its last four bytes:
    /// distinct per line, never the note's own, and the same on every read.</summary>
    private static Guid KeyOf(Guid note, int index)
    {
        Span<byte> bytes = stackalloc byte[16];
        note.TryWriteBytes(bytes);
        var tail = BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]) ^ (index + 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[12..], tail);
        return new Guid(bytes);
    }

    private static bool Shows(PhoneInboxFilter filter, PhoneInboxKind kind) =>
        filter == PhoneInboxFilter.Notes ? kind is PhoneInboxKind.Note : kind is PhoneInboxKind.Meeting;
}
