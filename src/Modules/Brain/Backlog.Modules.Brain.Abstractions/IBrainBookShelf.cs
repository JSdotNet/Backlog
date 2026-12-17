namespace Backlog.Modules.Brain.Abstractions;

/// <summary>The Books shelf over the Brain folder: every <c>book</c> note wherever it is filed, and the four edits the shelf makes,
/// each written into the book's own note through <see cref="BrainBooks"/>. A refusal is answered in words, never thrown.</summary>
/// <remarks>Rule: .devbook/domain/brain/features.md#books, local ADR 0076 §3 and §6.</remarks>
public interface IBrainBookShelf
{
    /// <summary>Every book in the Brain, in shelf order
    /// (<see cref="BrainBooks.Sort"/>). Empty while the Brain is not set up.</summary>
    Task<IReadOnlyList<BrainBook>> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets a read book's <c>rating</c>, 1 to 5.</summary>
    Task<BrainBookWrite> SetRatingAsync(string path, int rating, CancellationToken cancellationToken = default);

    /// <summary>Replaces a book's note — its body — with <paramref name="note"/>.</summary>
    Task<BrainBookWrite> SetNoteAsync(string path, string? note, CancellationToken cancellationToken = default);

    /// <summary>Moves a book to Read: <c>status: read</c> and <c>read</c> set to
    /// the current month.</summary>
    Task<BrainBookWrite> MarkReadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Writes a new book note, <c>resources/books/&lt;slug&gt;.md</c>, from
    /// the Brain's <c>_templates/book.md</c>. Never overwrites: a slug that is taken
    /// gets the next free one.</summary>
    Task<BrainBookWrite> AddAsync(BrainBookDraft draft, CancellationToken cancellationToken = default);

    /// <summary>
    /// What an image element can show for the book at <paramref name="bookPath"/>
    /// whose <c>cover</c> is <paramref name="cover"/>: an http(s) URL unchanged, or
    /// the image a path relative to the note names as a <c>data:</c> URI. Null —
    /// so the shelf draws the book without one — when the path leaves the Brain,
    /// names no file, is not a PNG, JPEG, GIF, WebP or SVG image, or is larger than
    /// the shelf shows.
    /// </summary>
    Task<string?> ReadCoverAsync(string bookPath, string cover, CancellationToken cancellationToken = default);
}

/// <summary>What a shelf write did: the book's path from the Brain's root, or why
/// nothing was written.</summary>
public sealed record BrainBookWrite
{
    private BrainBookWrite(string? path, string? error)
    {
        Path = path;
        Error = error;
    }

    /// <summary>The book's path; null when refused.</summary>
    public string? Path { get; }

    /// <summary>Why nothing was written; null when it was.</summary>
    public string? Error { get; }

    /// <summary>Whether the book was written.</summary>
    public bool Written => Error is null;

    public static BrainBookWrite To(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new BrainBookWrite(path, null);
    }

    public static BrainBookWrite Refused(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new BrainBookWrite(null, error);
    }
}
