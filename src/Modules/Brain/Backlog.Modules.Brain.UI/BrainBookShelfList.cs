namespace Backlog.Modules.Brain.UI;

/// <summary>Which list the Books shelf shows (<c>.devbook/domain/brain/features.md#books</c>).
/// A view's choice, not a book's: <see cref="Abstractions.BrainBookStatus"/> stays the
/// two values a note's <c>status</c> carries, and Up next is worked out from them.</summary>
internal enum BrainBookShelfList
{
    /// <summary>Up next: New in your series, Continue a series and Not started yet.</summary>
    UpNext,

    /// <summary>The read books.</summary>
    Read,

    /// <summary>The wishlist books.</summary>
    Wishlist,
}

/// <summary>How Read and Wishlist draw their books.</summary>
internal enum BrainBookShelfLayout
{
    /// <summary>A grid of fronts.</summary>
    Covers,

    /// <summary>The shelf's table.</summary>
    Table,
}

/// <summary>The chips over Not started yet.</summary>
internal enum BrainBookNotStartedFilter
{
    /// <summary>Every book in the section.</summary>
    All,

    /// <summary>The books in a series.</summary>
    Series,

    /// <summary>The books in no series.</summary>
    Standalone,

    /// <summary>The books by an author with at least one read book.</summary>
    AuthorsIRead,
}
