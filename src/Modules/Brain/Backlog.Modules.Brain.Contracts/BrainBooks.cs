using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>Which list a book is on (<c>.devbook/domain/brain/features.md#books</c>): its <c>status</c>.</summary>
public enum BrainBookStatus
{
    /// <summary><c>status: wishlist</c>, or any status that is not <c>read</c>.</summary>
    Wishlist,

    /// <summary><c>status: read</c>.</summary>
    Read,
}

/// <summary>A <c>book</c> note as the Books shelf shows it (<c>.devbook/domain/brain/features.md#books</c>), read from the note alone.</summary>
/// <param name="Path">The note's path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title heading, or its file name without one.</param>
/// <param name="Author">Its <c>author</c>; null when empty.</param>
/// <param name="Series">Its <c>series</c>; null for a standalone book.</param>
/// <param name="SeriesIndex">Its <c>series-index</c> as written; null when empty.</param>
/// <param name="Status">Its <c>status</c>.</param>
/// <param name="ReadMonths">Its <c>read</c> months, a scalar or a list, as written.</param>
/// <param name="Rating">Its <c>rating</c>, 1 to 5; null when empty or out of range.</param>
/// <param name="Note">Its body: the person's own note on the book.</param>
/// <param name="Cover">Its cover (<c>.devbook/domain/brain/domain.md#book</c>), an http(s) URL or a path relative to the note; null when it has none
/// or names anything else. Whether a relative path stays inside the Brain is the shelf's to check when it reads the image.</param>
public sealed record BrainBook(
    string Path,
    string Title,
    string? Author,
    string? Series,
    string? SeriesIndex,
    BrainBookStatus Status,
    IReadOnlyList<string> ReadMonths,
    int? Rating,
    string Note,
    string? Cover = null)
{
    /// <summary>The note's first line that is not blank, for the shelf's row; empty
    /// for a book with no note.</summary>
    public string NoteLine =>
        Note.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? string.Empty;

    /// <summary>Whether the book is in no series.</summary>
    public bool Standalone => Series is null;
}

/// <summary>How far a reader is through a series: <paramref name="Read"/> of the
/// <paramref name="Known"/> book notes in it.</summary>
public sealed record BrainSeriesProgress(int Read, int Known)
{
    /// <summary><c>read N of M</c>, as the shelf says it.</summary>
    public override string ToString() => $"read {Read} of {Known}";
}

/// <summary>One series as its reader walks it: the books already read, then the
/// ones still to read, each in shelf order.</summary>
/// <param name="Series">The series, as the reader picked it.</param>
/// <param name="Read">Its read books, in series order.</param>
/// <param name="ToRead">Its wishlist books, in series order.</param>
public sealed record BrainSeriesRun(string Series, IReadOnlyList<BrainBook> Read, IReadOnlyList<BrainBook> ToRead)
{
    /// <summary>The first book still to read; null once the series is read.</summary>
    public BrainBook? Next => ToRead.Count > 0 ? ToRead[0] : null;

    /// <summary>How far through the series its reader is.</summary>
    public BrainSeriesProgress Progress => new(Read.Count, Read.Count + ToRead.Count);
}

/// <summary>A book under New in your series: past the highest index read in its
/// series.</summary>
/// <param name="Book">The wishlist book.</param>
/// <param name="ReadIndexes"><c>#a–b</c>, the lowest and highest index read in its
/// series, or <c>#a</c> when they are the same.</param>
/// <param name="LastRead">The latest month a book of its series was read; null
/// when none says.</param>
public sealed record BrainNewInSeries(BrainBook Book, string ReadIndexes, string? LastRead)
{
    /// <summary><c>You read #a–b · last YYYY-MM</c>.</summary>
    public string Caption => LastRead is null ? $"You read {ReadIndexes}" : $"You read {ReadIndexes} \u00b7 last {LastRead}";
}

/// <summary>A book under Continue a series: the lowest-indexed wishlist book of a
/// series with a read book.</summary>
public sealed record BrainContinueSeries(BrainBook Book, BrainSeriesProgress Progress);

/// <summary>Up next's three sections (<c>.devbook/domain/brain/features.md#books</c>).</summary>
/// <param name="New">New in your series.</param>
/// <param name="Continue">Continue a series.</param>
/// <param name="NotStarted">Not started yet, in shelf order.</param>
/// <param name="AuthorsRead">Every author with at least one read book, for the
/// <b>By authors I read</b> chip.</param>
public sealed record BrainUpNext(
    IReadOnlyList<BrainNewInSeries> New,
    IReadOnlyList<BrainContinueSeries> Continue,
    IReadOnlyList<BrainBook> NotStarted,
    IReadOnlySet<string> AuthorsRead)
{
    /// <summary>Every book in the three sections, each once.</summary>
    public IReadOnlyList<BrainBook> Books =>
        [.. New.Select(entry => entry.Book).Concat(Continue.Select(entry => entry.Book)).Concat(NotStarted).Distinct()];
}

/// <summary>A book to add (<c>.devbook/domain/brain/features.md#books</c>): what the shelf's <b>Add book</b>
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
/// Reads and edits a <c>book</c> note (<c>.devbook/domain/brain/features.md#books</c>). Every edit lands in the note's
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

        var note = BrainNoteLinks.ReadBody(text);

        return new BrainBook(
            path.Replace('\\', '/'),
            TitleIn(text) ?? System.IO.Path.GetFileNameWithoutExtension(path),
            Value(fields, "author"),
            Value(fields, "series"),
            Value(fields, "series-index"),
            status,
            BrainNoteLinks.ReadList(text, "read") is { Count: > 0 } months ? months : Value(fields, "read") is { } month ? [month] : [],
            rating,
            note,
            Value(fields, "cover") is { } cover ? CoverOf(cover) : CoverIn(note));
    }

    /// <summary>
    /// A <c>cover</c> value the shelf may try to show: an http(s) URL, kept as
    /// written, or a path relative to the note — no rooted path, no drive, no other
    /// scheme. Null for anything else.
    /// </summary>
    public static string? CoverOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var cover = value.Trim().Trim('"', '\'');
        if (cover.Length == 0 || cover.Any(char.IsControl)) return null;

        if (Uri.TryCreate(cover, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Scheme) && cover.Contains(':', StringComparison.Ordinal))
        {
            return BrainNoteText.IsWebLink(uri) ? cover : null;
        }

        if (cover.Contains(':', StringComparison.Ordinal) || cover.StartsWith('/') || cover.StartsWith('\\')) return null;
        return System.IO.Path.IsPathRooted(cover) ? null : cover;
    }

    /// <summary>The cover image in a note's <paramref name="body"/>
    /// (<c>.devbook/domain/brain/domain.md#book</c>), its relative path percent-decoded;
    /// null without one, or when <see cref="CoverOf"/> refuses it.</summary>
    private static string? CoverIn(string body)
    {
        var inFence = false;
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence || ImageLine().Match(line) is not { Success: true } image) continue;
            if (!image.Groups["alt"].Value.Trim().Equals("Cover", StringComparison.OrdinalIgnoreCase)) continue;

            var target = BrainEvents.Target(image.Groups["target"].Value);
            if (BrainEvents.WebLink(target) is not null) return CoverOf(target);

            // CoverOf would take a decoded "https%3A//…" for a URL, and would trim a
            // control character off the end.
            var relative = Uri.UnescapeDataString(target);
            return relative.Contains(':', StringComparison.Ordinal) || relative.Any(char.IsControl) ? null : CoverOf(relative);
        }

        return null;
    }

    /// <summary>How many colours a book drawn without its cover is given.</summary>
    public const int CoverTones = 5;

    /// <summary>
    /// The colour, 1 to <see cref="CoverTones"/>, a book drawn without its cover
    /// gets: derived from its title alone, through a hash that is the same on every
    /// run and machine (FNV-1a over the title's characters), so the same title
    /// always gets the same colour.
    /// </summary>
    public static int CoverTone(string? title)
    {
        var hash = 2166136261u;
        foreach (var character in (title ?? string.Empty).Trim())
        {
            hash ^= character;
            hash *= 16777619u;
        }

        return (int)(hash % CoverTones) + 1;
    }

    /// <summary>
    /// Up next (<c>.devbook/domain/brain/features.md#books</c>), worked out from
    /// <c>status</c>, <c>series</c> and <c>series-index</c> alone. A book shows in
    /// one section at most: New in your series wins over Continue a series.
    /// </summary>
    public static BrainUpNext UpNext(IEnumerable<BrainBook> books)
    {
        ArgumentNullException.ThrowIfNull(books);

        var shelf = Sort(books);
        var bySeries = shelf
            .Where(book => !book.Standalone)
            .GroupBy(book => SeriesKey(book)!, SeriesComparer)
            .ToList();

        var fresh = new List<BrainNewInSeries>();
        var next = new List<BrainContinueSeries>();
        var notStarted = new List<BrainBook>();

        foreach (var series in bySeries)
        {
            var read = series.Where(book => book.Status == BrainBookStatus.Read).ToList();
            var wished = series.Where(book => book.Status == BrainBookStatus.Wishlist).ToList();
            if (read.Count == 0)
            {
                notStarted.AddRange(wished);
                continue;
            }

            var numbered = read.Where(book => IndexOf(book) is not null).OrderBy(book => IndexOf(book)).ToList();
            var shown = new HashSet<BrainBook>();
            if (numbered.Count > 0)
            {
                var highest = IndexOf(numbered[^1])!.Value;
                var lowest = numbered[0];
                var indexes = IndexOf(lowest) == highest
                    ? "#" + numbered[^1].SeriesIndex
                    : $"#{lowest.SeriesIndex}\u2013{numbered[^1].SeriesIndex}";
                var last = read.SelectMany(book => book.ReadMonths).Where(month => Month().IsMatch(month)).Order(StringComparer.Ordinal).LastOrDefault();

                foreach (var book in wished.Where(book => IndexOf(book) > highest))
                {
                    fresh.Add(new BrainNewInSeries(book, indexes, last));
                    shown.Add(book);
                }
            }

            if (wished.FirstOrDefault(book => !shown.Contains(book)) is { } following)
            {
                next.Add(new BrainContinueSeries(following, new BrainSeriesProgress(read.Count, series.Count())));
            }
        }

        notStarted.AddRange(shelf.Where(book => book.Standalone && book.Status == BrainBookStatus.Wishlist));

        var authorsRead = shelf
            .Where(book => book.Status == BrainBookStatus.Read && book.Author is not null)
            .Select(book => book.Author!)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);

        return new BrainUpNext(fresh, next, Sort(notStarted), authorsRead);
    }

    /// <summary><paramref name="book"/>'s place in its series among
    /// <paramref name="books"/>: how many of the series are read, of every book
    /// note in it. Null for a standalone book.</summary>
    public static BrainSeriesProgress? SeriesProgress(IEnumerable<BrainBook> books, BrainBook book)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentNullException.ThrowIfNull(book);
        if (book.Standalone) return null;

        var key = SeriesKey(book);
        var series = books.Where(other => SeriesComparer.Equals(SeriesKey(other), key)).ToList();
        return new BrainSeriesProgress(series.Count(other => other.Status == BrainBookStatus.Read), Math.Max(series.Count, 1));
    }

    /// <summary><paramref name="series"/> among <paramref name="books"/>, matched
    /// the way <see cref="SeriesKey"/> reads it: what is read, then what is left,
    /// each in shelf order.</summary>
    public static BrainSeriesRun SeriesRun(IEnumerable<BrainBook> books, string series)
    {
        ArgumentNullException.ThrowIfNull(books);
        ArgumentException.ThrowIfNullOrWhiteSpace(series);

        var key = series.Trim();
        var inSeries = Sort(books.Where(book => SeriesComparer.Equals(SeriesKey(book), key)));
        return new BrainSeriesRun(
            key,
            [.. inSeries.Where(book => book.Status == BrainBookStatus.Read)],
            [.. inSeries.Where(book => book.Status == BrainBookStatus.Wishlist)]);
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
            .ThenBy(SeriesKey, SeriesComparer)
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

    /// <summary>Which series a book is in, the one way every grouping, count, sort
    /// and chip reads it: its <c>series</c> trimmed, compared by
    /// <see cref="SeriesComparer"/>; null for a standalone book.</summary>
    public static string? SeriesKey(BrainBook book)
    {
        ArgumentNullException.ThrowIfNull(book);
        return book.Series?.Trim();
    }

    /// <summary>How two <see cref="SeriesKey"/>s compare, for sameness and for
    /// order alike: case-insensitive, in the reader's culture.</summary>
    public static StringComparer SeriesComparer => StringComparer.CurrentCultureIgnoreCase;

    /// <summary>A <c>series-index</c> read as a number: digits with an optional
    /// decimal point, invariant culture; no sign, exponent, thousands separator
    /// or non-finite value.</summary>
    private static double? IndexOf(BrainBook book) =>
        double.TryParse(book.SeriesIndex, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var index)
            && double.IsFinite(index)
            ? index
            : null;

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

    // A target in angle brackets may hold any parenthesis; a bare one, or a title, one balanced level.
    [GeneratedRegex(@"^!\[(?<alt>[^\]]*)\]\((?<target>(?:\s*<[^>]*>)?(?:[^()]|\([^()]*\))*)\)\z")]
    private static partial Regex ImageLine();
}
