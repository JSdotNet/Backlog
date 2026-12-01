using Backlog.Infrastructure.Devbook.Building;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Infrastructure.Devbook.UnitTests;

/// <summary>
/// A <c>book</c> note as the Books shelf reads and edits it (local ADR 0076 §6,
/// <c>.devbook/domain/brain/features.md#books</c>): its fields come from its top
/// <c>meta</c> block, its note is its body, and every edit lands in one of the two,
/// leaving every other line as it was read. Edited notes are read back through the
/// devbook's own parse, because "the block still parses" is a claim about it.
/// </summary>
public sealed class BrainBooksTests
{
    private const string WayOfKings =
        "# The Way of Kings\n\n```meta\ntype: book\nauthor: Brandon Sanderson\nseries: The Stormlight Archive\nseries-index: 1\nstatus: read\nread: 2026-03\nrating: 5\n```\n\nSlow start, huge payoff.\nKaladin arc.\n";

    private const string CalibansWar =
        "# Caliban's War\r\n\r\n```meta\r\ntype: book\r\nauthor: James S. A. Corey\r\nseries: The Expanse\r\nseries-index: 2\r\nstatus: wishlist\r\n```\r\n\r\nRecommended by a colleague\r\n";

    [Fact]
    public void A_book_is_its_heading_its_five_fields_and_its_body()
    {
        var book = BrainBooks.Parse("resources/books/the-way-of-kings.md", WayOfKings);

        Assert.NotNull(book);
        Assert.Equal("The Way of Kings", book.Title);
        Assert.Equal("Brandon Sanderson", book.Author);
        Assert.Equal("The Stormlight Archive", book.Series);
        Assert.Equal("1", book.SeriesIndex);
        Assert.Equal(BrainBookStatus.Read, book.Status);
        Assert.Equal(["2026-03"], book.ReadMonths);
        Assert.Equal(5, book.Rating);
        Assert.Equal("Slow start, huge payoff.\nKaladin arc.", book.Note);
        Assert.Equal("Slow start, huge payoff.", book.NoteLine);
    }

    [Fact]
    public void A_note_of_another_type_or_with_front_matter_only_is_no_book()
    {
        Assert.Null(BrainBooks.Parse("people/ada.md", "# Ada\n\n```meta\ntype: person\n```\n"));
        Assert.Null(BrainBooks.Parse("areas/fm.md", "---\ntype: book\n---\n\n# Front matter\n"));
    }

    [Fact]
    public void A_read_list_of_months_and_an_empty_wishlist_read_both_parse()
    {
        var twice = BrainBooks.Parse("b.md", "# Dune\n\n```meta\ntype: book\nstatus: read\nread: [2024-06, 2026-03]\nrating: 9\n```\n")!;
        Assert.Equal(["2024-06", "2026-03"], twice.ReadMonths);
        Assert.Null(twice.Rating);
        Assert.True(twice.Standalone);

        var wish = BrainBooks.Parse("c.md", CalibansWar)!;
        Assert.Equal(BrainBookStatus.Wishlist, wish.Status);
        Assert.Empty(wish.ReadMonths);
        Assert.Equal("Recommended by a colleague", wish.Note);
    }

    [Fact]
    public void The_shelf_sorts_by_series_then_index_with_standalone_books_last()
    {
        static BrainBook Book(string title, string? series, string? index) =>
            new($"{title}.md", title, null, series, index, BrainBookStatus.Read, [], null, string.Empty);

        var sorted = BrainBooks.Sort(
        [
            Book("Project Hail Mary", null, null),
            Book("Guards! Guards!", "Discworld", "8"),
            Book("Words of Radiance", "The Stormlight Archive", "2"),
            Book("Getting Things Done", null, null),
            Book("The Way of Kings", "The Stormlight Archive", "1"),
            Book("Small Gods", "Discworld", "13"),
            Book("Oathbringer", "The Stormlight Archive", "10"),
        ]);

        Assert.Equal(
            ["Guards! Guards!", "Small Gods", "The Way of Kings", "Words of Radiance", "Oathbringer", "Getting Things Done", "Project Hail Mary"],
            sorted.Select(book => book.Title));
    }

    [Fact]
    public void A_rating_changes_its_one_line_and_only_on_a_read_book()
    {
        var rated = BrainBooks.SetRating(WayOfKings, 3);

        Assert.True(rated.Edited);
        Assert.Equal(WayOfKings.Replace("rating: 5", "rating: 3", StringComparison.Ordinal), rated.Text);
        Assert.Equal("3", DevbookMarkdown.Parse(rated.Text!).FileMeta!["rating"]);

        Assert.False(BrainBooks.SetRating(CalibansWar, 4).Edited);
        Assert.False(BrainBooks.SetRating(WayOfKings, 6).Edited);
    }

