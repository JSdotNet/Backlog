using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>Which list a book is on (local ADR 0076 §6): its <c>status</c>.</summary>
public enum BrainBookStatus
{
    /// <summary><c>status: wishlist</c>, or any status that is not <c>read</c>.</summary>
    Wishlist,

    /// <summary><c>status: read</c>.</summary>
    Read,
}

/// <summary>
/// A <c>book</c> note as the Books shelf shows it (local ADR 0076 §6): its title
/// heading, its five fields and its body. Everything here is read from the note;
/// nothing is kept anywhere else.
/// </summary>
/// <param name="Path">The note's path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title heading, or its file name without one.</param>
/// <param name="Author">Its <c>author</c>; null when empty.</param>
/// <param name="Series">Its <c>series</c>; null for a standalone book.</param>
/// <param name="SeriesIndex">Its <c>series-index</c> as written; null when empty.</param>
/// <param name="Status">Its <c>status</c>.</param>
/// <param name="ReadMonths">Its <c>read</c> months, a scalar or a list, as written.</param>
/// <param name="Rating">Its <c>rating</c>, 1 to 5; null when empty or out of range.</param>
/// <param name="Note">Its body: the person's own note on the book.</param>
public sealed record BrainBook(
    string Path,
    string Title,
    string? Author,
    string? Series,
    string? SeriesIndex,
    BrainBookStatus Status,
    IReadOnlyList<string> ReadMonths,
    int? Rating,
    string Note)
{
    /// <summary>The note's first line that is not blank, for the shelf's row; empty
    /// for a book with no note.</summary>
    public string NoteLine =>
        Note.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? string.Empty;

    /// <summary>Whether the book is in no series.</summary>
    public bool Standalone => Series is null;
}

/// <summary>A book to add (local ADR 0076 §6): what the shelf's <b>Add book</b>
/// asks for.</summary>
/// <param name="Title">Its title; the note's heading and its file name.</param>
/// <param name="Author">Who wrote it; null or blank for nobody yet.</param>
/// <param name="Series">Its series; null or blank for a standalone book.</param>
/// <param name="SeriesIndex">Its place in the series; null or blank for none.</param>
/// <param name="Status">Read or Wishlist.</param>
public sealed record BrainBookDraft(
    string Title,
    string? Author,
    string? Series,
    string? SeriesIndex,
    BrainBookStatus Status);

/// <summary>
/// Reads and edits a <c>book</c> note (local ADR 0076 §6,
/// <c>.devbook/domain/brain/features.md#books</c>). Every edit lands in the note's
/// top <c>meta</c> block or its body, through <see cref="BrainNoteLinks"/>, so a
/// note the shelf changed differs from the one it read only in the fields it set.
/// </summary>
public static partial class BrainBooks
{
    /// <summary>The note <c>type</c> a book carries.</summary>
    public const string NoteType = "book";

    /// <summary>The template <b>Add book</b> starts from when the Brain has no
    /// <c>_templates/book.md</c>: the fields the shipped template carries.</summary>
    public const string FallbackTemplate =
        "# Book title\n\n```meta\ntype: book\nauthor:\nseries:\nseries-index:\nstatus: wishlist\nread:\nrating:\n```\n";

