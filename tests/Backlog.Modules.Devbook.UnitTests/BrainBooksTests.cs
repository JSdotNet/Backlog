using Backlog.Modules.Devbook.Chapters;
using Backlog.Modules.Brain.Contracts;

namespace Backlog.Modules.Devbook.UnitTests;

/// <summary>
/// A <c>book</c> note as the Books shelf reads and edits it (<c>.devbook/domain/brain/features.md#books</c>): its fields come from its top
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

    private static BrainBook Book(string title, string? series, string? index, BrainBookStatus status, string? author = null, params string[] read) =>
        new($"resources/books/{title}.md", title, author, series, index, status, read, null, string.Empty);

    private static BrainBook Read(string title, string? series, string? index, string? month = null, string? author = null) =>
        Book(title, series, index, BrainBookStatus.Read, author, month is null ? [] : [month]);

    private static BrainBook Wish(string title, string? series, string? index, string? author = null) =>
        Book(title, series, index, BrainBookStatus.Wishlist, author);

    [Theory]
    [InlineData("covers/dune.jpg", "covers/dune.jpg")]
    [InlineData("../../att/dune.png", "../../att/dune.png")]
    [InlineData("https://covers.example.org/dune.jpg", "https://covers.example.org/dune.jpg")]
    [InlineData("http://covers.example.org/dune.jpg", "http://covers.example.org/dune.jpg")]
    [InlineData("C:/Users/me/dune.jpg", null)]
    [InlineData("/etc/dune.jpg", null)]
    [InlineData("file:///C:/dune.jpg", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("data:image/png;base64,AAAA", null)]
    public void A_cover_is_an_http_url_or_a_path_relative_to_the_note(string written, string? kept)
    {
        var book = BrainBooks.Parse("resources/books/dune.md", $"# Dune\n\n```meta\ntype: book\nstatus: read\ncover: {written}\n```\n")!;

        Assert.Equal(kept, book.Cover);
    }

    [Fact]
    public void A_book_without_a_cover_field_or_with_an_empty_one_has_none()
    {
        Assert.Null(BrainBooks.Parse("a.md", WayOfKings)!.Cover);
        Assert.Null(BrainBooks.Parse("b.md", "# Dune\n\n```meta\ntype: book\ncover:\n```\n")!.Cover);
    }

    private static string DuneWithBody(string body, string coverLine = "") =>
        $"# Dune\n\n```meta\ntype: book\nstatus: read\n{coverLine}```\n\n{body}";

    [Theory]
    [InlineData("![Cover](covers/dune.jpg)\n", "covers/dune.jpg")]
    [InlineData("![cover](covers/dune.jpg)\n", "covers/dune.jpg")]
    [InlineData("  ![ Cover ](covers/dune.jpg)  \n", "covers/dune.jpg")]
    [InlineData("![Cover](covers/dune.jpg)\r\n\r\nSand.\r\n", "covers/dune.jpg")]
    [InlineData("Sand.\n\n![Cover](covers/dune.jpg)\n", "covers/dune.jpg")]
    [InlineData("![Map](map.png)\n![Cover](covers/dune.jpg)\n", "covers/dune.jpg")]
    [InlineData("![Cover](covers/dune.jpg)\n![Cover](covers/second.jpg)\n", "covers/dune.jpg")]
    [InlineData("![Cover](<covers/dune 1.jpg>)\n", "covers/dune 1.jpg")]
    [InlineData("![Cover](covers/dune.jpg \"First edition\")\n", "covers/dune.jpg")]
    [InlineData("![Cover](covers/dune%201.jpg)\n", "covers/dune 1.jpg")]
    [InlineData("![Cover](https://covers.example.org/dune%201.jpg)\n", "https://covers.example.org/dune%201.jpg")]
    [InlineData("![Cover](http://covers.example.org/dune.jpg)\n", "http://covers.example.org/dune.jpg")]
    [InlineData("![Cover](covers/dune_(1965).jpg)\n", "covers/dune_(1965).jpg")]
    [InlineData("![Cover](<covers/dune (1).jpg>)\n", "covers/dune (1).jpg")]
    [InlineData("![Cover](<covers/dune 1).jpg>)\n", "covers/dune 1).jpg")]
    [InlineData("![Cover](https://example.org/Dune_(novel).jpg)\n", "https://example.org/Dune_(novel).jpg")]
    public void Without_a_cover_field_the_first_cover_image_alone_on_a_body_line_is_the_cover(string body, string cover)
    {
        Assert.Equal(cover, BrainBooks.Parse("resources/books/dune.md", DuneWithBody(body))!.Cover);
    }

    [Theory]
    [InlineData("![Map](covers/dune.jpg)\n")]
    [InlineData("![](covers/dune.jpg)\n")]
    [InlineData("[Cover](covers/dune.jpg)\n")]
    [InlineData("The jacket ![Cover](covers/dune.jpg) is worn.\n")]
    [InlineData("![Cover](covers/dune.jpg) ![Cover](covers/second.jpg)\n")]
    [InlineData("![Cover](covers/dune.jpg) (first edition)\n")]
    [InlineData("```\n![Cover](covers/dune.jpg)\n```\n")]
    [InlineData("~~~\n![Cover](covers/dune.jpg)\n~~~\n")]
    public void Any_other_image_in_the_body_is_no_cover(string body)
    {
        Assert.Null(BrainBooks.Parse("resources/books/dune.md", DuneWithBody(body))!.Cover);
    }

    [Theory]
    [InlineData("C:/Users/me/dune.jpg")]
    [InlineData("/etc/dune.jpg")]
    [InlineData("file:///C:/dune.jpg")]
    [InlineData("javascript:alert")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("C%3A/Users/me/dune.jpg")]
    [InlineData("https%3A//covers.example.org/dune.jpg")]
    [InlineData("%2Fetc/dune.jpg")]
    [InlineData("covers/dune%00.jpg")]
    [InlineData("covers/dune.jpg%0A")]
    [InlineData("")]
    public void A_refused_cover_image_leaves_no_cover_and_no_later_image_is_tried(string target)
    {
        var note = DuneWithBody($"![Cover]({target})\n\n![Cover](covers/dune.jpg)\n");

        Assert.Null(BrainBooks.Parse("resources/books/dune.md", note)!.Cover);
    }

    [Theory]
    [InlineData("cover: covers/field.jpg\n", "covers/field.jpg")]
    [InlineData("cover: file:///C:/dune.jpg\n", null)]
    [InlineData("cover:\n", "covers/body.jpg")]
    [InlineData("cover: [covers/a.jpg, covers/b.jpg]\n", "covers/body.jpg")]
    public void A_cover_field_with_a_value_wins_over_the_body_image(string coverLine, string? cover)
    {
        var note = DuneWithBody("![Cover](covers/body.jpg)\n", coverLine);

        Assert.Equal(cover, BrainBooks.Parse("resources/books/dune.md", note)!.Cover);
    }

    [Fact]
    public void A_cover_image_stays_in_the_note_it_was_read_from()
    {
        var book = BrainBooks.Parse("resources/books/dune.md", DuneWithBody("![Cover](covers/dune.jpg)\n\nSand.\n"))!;

        Assert.Equal("![Cover](covers/dune.jpg)\n\nSand.", book.Note);
    }

    [Fact]
    public void An_empty_cover_line_the_template_carries_is_kept()
    {
        const string template = "# Book title\n\n```meta\ntype: book\nauthor:\nseries:\nseries-index:\nstatus: wishlist\nread:\nrating:\ncover:\n```\n";

        var composed = BrainBooks.Compose(new BrainBookDraft("Dune", "Frank Herbert", null, null, BrainBookStatus.Wishlist), template, "2026-12");

        Assert.Equal("# Dune\n\n```meta\ntype: book\nauthor: Frank Herbert\nseries:\nseries-index:\nstatus: wishlist\nread:\nrating:\ncover:\n```\n", composed.Text);
    }

    [Fact]
    public void New_in_your_series_holds_the_numbered_books_past_the_last_one_read()
    {
        var upNext = BrainBooks.UpNext(
        [
            Read("One", "Saga", "1", "2026-02"),
            Read("Two", "Saga", "2", "2026-09"),
            Read("Three", "Saga", "3", "2026-05"),
            Wish("Four", "Saga", "4"),
            Wish("Novella", "Saga", "4.5 novella"),
        ]);

        var fresh = Assert.Single(upNext.New);
        Assert.Equal("Four", fresh.Book.Title);
        Assert.Equal("You read #1\u20133 \u00b7 last 2026-09", fresh.Caption);
        Assert.DoesNotContain(upNext.New, entry => entry.Book.Title == "Novella");
    }

    [Fact]
    public void A_decimal_index_counts_as_a_number()
    {
        var upNext = BrainBooks.UpNext([Read("Two", "Saga", "2", "2026-01"), Wish("Two and a half", "Saga", "2.5")]);

        Assert.Equal("Two and a half", Assert.Single(upNext.New).Book.Title);
    }

    [Fact]
    public void One_book_read_says_its_one_index()
    {
        var upNext = BrainBooks.UpNext([Read("Three", "Saga", "3", "2026-04"), Wish("Four", "Saga", "4")]);

        Assert.Equal("You read #3 \u00b7 last 2026-04", Assert.Single(upNext.New).Caption);
    }

    [Fact]
    public void Continue_a_series_shows_the_gap_and_never_a_book_new_already_shows()
    {
        var upNext = BrainBooks.UpNext(
        [
            Read("B1", "Saga", "1", "2026-01"),
            Read("B2", "Saga", "2", "2026-02"),
            Read("B5", "Saga", "5", "2026-05"),
            Wish("B3", "Saga", "3"),
            Wish("B4", "Saga", "4"),
            Wish("B6", "Saga", "6"),
        ]);

        Assert.Equal(["B6"], upNext.New.Select(entry => entry.Book.Title));
        var next = Assert.Single(upNext.Continue);
        Assert.Equal("B3", next.Book.Title);
        Assert.Equal(new BrainSeriesProgress(3, 6), next.Progress);
        Assert.Equal(["B6", "B3"], upNext.Books.Select(book => book.Title));
    }

    [Fact]
    public void Not_started_yet_holds_unread_series_and_standalone_wishlist_books()
    {
        var upNext = BrainBooks.UpNext(
        [
            Read("Read one", "Known", "1", "2026-01", "Ada"),
            Wish("Known two", "Known", "2", "Ada"),
            Wish("Fresh one", "Fresh", "1", "Ada"),
            Wish("Fresh two", "Fresh", "2", "Ada"),
            Wish("Alone", null, null, "Bea"),
            Read("Alone read", null, null, "2026-03", "Cy"),
        ]);

        Assert.Equal(["Fresh one", "Fresh two", "Alone"], upNext.NotStarted.Select(book => book.Title));
        Assert.Equal(["Known two"], upNext.New.Select(entry => entry.Book.Title));
        Assert.Empty(upNext.Continue);
        Assert.True(upNext.AuthorsRead.SetEquals(["Ada", "Cy"]));
    }

    [Fact]
    public void A_series_read_only_under_words_continues_with_its_first_wishlist_book()
    {
        var upNext = BrainBooks.UpNext([Read("Prequel", "Saga", "prequel"), Wish("One", "Saga", "1"), Wish("Two", "Saga", "2")]);

        Assert.Empty(upNext.New);
        Assert.Equal("One", Assert.Single(upNext.Continue).Book.Title);
        Assert.Empty(upNext.NotStarted);
    }

    [Fact]
    public void Series_progress_counts_every_book_note_in_the_series()
    {
        var books = new[] { Read("One", "Saga", "1"), Read("Two", "Saga", "2"), Wish("Three", "Saga", "3"), Wish("Four", "saga", "4"), Wish("Other", "Else", "1") };

        Assert.Equal(new BrainSeriesProgress(2, 4), BrainBooks.SeriesProgress(books, books[2]));
        Assert.Equal("read 2 of 4", BrainBooks.SeriesProgress(books, books[2])!.ToString());
        Assert.Null(BrainBooks.SeriesProgress(books, Wish("Alone", null, null)));
    }

    [Fact]
    public void A_series_run_is_its_read_books_then_the_rest_in_series_order()
    {
        var books = new[]
        {
            Wish("B6", "Saga", "6"),
            Read("B5", "Saga", "5", "2026-05"),
            Wish("B3", "saga ", "3"),
            Read("B1", "Saga", "1", "2026-01"),
            Wish("B4", "Saga", "4"),
            Read("B2", "Saga", "2", "2026-02"),
            Wish("Other", "Else", "1"),
            Wish("Alone", null, null),
        };

        var run = BrainBooks.SeriesRun(books, "SAGA");

        Assert.Equal(["B1", "B2", "B5"], run.Read.Select(book => book.Title));
        Assert.Equal(["B3", "B4", "B6"], run.ToRead.Select(book => book.Title));
        Assert.Equal("B3", run.Next?.Title);
        Assert.Equal(new BrainSeriesProgress(3, 6), run.Progress);
    }

    [Fact]
    public void A_series_read_to_the_end_has_no_next_book()
    {
        var run = BrainBooks.SeriesRun([Read("One", "Saga", "1"), Read("Two", "Saga", "2")], "Saga");

        Assert.Empty(run.ToRead);
        Assert.Null(run.Next);
        Assert.Equal("read 2 of 2", run.Progress.ToString());
    }

    [Fact]
    public void A_title_always_gets_the_same_cover_tone()
    {
        Assert.Equal(BrainBooks.CoverTone("Dune"), BrainBooks.CoverTone("Dune"));
        Assert.InRange(BrainBooks.CoverTone("Dune"), 1, BrainBooks.CoverTones);
        Assert.InRange(BrainBooks.CoverTone(string.Empty), 1, BrainBooks.CoverTones);

        // Pinned, so a change to the hash — which would recolour every shelf — is a decision.
        Assert.Equal(
            [BrainBooks.CoverTone("Dune"), BrainBooks.CoverTone("Oathbringer"), BrainBooks.CoverTone("Project Hail Mary")],
            new[] { "Dune", "Oathbringer", "Project Hail Mary" }.Select(Fnv));

        var tones = new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" }.Select(BrainBooks.CoverTone).Distinct().Count();
        Assert.True(tones > 1);

        static int Fnv(string title)
        {
            var hash = 2166136261u;
            foreach (var character in title)
            {
                hash ^= character;
                hash *= 16777619u;
            }

            return (int)(hash % 5) + 1;
        }
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1e3")]
    [InlineData("Infinity")]
    [InlineData("NaN")]
    [InlineData("1,000")]
    public void An_index_that_is_not_plain_digits_is_not_a_number(string index)
    {
        var upNext = BrainBooks.UpNext([Read("One", "Saga", "0", "2026-01"), Wish("Odd", "Saga", index)]);

        Assert.Empty(upNext.New);
        Assert.Equal("Odd", Assert.Single(upNext.Continue).Book.Title);
    }

    [Fact]
    public void A_series_is_one_series_whatever_its_case_or_spacing()
    {
        var books = new[] { Read("One", "The Saga", "1", "2026-01"), Wish("Two", " the saga ", "2"), Wish("Three", "THE SAGA", "3") };

        var upNext = BrainBooks.UpNext(books);

        Assert.Equal(["Two", "Three"], upNext.New.Select(entry => entry.Book.Title));
        Assert.Empty(upNext.NotStarted);
        Assert.Equal(new BrainSeriesProgress(1, 3), BrainBooks.SeriesProgress(books, books[1]));
        Assert.Equal(["One", "Two", "Three"], BrainBooks.Sort(books).Select(book => book.Title));
    }

    [Fact]
    public void A_cover_with_a_control_character_is_none()
    {
        Assert.Null(BrainBooks.CoverOf("cov" + (char)0 + "er.png"));
    }

    [Fact]
    public void The_series_key_is_trimmed_and_its_comparer_ignores_case()
    {
        Assert.Equal("The Saga", BrainBooks.SeriesKey(Wish("One", "  The Saga ", "1")));
        Assert.Null(BrainBooks.SeriesKey(Wish("Alone", null, null)));
        Assert.True(BrainBooks.SeriesComparer.Equals("the saga", "THE SAGA"));
    }
}
