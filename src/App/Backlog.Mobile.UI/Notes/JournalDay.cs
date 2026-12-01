using System.Globalization;

namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// One day of the journal as the phone's past days list it
/// (<c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>): the day its
/// journal note is titled with, how many lines it holds, how many of them were
/// written as tasks — still waiting (<c>[ ]</c>) or already sent (<c>[&gt;]</c>) —
/// and the words of its first line.
/// </summary>
/// <param name="Day">The day, read from the journal note's title.</param>
/// <param name="Entries">The day's lines, in the order written.</param>
public sealed record JournalDay(DateOnly Day, IReadOnlyList<JournalEntry> Entries)
{
    /// <summary>How many lines the day holds.</summary>
    public int EntryCount => Entries.Count;

    /// <summary>How many of the day's lines were written as tasks.</summary>
    public int TaskCount => Entries.Count(entry => entry.IsTask || entry.IsSent);

    /// <summary>The words of the day's first line, or empty for a day with none.</summary>
    public string FirstLine => Entries.Count > 0 ? Entries[0].Text : string.Empty;

    /// <summary>
    /// The day a journal note's title names, <c>yyyy-MM-dd</c>
    /// (<see cref="JournalLine.TitleOf"/>); false for any other title.
    /// </summary>
    public static bool TryParseTitle(string? title, out DateOnly day) =>
        DateOnly.TryParseExact(title, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

    /// <summary>
    /// The days of <paramref name="journals"/>, newest first, each journal note read
    /// once; a note whose title names no day is left out, and of two notes naming one
    /// day — two phones each started one — the oldest is kept, the one the projection
    /// writes to (<see cref="NoteViewProjection.Journal"/>).
    /// </summary>
    public static IReadOnlyList<JournalDay> Of(IEnumerable<NoteViewRow> journals)
    {
        ArgumentNullException.ThrowIfNull(journals);

        return
        [
            .. journals
                .Select(row => (Row: row, Ok: TryParseTitle(row.Title, out var day), Day: day))
                .Where(found => found.Ok)
                .GroupBy(found => found.Day)
                .Select(group => group.OrderBy(found => found.Row.Note.CreatedAt).ThenBy(found => found.Row.Id).First())
                .OrderByDescending(found => found.Day)
                .Select(found => new JournalDay(found.Day, JournalLine.Parse(found.Row.Body))),
        ];
    }

    /// <summary>
    /// The lines of the day whose words hold <paramref name="query"/>, ignoring case;
    /// every line for a blank query.
    /// </summary>
    public IReadOnlyList<JournalEntry> Matching(string? query)
    {
        var words = query?.Trim();
        if (string.IsNullOrEmpty(words)) return Entries;

        return [.. Entries.Where(entry => entry.Text.Contains(words, StringComparison.CurrentCultureIgnoreCase))];
    }
}