    /// <summary>The book <paramref name="text"/> is, at <paramref name="path"/>, or
    /// null when its top <c>meta</c> block does not say <c>type: book</c>, alone or
    /// in a list (<c>type: [book, recipe]</c>).</summary>
    public static BrainBook? Parse(string path, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var fields = BrainNoteLinks.ReadFields(text);
        if (!fields.TryGetValue("type", out var type) || !BrainConventions.HasType(type, NoteType)) return null;

        var status = string.Equals(Value(fields, "status"), "read", StringComparison.OrdinalIgnoreCase)
            ? BrainBookStatus.Read
            : BrainBookStatus.Wishlist;

        int? rating = int.TryParse(Value(fields, "rating"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stars) && stars is >= 1 and <= 5
            ? stars
            : null;

        return new BrainBook(
            path.Replace('\\', '/'),
            TitleIn(text) ?? System.IO.Path.GetFileNameWithoutExtension(path),
            Value(fields, "author"),
            Value(fields, "series"),
            Value(fields, "series-index"),
            status,
            BrainNoteLinks.ReadList(text, "read") is { Count: > 0 } months ? months : Value(fields, "read") is { } month ? [month] : [],
            rating,
            BrainNoteLinks.ReadBody(text));
    }

    /// <summary>
    /// <paramref name="books"/> in shelf order: by series, then by
    /// <c>series-index</c> — read as a number where it is one — then by title;
    /// standalone books last, by title.
    /// </summary>
    public static IReadOnlyList<BrainBook> Sort(IEnumerable<BrainBook> books)
    {
        ArgumentNullException.ThrowIfNull(books);

        return [.. books
            .OrderBy(book => book.Standalone)
            .ThenBy(book => book.Series, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(book => IndexOf(book) is null ? 1 : 0)
            .ThenBy(book => IndexOf(book) ?? 0)
            .ThenBy(book => book.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(book => book.Path, StringComparer.Ordinal)];
    }

    /// <summary>The note with its <c>rating</c> set — refused for a rating outside
    /// 1 to 5, and for a book that is not read: a rating is only kept once a book
    /// is read.</summary>
    public static BrainFieldEdit SetRating(string text, int rating)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (rating is < 1 or > 5) return new BrainFieldEdit(null, "A rating is 1 to 5 stars.");

        var fields = BrainNoteLinks.ReadFields(text);
        if (!string.Equals(Value(fields, "status"), "read", StringComparison.OrdinalIgnoreCase))
        {
            return new BrainFieldEdit(null, "Only a book you have read takes a rating.");
        }

        return BrainNoteLinks.SetField(text, "rating", rating.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The note moved to the Read list: <c>status: read</c>, and
    /// <paramref name="month"/> (<c>YYYY-MM</c>) as its <c>read</c> — added to the
    /// months already there, as a list, for a book read again.
    /// </summary>
    public static BrainFieldEdit MarkRead(string text, string month)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!Month().IsMatch(month ?? string.Empty)) return new BrainFieldEdit(null, "A read month is written YYYY-MM.");

        var status = BrainNoteLinks.SetField(text, "status", "read");
        if (status.Text is not { } read) return status;

        var months = BrainNoteLinks.ReadList(read, "read") is { Count: > 0 } list
            ? list
            : BrainNoteLinks.ReadFields(read).TryGetValue("read", out var one) && one.Length > 0 && !one.StartsWith('[') ? [one] : [];
        if (months.Contains(month!, StringComparer.Ordinal)) return status;

        var value = months.Count == 0 ? month! : "[" + string.Join(", ", [.. months, month!]) + "]";
        return BrainNoteLinks.SetField(read, "read", value);
    }

    /// <summary>The note with <paramref name="note"/> as its body.</summary>
    public static BrainFieldEdit SetNote(string text, string? note) => BrainNoteLinks.SetBody(text, note);

    /// <summary>
    /// A new book note from <paramref name="template"/> — the Brain's
    /// <c>_templates/book.md</c>, or <see cref="FallbackTemplate"/> when it has
    /// none or it cannot be written into: its heading reading the title, its
    /// <c>type</c>, <c>author</c>, <c>series</c>, <c>series-index</c> and
    /// <c>status</c> set from the draft, <c>read</c> set to
    /// <paramref name="month"/> for a book already read, and no body — the
    /// template's guidance is for the person reading the template, not their note.
    /// </summary>
    public static BrainFieldEdit Compose(BrainBookDraft draft, string? template, string month)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (BrainNoteText.TitleOf(draft.Title) is null) return new BrainFieldEdit(null, "A book needs a title.");

        var fromTemplate = ComposeFrom(draft, string.IsNullOrWhiteSpace(template) ? FallbackTemplate : template, month);
        return fromTemplate.Edited ? fromTemplate : ComposeFrom(draft, FallbackTemplate, month);
    }

    private static BrainFieldEdit ComposeFrom(BrainBookDraft draft, string template, string month)
    {
        BrainFieldEdit edit = BrainNoteLinks.SetTitle(template, draft.Title);
        foreach (var (key, value) in new (string, string?)[]
                 {
                     ("type", NoteType),
                     ("author", OneLine(draft.Author)),
                     ("series", OneLine(draft.Series)),
                     ("series-index", OneLine(draft.Series) is null ? null : OneLine(draft.SeriesIndex)),
                     ("status", draft.Status == BrainBookStatus.Read ? "read" : "wishlist"),
                     ("read", draft.Status == BrainBookStatus.Read ? month : null),
                 })
        {
            if (edit.Text is not { } text) return edit;
            edit = BrainNoteLinks.SetField(text, key, value);
        }

        return edit.Text is { } composed ? BrainNoteLinks.SetBody(composed, null) : edit;
    }

    private static string? OneLine(string? value) => BrainNoteText.TitleOf(value);

    private static string? Value(IReadOnlyDictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.Length > 0 && !value.StartsWith('[') ? value : null;

    private static double? IndexOf(BrainBook book) =>
        double.TryParse(book.SeriesIndex, NumberStyles.Float, CultureInfo.InvariantCulture, out var index) ? index : null;

    /// <summary>The note's first level-1 heading, read as the devbook reads one.</summary>
    private static string? TitleIn(string text)
    {
        var inFence = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (!inFence && line.StartsWith("# ", StringComparison.Ordinal)) return BrainNoteText.TitleOf(line[2..].TrimEnd('#', ' '));
        }

        return null;
    }

    [GeneratedRegex(@"^\d{4}-(0[1-9]|1[0-2])\z")]
    private static partial Regex Month();
}