    [Fact]
    public void Mark_as_read_sets_the_status_and_the_month_keeping_the_line_endings()
    {
        var read = BrainBooks.MarkRead(CalibansWar, "2026-12");

        Assert.True(read.Edited);
        Assert.Equal(
            CalibansWar.Replace("status: wishlist\r\n", "status: read\r\nread: 2026-12\r\n", StringComparison.Ordinal),
            read.Text);

        var book = BrainBooks.Parse("c.md", read.Text!)!;
        Assert.Equal(BrainBookStatus.Read, book.Status);
        Assert.Equal(["2026-12"], book.ReadMonths);
    }

    [Fact]
    public void Reading_a_book_again_adds_the_month_to_a_list()
    {
        var again = BrainBooks.MarkRead(WayOfKings, "2026-12");

        Assert.Contains("read: [2026-03, 2026-12]\n", again.Text, StringComparison.Ordinal);
        Assert.Equal(["2026-03", "2026-12"], BrainBooks.Parse("b.md", again.Text!)!.ReadMonths);
        Assert.False(BrainBooks.MarkRead(WayOfKings, "December").Edited);
    }

    [Fact]
    public void The_note_is_the_body_and_the_block_above_it_is_kept()
    {
        var noted = BrainBooks.SetNote(CalibansWar, "Started it.\nGood so far.");

        Assert.Equal(
            "# Caliban's War\r\n\r\n```meta\r\ntype: book\r\nauthor: James S. A. Corey\r\nseries: The Expanse\r\nseries-index: 2\r\nstatus: wishlist\r\n```\r\n\r\nStarted it.\r\nGood so far.\r\n",
            noted.Text);

        var cleared = BrainBooks.SetNote(WayOfKings, "  ");
        Assert.EndsWith("rating: 5\n```\n", cleared.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_book_comes_from_the_template_with_its_fields_set_and_no_guidance()
    {
        const string template = "# Book title\n\n```meta\ntype: book\nauthor:\nseries:\nseries-index:\nstatus: wishlist\nread:\nrating:\n```\n\nYour own note on the book.\n";

        var composed = BrainBooks.Compose(new BrainBookDraft("Leviathan Wakes", "James S. A. Corey", "The Expanse", "1", BrainBookStatus.Read), template, "2026-12");

        Assert.Equal(
            "# Leviathan Wakes\n\n```meta\ntype: book\nauthor: James S. A. Corey\nseries: The Expanse\nseries-index: 1\nstatus: read\nread: 2026-12\nrating:\n```\n",
            composed.Text);

        var parsed = DevbookMarkdown.Parse(composed.Text!);
        Assert.Equal("Leviathan Wakes", parsed.FileTitle);
        Assert.Equal("book", parsed.FileMeta!["type"]);

        var wish = BrainBooks.Compose(new BrainBookDraft("Project Hail Mary", "Andy Weir", null, "3", BrainBookStatus.Wishlist), null, "2026-12");
        var book = BrainBooks.Parse("p.md", wish.Text!)!;
        Assert.Equal(BrainBookStatus.Wishlist, book.Status);
        Assert.Null(book.SeriesIndex);
        Assert.Empty(book.ReadMonths);

        Assert.False(BrainBooks.Compose(new BrainBookDraft(" ", null, null, null, BrainBookStatus.Read), template, "2026-12").Edited);
    }

    [Fact]
    public void A_block_the_app_cannot_read_whole_is_not_written()
    {
        var broken = "# Dune\n\n```meta\ntype: book\nstatus: read\n";

        Assert.False(BrainBooks.SetRating(broken, 4).Edited);
        Assert.False(BrainNoteLinks.SetField("# Dune\n\n```meta\ntype: book\n```\n", "author", "a\nb").Edited);
    }

    [Fact]
    public void A_block_list_under_a_field_gives_way_to_the_value()
    {
        var edit = BrainNoteLinks.SetField("# Dune\n\n```meta\ntype: book\nread:\n  - 2024-06\nstatus: read\n```\n", "read", "[2024-06, 2026-12]");

        Assert.Equal("# Dune\n\n```meta\ntype: book\nread: [2024-06, 2026-12]\nstatus: read\n```\n", edit.Text);
    }
}
