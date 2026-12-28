using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Books collection tab as the shelf (<c>.devbook/domain/brain/features.md#books</c>, the canvas's "Books — shelf"):
/// Up next, Read and Wishlist with their counts, Up next's three sections, Read and
/// Wishlist as covers or the table, the search and the Author and Series chips,
/// the selected book with its cover, series progress, stars, note and Mark as
/// read, and Add book — every change landing in the book's own file.
/// </summary>
public sealed class BrainBookShelfPaneTests
{
    private const string WayOfKings = "# The Way of Kings\n\n```meta\ntype: book\nauthor: Brandon Sanderson\nseries: The Stormlight Archive\nseries-index: 1\nstatus: read\nread: 2026-03\nrating: 5\n```\n\nSlow start, huge payoff.\n";
    private const string Words = "# Words of Radiance\n\n```meta\ntype: book\nauthor: Brandon Sanderson\nseries: The Stormlight Archive\nseries-index: 2\nstatus: read\nread: 2026-05\nrating: 4\n```\n";
    private const string FinalEmpire = "# The Final Empire\n\n```meta\ntype: book\nauthor: Brandon Sanderson\nseries: Mistborn\nseries-index: 1\nstatus: read\nrating: 4\n```\n";
    private const string Leviathan = "# Leviathan Wakes\n\n```meta\ntype: book\nauthor: James S. A. Corey\nseries: The Expanse\nseries-index: 1\nstatus: read\nrating: 4\n```\n";
    private const string Gtd = "# Getting Things Done\n\n```meta\ntype: book\nauthor: David Allen\nstatus: read\nrating: 3\n```\n\nWeekly review is the useful part.\n";
    private const string Caliban = "# Caliban's War\n\n```meta\ntype: book\nauthor: James S. A. Corey\nseries: The Expanse\nseries-index: 2\nstatus: wishlist\n```\n\nRecommended by a colleague\n";

    private static DevbookPaneBrainHarness Shelf()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/the-way-of-kings.md", WayOfKings);
        harness.WriteNote("resources/books/words-of-radiance.md", Words);
        harness.WriteNote("resources/books/the-final-empire.md", FinalEmpire);
        harness.WriteNote("resources/books/leviathan-wakes.md", Leviathan);
        harness.WriteNote("resources/books/getting-things-done.md", Gtd);
        harness.WriteNote("resources/books/calibans-war.md", Caliban);
        return harness;
    }

    /// <summary>The Books tab, as it opens: on Up next.</summary>
    /// <remarks>
    /// Every press here is found and dispatched in one turn of the renderer
    /// (<see cref="Backlog.Tests.RaceSafeTestHelpers"/>). The pane draws its tab
    /// strip when the Brain is read and renders again as its menu load lands, and
    /// each pane render redraws the shelf under new handler ids. Under load those
    /// renders can land after the shelf has said what it holds, so a chip found on
    /// the test thread and clicked from it names a handler that render replaced.
    /// </remarks>
    private static async Task<IRenderedComponent<DevbookPane>> OpenShelf(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Books", DevbookPaneBrainHarness.Tabs(component)));
        await component.InvokeAsync(() => component.FindAll(".devbook-stack__nav-item")
            .Single(tab => tab.TextContent.Trim() == "Books")
            .ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs()));
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-books-list-up-next']").GetAttribute("aria-checked"));

            // Read: the shelf has said what Up next holds, so a tile can be clicked.
            Assert.Empty(component.FindAll("[data-testid='brain-books-reading']"));
        });
        return component;
    }

    /// <summary>The Books tab on Read, as the table.</summary>
    private static async Task<IRenderedComponent<DevbookPane>> OpenBooks(DevbookPaneBrainHarness harness, int read = 5)
    {
        var component = await OpenShelf(harness);
        await OpenReadAsTable(component);
        component.WaitForAssertion(() => Assert.Equal(read, Titles(component).Count));
        return component;
    }

    /// <summary>Read, then Table, each pressed race-safe (see <see cref="OpenShelf"/>).</summary>
    private static async Task OpenReadAsTable(IRenderedComponent<DevbookPane> component)
    {
        await component.ClickAsync("[data-testid='brain-books-list-read']");
        component.WaitForElement("[data-testid='brain-books-layout-table']");
        await component.ClickAsync("[data-testid='brain-books-layout-table']");
    }

    private static IReadOnlyList<string> CoverTitles(IRenderedComponent<DevbookPane> component, string within = "brain-books-covers") =>
        [.. component.FindAll($"[data-testid='{within}'] .brain-books__tile .brain-books__title").Select(title => title.TextContent.Trim())];

    private static IReadOnlyList<string> CardTitles(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-books-section-new'] .brain-books__card .brain-books__title").Select(title => title.TextContent.Trim())];

    private static string Text<TComponent>(IRenderedComponent<TComponent> component, string testId)
        where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        component.Find($"[data-testid='{testId}']").TextContent.Trim();

    private static string Book(string title, string? series, string? index, bool read, string? author = null, string? month = null, string? cover = null) =>
        $"# {title}\n\n```meta\ntype: book\n"
        + (author is null ? string.Empty : $"author: {author}\n")
        + (series is null ? string.Empty : $"series: {series}\n")
        + (index is null ? string.Empty : $"series-index: {index}\n")
        + (read ? "status: read\n" : "status: wishlist\n")
        + (month is null ? string.Empty : $"read: {month}\n")
        + (cover is null ? string.Empty : $"cover: {cover}\n")
        + "```\n";

    /// <summary>Books 1, 2 and 5 of a series read, 3, 4 and 6 wished for; an
    /// unread series by an author with a read book; a standalone wish by an
    /// author with none.</summary>
    private static DevbookPaneBrainHarness Series()
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/saga-1.md", Book("Saga One", "Saga", "1", read: true, "Ann Leckie", "2026-01"));
        harness.WriteNote("resources/books/saga-2.md", Book("Saga Two", "Saga", "2", read: true, "Ann Leckie", "2026-09"));
        harness.WriteNote("resources/books/saga-5.md", Book("Saga Five", "Saga", "5", read: true, "Ann Leckie", "2026-05"));
        harness.WriteNote("resources/books/saga-3.md", Book("Saga Three", "Saga", "3", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/saga-4.md", Book("Saga Four", "Saga", "4", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/saga-6.md", Book("Saga Six", "Saga", "6", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/fresh-1.md", Book("Fresh Start", "Fresh", "1", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/alone.md", Book("Alone", null, null, read: false, "Bea Nobody"));
        return harness;
    }

    private static IReadOnlyList<string> Titles(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-books-table'] .brain-books__title").Select(title => title.TextContent.Trim())];

    private static IReadOnlyList<string> Chips(IRenderedComponent<DevbookPane> component, string group) =>
        [.. component.FindAll($"[data-testid='{group}'] [role='radio']").Select(chip => chip.TextContent.Trim())];

    [Fact]
    public async Task The_books_tab_opens_on_up_next_and_read_is_the_table_in_series_order()
    {
        await using var harness = Shelf();
        var component = await OpenShelf(harness);

        // The shelf takes the tab whole: no chapter tree beside it.
        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));

        component.WaitForAssertion(() => Assert.Equal("· 1", Text(component, "brain-books-count-up-next")));
        Assert.Equal(["Caliban's War"], CardTitles(component));
        Assert.Equal("Caliban's War", Text(component, "brain-books-detail-title"));

        await OpenReadAsTable(component);
        component.WaitForAssertion(() => Assert.Equal(5, Titles(component).Count));

        Assert.Equal("· 5", component.Find("[data-testid='brain-books-count-read']").TextContent.Trim());
        Assert.Equal("· 1", component.Find("[data-testid='brain-books-count-wishlist']").TextContent.Trim());
        Assert.Equal(
            ["The Final Empire", "Leviathan Wakes", "The Way of Kings", "Words of Radiance", "Getting Things Done"],
            Titles(component));

        Assert.Equal(["Title", "Series", "Author", "Rating"], component.FindAll("[data-testid='brain-books-table'] th").Select(th => th.TextContent.Trim()));
        Assert.Contains("Weekly review is the useful part.", component.Find("[data-testid='brain-books-table']").TextContent, StringComparison.Ordinal);
        Assert.Contains("★★★★★", component.Find("[data-testid='brain-books-table']").TextContent, StringComparison.Ordinal);
        Assert.Contains("The Stormlight Archive #1", component.Find("[data-testid='brain-books-table']").TextContent, StringComparison.Ordinal);
        Assert.Equal("resources/books/the-final-empire.md", component.Find("[data-testid='brain-books-path']").TextContent.Trim());
    }

    [Fact]
    public async Task An_author_narrows_the_series_chips_and_standalone_and_search_filter()
    {
        await using var harness = Shelf();
        var component = await OpenBooks(harness);

        Assert.Equal(["All", "Mistborn", "The Expanse", "The Stormlight Archive", "Standalone"], Chips(component, "brain-books-series"));

        await component.ClickAsync("[data-testid='brain-books-author-brandon-sanderson']");
        component.WaitForAssertion(() => Assert.Equal(["All", "Mistborn", "The Stormlight Archive", "Standalone"], Chips(component, "brain-books-series")));
        Assert.Equal(["The Final Empire", "The Way of Kings", "Words of Radiance"], Titles(component));

        await component.ClickAsync("[data-testid='brain-books-series-the-stormlight-archive']");
        component.WaitForAssertion(() => Assert.Equal(["The Way of Kings", "Words of Radiance"], CoverTitles(component, "brain-books-run-read")));

        await component.ClickAsync("[data-testid='brain-books-author-all']");
        await component.ClickAsync("[data-testid='brain-books-series-standalone']");
        component.WaitForAssertion(() => Assert.Equal(["Getting Things Done"], Titles(component)));

        await component.ClickAsync("[data-testid='brain-books-series-all']");
        await component.InputAsync("[data-testid='brain-books-search'] input", "expanse");
        component.WaitForAssertion(() => Assert.Equal(["Leviathan Wakes"], Titles(component)));
    }

    [Fact]
    public async Task A_series_shows_what_is_read_then_the_books_that_follow_in_order()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);

        await component.ClickAsync("[data-testid='brain-books-series-saga']");
        component.WaitForAssertion(() =>
            Assert.Equal(["Saga One", "Saga Two", "Saga Five"], CoverTitles(component, "brain-books-run-read")));

        Assert.Equal(["Saga Three", "Saga Four", "Saga Six"], CoverTitles(component, "brain-books-run-to-read"));
        Assert.Equal("· read 3 of 6", Text(component, "brain-books-run-count"));
        Assert.Equal(["Read 2026-01", "Read 2026-09", "Read 2026-05"], component.FindAll("[data-testid='brain-books-run-month']").Select(month => month.TextContent.Trim()));
        var next = Assert.Single(component.FindAll("[data-testid='brain-books-run-next']"));
        Assert.Contains("Saga Three", next.ParentElement!.TextContent, StringComparison.Ordinal);

        await component.ClickAsync("[data-testid='brain-books-series-all']");
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='brain-books-run']")));
    }

    [Fact]
    public async Task The_selected_books_series_line_opens_its_run()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);

        await component.ClickAsync("[data-testid='brain-books-tile-resources-books-saga-3-md']");
        component.WaitForAssertion(() => Assert.Equal("Saga Three", Text(component, "brain-books-detail-title")));

        await component.ClickAsync("[data-testid='brain-books-detail-series']");
        component.WaitForAssertion(() =>
            Assert.Equal(["Saga Three", "Saga Four", "Saga Six"], CoverTitles(component, "brain-books-run-to-read")));
        Assert.Equal("Saga Three", Text(component, "brain-books-detail-title"));
    }

    [Fact]
    public async Task A_star_writes_the_rating_into_the_book()
    {
        await using var harness = Shelf();
        var component = await OpenBooks(harness);

        await component.ClickAsync("[data-testid='brain-books-row-resources-books-the-way-of-kings-md']");
        component.WaitForAssertion(() => Assert.Equal("The Way of Kings", component.Find("[data-testid='brain-books-detail-title']").TextContent.Trim()));
        Assert.Equal("true", component.Find("[data-testid='brain-books-star-5']").GetAttribute("aria-checked"));

        await component.ClickAsync("[data-testid='brain-books-star-2']");

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "the-way-of-kings.md");
        component.WaitForAssertion(() => Assert.Equal(WayOfKings.Replace("rating: 5", "rating: 2", StringComparison.Ordinal), File.ReadAllText(path)));
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='brain-books-star-2']").GetAttribute("aria-checked")));
    }

    [Fact]
    public async Task A_wishlist_book_has_no_stars_and_mark_as_read_moves_it_to_read()
    {
        await using var harness = Shelf();
        var component = await OpenBooks(harness);

        await component.ClickAsync("[data-testid='brain-books-list-wishlist']");
        component.WaitForAssertion(() => Assert.Equal(["Caliban's War"], Titles(component)));
        Assert.Equal(["Title", "Series", "Author"], component.FindAll("[data-testid='brain-books-table'] th").Select(th => th.TextContent.Trim()));
        Assert.Empty(component.FindAll("[data-testid='brain-books-stars']"));

        await component.ClickAsync("[data-testid='brain-books-mark-read']");

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "calibans-war.md");
        component.WaitForAssertion(() =>
        {
            var text = File.ReadAllText(path);
            Assert.Contains("status: read\nread: " + DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) + "\n", text, StringComparison.Ordinal);
        });
        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 6", component.Find("[data-testid='brain-books-count-read']").TextContent.Trim());
            Assert.Equal("Caliban's War", component.Find("[data-testid='brain-books-detail-title']").TextContent.Trim());
            Assert.NotEmpty(component.FindAll("[data-testid='brain-books-stars']"));
        });
    }

    [Fact]
    public async Task The_note_is_saved_into_the_body_when_the_field_is_left()
    {
        await using var harness = Shelf();
        var component = await OpenBooks(harness);

        await component.ClickAsync("[data-testid='brain-books-row-resources-books-getting-things-done-md']");
        component.WaitForAssertion(() => Assert.Equal("Weekly review is the useful part.", component.Find("[data-testid='brain-books-note'] textarea").GetAttribute("value") ?? component.Find("[data-testid='brain-books-note'] textarea").TextContent));

        await component.InputAsync("[data-testid='brain-books-note'] textarea", "Weekly review.\nAnd contexts.");
        // Found and left in one dispatcher turn: a render landing in between (a
        // reload the harness's own writes set off) would leave a stale handler id.
        await component.InvokeAsync(() => component.Find(".brain-books__note").TriggerEventAsync("onfocusout", new Microsoft.AspNetCore.Components.Web.FocusEventArgs()));

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "getting-things-done.md");
        component.WaitForAssertion(() => Assert.Equal(
            Gtd.Replace("Weekly review is the useful part.\n", "Weekly review.\nAnd contexts.\n", StringComparison.Ordinal),
            File.ReadAllText(path)));
    }

    [Fact]
    public async Task Add_book_writes_a_new_note_under_resources_books()
    {
        await using var harness = Shelf();
        var component = await OpenBooks(harness);

        await component.ClickAsync("[data-testid='brain-books-add']");
        await component.InputAsync("[data-testid='brain-books-add-title'] input", "Oathbringer");
        await component.InputAsync("[data-testid='brain-books-add-author'] input", "Brandon Sanderson");
        await component.InputAsync("[data-testid='brain-books-add-series'] input", "The Stormlight Archive");
        await component.InputAsync("[data-testid='brain-books-add-index'] input", "3");
        await component.ClickAsync("[data-testid='brain-books-add-wishlist']");
        await component.ClickAsync("[data-testid='brain-books-add-save']");

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "oathbringer.md");
        component.WaitForAssertion(() => Assert.True(File.Exists(path)));
        Assert.Equal(
            "# Oathbringer\n\n```meta\ntype: book\nauthor: Brandon Sanderson\nseries: The Stormlight Archive\nseries-index: 3\nstatus: wishlist\nread:\nrating:\n```\n",
            File.ReadAllText(path));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 2", component.Find("[data-testid='brain-books-count-wishlist']").TextContent.Trim());
            Assert.Equal("Oathbringer", component.Find("[data-testid='brain-books-detail-title']").TextContent.Trim());
            Assert.Equal("resources/books/oathbringer.md", component.Find("[data-testid='brain-books-path']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task The_lens_narrows_the_lists_their_counts_and_the_chips_and_follows_the_lens()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/work/getting-things-done.md", Gtd);
        harness.WriteNote("resources/books/work/calibans-war.md", Caliban);
        harness.WriteNote("resources/books/personal/the-way-of-kings.md", WayOfKings);
        harness.WriteNote("resources/books/personal/words-of-radiance.md", Words);
        harness.WriteNote("resources/books/leviathan-wakes.md", Leviathan);

        var component = await OpenBooks(harness, read: 4);

        // Picked under All, Sanderson has no book under Work: the chip lets go.
        await component.ClickAsync("[data-testid='brain-books-author-brandon-sanderson']");
        component.WaitForAssertion(() => Assert.Equal(["The Way of Kings", "Words of Radiance"], Titles(component)));

        harness.LifeLens.SetLens(BrainLifeLens.Work);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 1", component.Find("[data-testid='brain-books-count-read']").TextContent.Trim());
            Assert.Equal("· 1", component.Find("[data-testid='brain-books-count-wishlist']").TextContent.Trim());
            Assert.Equal(["Getting Things Done"], Titles(component));
            Assert.Equal(["All", "David Allen"], Chips(component, "brain-books-authors"));
            Assert.Equal(["All", "Standalone"], Chips(component, "brain-books-series"));
            Assert.Equal("resources/books/work/getting-things-done.md", component.Find("[data-testid='brain-books-path']").TextContent.Trim());
        });

        harness.LifeLens.SetLens(BrainLifeLens.Personal);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 2", component.Find("[data-testid='brain-books-count-read']").TextContent.Trim());
            Assert.Equal("· 0", component.Find("[data-testid='brain-books-count-wishlist']").TextContent.Trim());
            Assert.Equal(["The Way of Kings", "Words of Radiance"], Titles(component));
            Assert.Equal(["All", "The Stormlight Archive", "Standalone"], Chips(component, "brain-books-series"));
        });

        harness.LifeLens.SetLens(BrainLifeLens.All);
        component.WaitForAssertion(() => Assert.Equal("· 4", component.Find("[data-testid='brain-books-count-read']").TextContent.Trim()));
    }

    [Fact]
    public async Task Up_next_holds_the_new_book_the_gap_and_what_is_not_started_once_each()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);

        component.WaitForAssertion(() => Assert.Equal(["Saga Six"], CardTitles(component)));
        Assert.Equal("You read #1\u20135 \u00b7 last 2026-09", Text(component, "brain-books-new-caption"));
        Assert.Equal("New", Text(component, "brain-books-new-badge"));

        Assert.Equal(["Saga Three"], CoverTitles(component, "brain-books-section-continue"));
        var tile = component.Find("[data-testid='brain-books-section-continue'] [data-testid='brain-books-tile-progress']");
        Assert.Equal("3 of 6", tile.QuerySelector(".metric-meter__reading")!.TextContent.Trim());

        Assert.Equal(["Fresh Start", "Alone"], CoverTitles(component, "brain-books-section-not-started"));
        Assert.Equal(["All", "Series", "Standalone", "By authors I read"], Chips(component, "brain-books-not-started-filters"));

        // Each book once: Up next counts four, Saga Four waits behind Saga Three.
        Assert.Equal("· 4", Text(component, "brain-books-count-up-next"));
        Assert.Equal("· 5", Text(component, "brain-books-count-wishlist"));
        Assert.Empty(component.FindAll("[data-testid='brain-books-tile-resources-books-saga-4-md']"));

        // No Covers or Table on Up next.
        Assert.Empty(component.FindAll("[data-testid='brain-books-layouts']"));
    }

    [Fact]
    public async Task The_not_started_chips_pick_series_standalone_and_authors_i_read()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal(2, CoverTitles(component, "brain-books-section-not-started").Count));

        await component.ClickAsync("[data-testid='brain-books-not-started-authors-i-read']");
        component.WaitForAssertion(() => Assert.Equal(["Fresh Start"], CoverTitles(component, "brain-books-section-not-started")));

        await component.ClickAsync("[data-testid='brain-books-not-started-standalone']");
        component.WaitForAssertion(() => Assert.Equal(["Alone"], CoverTitles(component, "brain-books-section-not-started")));

        await component.ClickAsync("[data-testid='brain-books-not-started-series']");
        component.WaitForAssertion(() => Assert.Equal(["Fresh Start"], CoverTitles(component, "brain-books-section-not-started")));

        await component.ClickAsync("[data-testid='brain-books-not-started-all']");
        component.WaitForAssertion(() => Assert.Equal(["Fresh Start", "Alone"], CoverTitles(component, "brain-books-section-not-started")));
    }

    [Fact]
    public async Task The_selected_book_shows_its_cover_and_series_progress()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);

        await component.ClickAsync("[data-testid='brain-books-tile-resources-books-saga-3-md']");

        component.WaitForAssertion(() => Assert.Equal("Saga Three", Text(component, "brain-books-detail-title")));
        var progress = component.Find("[data-testid='brain-books-detail-progress']");
        Assert.Equal("Read", progress.QuerySelector(".metric-meter__label")!.TextContent.Trim());
        Assert.Equal("3 of 6", progress.QuerySelector(".metric-meter__reading")!.TextContent.Trim());
        Assert.Equal("Saga Three by Ann Leckie, no cover", component.Find("[data-testid='brain-books-detail-cover-jacket']").GetAttribute("aria-label"));
        Assert.NotEmpty(component.FindAll("[data-testid='brain-books-mark-read']"));

        // A standalone book has no series to be through.
        await component.ClickAsync("[data-testid='brain-books-tile-resources-books-alone-md']");
        component.WaitForAssertion(() => Assert.Equal("Alone", Text(component, "brain-books-detail-title")));
        Assert.Empty(component.FindAll("[data-testid='brain-books-detail-progress']"));
    }

    [Fact]
    public async Task Mark_as_read_on_up_next_stays_on_up_next_and_the_book_leaves_it()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);

        await component.ClickAsync("[data-testid='brain-books-tile-resources-books-saga-3-md']");
        component.WaitForAssertion(() => Assert.Equal("Saga Three", Text(component, "brain-books-detail-title")));
        Assert.Equal("· 3", Text(component, "brain-books-count-read"));

        await component.ClickAsync("[data-testid='brain-books-mark-read']");

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "saga-3.md");
        component.WaitForAssertion(() => Assert.Contains("status: read\n", File.ReadAllText(path), StringComparison.Ordinal));
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-books-list-up-next']").GetAttribute("aria-checked"));
            Assert.Equal("· 4", Text(component, "brain-books-count-read"));
            Assert.Empty(component.FindAll("[data-testid='brain-books-tile-resources-books-saga-3-md']"));
            Assert.Equal(["Saga Four"], CoverTitles(component, "brain-books-section-continue"));
            Assert.NotEqual("Saga Three", Text(component, "brain-books-detail-title"));
        });
    }

    [Fact]
    public async Task Read_shows_covers_in_the_table_order_and_toggles_to_the_table()
    {
        await using var harness = Shelf();
        var component = await OpenShelf(harness);

        await component.ClickAsync("[data-testid='brain-books-list-read']");
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='brain-books-layout-covers']").GetAttribute("aria-checked")));
        var covers = CoverTitles(component);
        Assert.Equal(["The Final Empire", "Leviathan Wakes", "The Way of Kings", "Words of Radiance", "Getting Things Done"], covers);
        Assert.Empty(component.FindAll("[data-testid='brain-books-table']"));

        await component.ClickAsync("[data-testid='brain-books-layout-table']");
        component.WaitForAssertion(() => Assert.Equal(covers, Titles(component)));
        Assert.Empty(component.FindAll("[data-testid='brain-books-covers']"));

        await component.ClickAsync("[data-testid='brain-books-layout-covers']");
        component.WaitForAssertion(() => Assert.Equal(covers, CoverTitles(component)));
    }

    [Fact]
    public async Task A_book_without_a_cover_it_can_show_draws_a_jacket_coloured_by_its_title()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/dune.md", Book("Dune", null, null, read: false, "Frank Herbert"));
        harness.WriteNote("resources/books/dune-again.md", Book("Dune", null, null, read: false, "Someone Else", cover: "../../../outside.jpg"));
        harness.WriteNote("resources/books/missing.md", Book("Missing Cover", null, null, read: false, "Ada", cover: "covers/missing.png"));
        harness.WriteNote("resources/books/shown.md", Book("Shown Cover", null, null, read: false, "Ada", cover: "covers/shown.png"));
        var image = Path.Combine(harness.BrainFolder, "resources", "books", "covers", "shown.png");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllBytes(image, [0x89, 0x50, 0x4E, 0x47]);

        var component = await OpenShelf(harness);
        await component.ClickAsync("[data-testid='brain-books-list-wishlist']");
        component.WaitForAssertion(() => Assert.Equal(4, CoverTitles(component).Count));

        component.WaitForAssertion(() => Assert.Equal(
            "data:image/png;base64,iVBORw==",
            component.Find("[data-testid='brain-books-cover-resources-books-shown-md-image']").GetAttribute("src")));
        // Beside its own title a front is decorative; the selected book's cover is named.
        Assert.Equal(string.Empty, component.Find("[data-testid='brain-books-cover-resources-books-shown-md-image']").GetAttribute("alt"));
        Assert.Equal("true", component.Find("[data-testid='brain-books-cover-resources-books-dune-md-jacket']").GetAttribute("aria-hidden"));
        await component.ClickAsync("[data-testid='brain-books-tile-resources-books-shown-md']");
        component.WaitForAssertion(() => Assert.Equal("Cover of Shown Cover", component.Find("[data-testid='brain-books-detail-cover-image']").GetAttribute("alt")));

        var first = component.Find("[data-testid='brain-books-cover-resources-books-dune-md-jacket']");
        var second = component.Find("[data-testid='brain-books-cover-resources-books-dune-again-md-jacket']");
        component.Find("[data-testid='brain-books-cover-resources-books-missing-md-jacket']");
        Assert.Contains("Frank Herbert", first.TextContent, StringComparison.Ordinal);
        Assert.Contains("Someone Else", second.TextContent, StringComparison.Ordinal);
        Assert.Equal(first.GetAttribute("class"), second.GetAttribute("class"));
        Assert.Contains($"brain-books__jacket--tone-{BrainBooks.CoverTone("Dune")}", first.GetAttribute("class"), StringComparison.Ordinal);

        // An image the browser cannot load falls back to the jacket too. Found and
        // raised in one renderer turn: the cover pass keeps rendering as covers land.
        await component.InvokeAsync(() => component.Find("[data-testid='brain-books-cover-resources-books-shown-md-image']").TriggerEventAsync("onerror", new Microsoft.AspNetCore.Components.Web.ErrorEventArgs()));
        component.WaitForAssertion(() => component.Find("[data-testid='brain-books-cover-resources-books-shown-md-jacket']"));
    }

    [Fact]
    public async Task The_lens_and_the_search_narrow_every_up_next_section_and_its_count()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/personal/saga-1.md", Book("Saga One", "Saga", "1", read: true, "Iain Banks", "2026-01"));
        harness.WriteNote("resources/books/personal/saga-2.md", Book("Saga Two", "Saga", "2", read: false, "Iain Banks"));
        harness.WriteNote("resources/books/personal/hain-1.md", Book("Hain One", "Hain", "1", read: true, "Ursula K. Le Guin", "2026-02"));
        harness.WriteNote("resources/books/personal/hain-2.md", Book("Hain Two", "Hain", "2", read: false, "Ursula K. Le Guin"));
        harness.WriteNote("resources/books/personal/banks-alone.md", Book("Banks Alone", null, null, read: false, "Iain Banks"));
        harness.WriteNote("resources/books/work/gtd.md", Book("Getting Things Done", null, null, read: false, "David Allen"));

        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal("· 4", Text(component, "brain-books-count-up-next")));
        Assert.Equal(["Hain Two", "Saga Two"], CardTitles(component));

        await component.InputAsync("[data-testid='brain-books-search'] input", "Banks");
        component.WaitForAssertion(() =>
        {
            Assert.Equal(["Saga Two"], CardTitles(component));
            Assert.Equal(["Banks Alone"], CoverTitles(component, "brain-books-section-not-started"));
            Assert.Equal("· 2", Text(component, "brain-books-count-up-next"));
        });

        await component.InputAsync("[data-testid='brain-books-search'] input", string.Empty);
        harness.LifeLens.SetLens(BrainLifeLens.Work);
        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 1", Text(component, "brain-books-count-up-next"));
            Assert.Empty(CardTitles(component));
            Assert.Equal(["Getting Things Done"], CoverTitles(component, "brain-books-section-not-started"));
            Assert.Equal(["All", "David Allen"], Chips(component, "brain-books-authors"));
        });
    }

    [Fact]
    public async Task A_not_started_chip_with_nothing_under_it_keeps_the_chips_and_lets_go_on_another_list()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/fresh-1.md", Book("Fresh Start", "Fresh", "1", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/fresh-2.md", Book("Fresh Again", "Fresh", "2", read: false, "Ann Leckie"));
        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal(["Fresh Start", "Fresh Again"], CoverTitles(component, "brain-books-section-not-started")));

        // Nobody here has a read book, so the chip leaves Up next with nothing to show.
        await component.ClickAsync("[data-testid='brain-books-not-started-authors-i-read']");
        component.WaitForAssertion(() =>
        {
            Assert.Empty(CoverTitles(component, "brain-books-section-not-started"));
            Assert.NotEmpty(component.FindAll("[data-testid='brain-books-section-not-started-none']"));
            Assert.Empty(component.FindAll("[data-testid='brain-books-up-next-empty']"));

            // A chip narrows its section's badge, never the tab's count.
            Assert.Equal("· 0", Text(component, "brain-books-section-not-started-count"));
            Assert.Equal("· 2", Text(component, "brain-books-count-up-next"));
        });

        // The chips are still there, so the chip can be let go.
        await component.ClickAsync("[data-testid='brain-books-not-started-all']");
        component.WaitForAssertion(() =>
        {
            Assert.Equal(2, CoverTitles(component, "brain-books-section-not-started").Count);
            Assert.Equal("· 2", Text(component, "brain-books-count-up-next"));
        });

        // Another list lets the chip go.
        await component.ClickAsync("[data-testid='brain-books-not-started-standalone']");
        component.WaitForAssertion(() => Assert.Empty(CoverTitles(component, "brain-books-section-not-started")));
        await component.ClickAsync("[data-testid='brain-books-list-wishlist']");
        await component.ClickAsync("[data-testid='brain-books-list-up-next']");
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-books-not-started-all']").GetAttribute("aria-checked"));
            Assert.Equal(2, CoverTitles(component, "brain-books-section-not-started").Count);
        });
    }

    [Fact]
    public async Task A_not_started_chip_stays_under_a_lens_that_leaves_the_section_a_book()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/personal/alone.md", Book("Alone", null, null, read: false, "Bea Nobody"));
        harness.WriteNote("resources/books/work/fresh-2.md", Book("Fresh Again", "Fresh", "2", read: false, "Ann Leckie"));
        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal(2, CoverTitles(component, "brain-books-section-not-started").Count));

        await component.ClickAsync("[data-testid='brain-books-not-started-standalone']");
        component.WaitForAssertion(() => Assert.Equal(["Alone"], CoverTitles(component, "brain-books-section-not-started")));

        // Under Work the section still holds a book: the person's chip stays, showing nothing.
        harness.LifeLens.SetLens(BrainLifeLens.Work);
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-books-not-started-standalone']").GetAttribute("aria-checked"));
            Assert.Empty(CoverTitles(component, "brain-books-section-not-started"));
            Assert.NotEmpty(component.FindAll("[data-testid='brain-books-section-not-started-none']"));
        });
    }

    [Fact]
    public async Task A_not_started_chip_lets_go_when_the_lens_leaves_the_section_no_book()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote("resources/books/personal/alone.md", Book("Alone", null, null, read: false, "Bea Nobody"));
        harness.WriteNote("resources/books/personal/fresh-1.md", Book("Fresh Start", "Fresh", "1", read: false, "Ann Leckie"));
        harness.WriteNote("resources/books/work/done.md", Book("Work Done", null, null, read: true, "Cy"));
        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal(2, CoverTitles(component, "brain-books-section-not-started").Count));

        await component.ClickAsync("[data-testid='brain-books-not-started-standalone']");
        component.WaitForAssertion(() => Assert.Equal(["Alone"], CoverTitles(component, "brain-books-section-not-started")));

        harness.LifeLens.SetLens(BrainLifeLens.Work);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='brain-books-up-next-empty']")));

        harness.LifeLens.SetLens(BrainLifeLens.All);
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-books-not-started-all']").GetAttribute("aria-checked"));
            Assert.Equal(["Fresh Start", "Alone"], CoverTitles(component, "brain-books-section-not-started"));
        });
    }

    [Fact]
    public async Task The_tab_counts_follow_the_lens_and_the_search_and_never_a_chip()
    {
        await using var harness = Series();
        var component = await OpenShelf(harness);
        component.WaitForAssertion(() => Assert.Equal("· 4", Text(component, "brain-books-count-up-next")));

        await component.ClickAsync("[data-testid='brain-books-author-bea-nobody']");
        component.WaitForAssertion(() => Assert.Equal(["Alone"], CoverTitles(component, "brain-books-section-not-started")));
        Assert.Equal("· 4", Text(component, "brain-books-count-up-next"));
        Assert.Equal("· 3", Text(component, "brain-books-count-read"));

        await component.InputAsync("[data-testid='brain-books-search'] input", "Saga");
        component.WaitForAssertion(() =>
        {
            Assert.Equal("· 2", Text(component, "brain-books-count-up-next"));
            Assert.Equal("· 3", Text(component, "brain-books-count-read"));
            Assert.Equal("· 3", Text(component, "brain-books-count-wishlist"));
        });
    }

    [Fact]
    public async Task Closing_the_shelf_while_a_write_is_in_flight_ends_it_quietly()
    {
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var shelf = new HeldShelf();
        // The view sends its writes through the Brain's use cases, over the shelf the host registers.
        context.Services.AddSingleton<IBrainBookShelf>(shelf);
        context.Services.AddBrainUseCases();
        var component = context.Render<Backlog.Modules.Brain.UI.BrainBookShelfView>(parameters => parameters.Add(view => view.Shelf, shelf));
        component.WaitForAssertion(() => component.Find("[data-testid='brain-books-mark-read']"));
        var reads = shelf.Reads;

        var click = component.Find("[data-testid='brain-books-mark-read']").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());
        await shelf.MarkReadStarted.Task.WaitAsync(TestContext.Current.CancellationToken);

        await context.DisposeComponentsAsync();
        shelf.FinishMarkRead.SetResult(BrainBookWrite.To(HeldShelf.Path));

        // The write resumes into a closed view: it neither throws nor reads the shelf again.
        await click.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(reads, shelf.Reads);
    }

    [Fact]
    public async Task A_saved_note_stays_in_the_box_when_the_shelf_redraws_before_it_is_read_again()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);

        await SaveWithARedrawBeforeTheReadLands(component, shelf, "New note.");

        Assert.Equal("New note.", NoteText(component));
    }

    [Fact]
    public async Task Leaving_the_note_after_a_save_writes_nothing_more()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);
        await SaveWithARedrawBeforeTheReadLands(component, shelf, "New note.");

        await LeaveNote(component);

        Assert.Equal(["New note."], shelf.NotesSent);
    }

    [Fact]
    public async Task A_note_changed_on_disk_shows_in_an_untouched_box_and_leaving_it_writes_nothing()
    {
        await using var context = NoteContext(out var shelf);
        var source = new ChangingSource();
        var component = await OpenNote(context, shelf, source);

        shelf.Change(book => book with { Title = "Changed on disk", Note = "Written elsewhere." });
        source.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Equal("Changed on disk", Text(component, "brain-books-detail-title")));

        Assert.Equal("Written elsewhere.", NoteText(component));
        await LeaveNote(component);
        Assert.Empty(shelf.NotesSent);
    }

    [Fact]
    public async Task Unsaved_typing_survives_a_redraw_and_a_reload_and_is_saved_when_the_box_is_left()
    {
        await using var context = NoteContext(out var shelf);
        var source = new ChangingSource();
        var component = await OpenNote(context, shelf, source);
        await TypeNote(component, "Still typing");

        component.Render(parameters => parameters.Add(view => view.Shelf, shelf));
        Assert.Equal("Still typing", NoteText(component));

        shelf.Change(book => book with { Title = "Changed on disk" });
        source.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Equal("Changed on disk", Text(component, "brain-books-detail-title")));
        Assert.Equal("Still typing", NoteText(component));

        await LeaveNote(component);
        Assert.Equal(["Still typing"], shelf.NotesSent);
    }

    [Fact]
    public async Task A_space_typed_at_the_end_of_the_note_survives_a_reload()
    {
        await using var context = NoteContext(out var shelf);
        var source = new ChangingSource();
        var component = await OpenNote(context, shelf, source);
        await TypeNote(component, "Old note. ");

        shelf.Change(book => book with { Title = "Changed on disk" });
        source.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Equal("Changed on disk", Text(component, "brain-books-detail-title")));

        Assert.Equal("Old note. ", NoteText(component));
    }

    [Fact]
    public async Task A_refused_note_keeps_the_typed_text_and_is_sent_again_on_the_next_leave()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);
        await TypeNote(component, "New note.");

        shelf.RefuseNotes = true;
        await LeaveNote(component);
        Assert.Equal("New note.", NoteText(component));

        shelf.RefuseNotes = false;
        await LeaveNote(component);
        Assert.Equal(["New note.", "New note."], shelf.NotesSent);
        Assert.Equal("New note.", NoteText(component));
    }

    [Fact]
    public async Task Restoring_the_old_note_while_a_save_is_pending_writes_it_last()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);
        var write = shelf.HoldNextNote();
        await TypeNote(component, "New note.");
        var first = LeaveNote(component);
        await write.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        await TypeNote(component, "Old note.");
        var second = LeaveNote(component);
        write.Finish.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["New note.", "Old note."], shelf.NotesSent);
        Assert.Equal("Old note.", shelf.StoredNote);
        Assert.Equal("Old note.", NoteText(component));
    }

    [Fact]
    public async Task Leaving_twice_with_the_same_text_while_a_save_is_pending_writes_it_once()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);
        var write = shelf.HoldNextNote();
        await TypeNote(component, "New note.");
        var first = LeaveNote(component);
        await write.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        var second = LeaveNote(component);
        write.Finish.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["New note."], shelf.NotesSent);
    }

    [Fact]
    public async Task A_reload_while_a_save_is_pending_keeps_the_old_note_typed_back()
    {
        await using var context = NoteContext(out var shelf);
        var source = new ChangingSource();
        var component = await OpenNote(context, shelf, source);
        var write = shelf.HoldNextNote();
        await TypeNote(component, "New note.");
        var leaving = LeaveNote(component);
        await write.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
        await TypeNote(component, "Old note.");

        shelf.Change(book => book with { Title = "Changed on disk" });
        source.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Equal("Changed on disk", Text(component, "brain-books-detail-title")));
        write.Finish.SetResult();
        await leaving.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Old note.", NoteText(component));
    }

    [Fact]
    public async Task Coming_back_to_a_saved_book_before_the_shelf_is_read_again_shows_the_saved_note()
    {
        await using var context = NoteContext(out var shelf);
        shelf.Add(OtherReadBook);
        var component = await OpenNote(context, shelf);
        await TypeNote(component, "New note.");
        var read = shelf.HoldNextRead();
        var saving = LeaveNote(component);
        await component.ClickAsync(OtherTile);
        await read.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        await component.ClickAsync(NotedTile);
        var shown = NoteText(component);
        await TypeNote(component, shown + " More.");
        var savingMore = LeaveNote(component);
        read.Finish.SetResult();
        await Task.WhenAll(saving, savingMore).WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal("New note.", shown);
        Assert.Equal("New note. More.", shelf.StoredNote);
        Assert.Equal("New note. More.", NoteText(component));
    }

    [Fact]
    public async Task Coming_back_to_a_book_while_its_save_is_pending_shows_the_text_being_saved()
    {
        await using var context = NoteContext(out var shelf);
        shelf.Add(OtherReadBook);
        var component = await OpenNote(context, shelf);
        await TypeNote(component, "New note.");
        var write = shelf.HoldNextNote();
        var saving = LeaveNote(component);
        await write.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        await component.ClickAsync(OtherTile);
        Assert.Equal("Other note.", NoteText(component));
        await component.ClickAsync(NotedTile);
        Assert.Equal("New note.", NoteText(component));

        write.Finish.SetResult();
        await saving.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal("New note.", NoteText(component));
        Assert.Equal(["New note."], shelf.NotesSent);
    }

    [Fact]
    public async Task A_rating_keeps_the_unsaved_typing_in_the_note()
    {
        await using var context = NoteContext(out var shelf);
        var component = await OpenNote(context, shelf);
        await TypeNote(component, "Still typing");

        await component.ClickAsync("[data-testid='brain-books-star-5']");

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='brain-books-star-5']").GetAttribute("aria-checked")));
        Assert.Equal("Still typing", NoteText(component));
        await LeaveNote(component);
        Assert.Equal(["Still typing"], shelf.NotesSent);
    }

    [Theory]
    [InlineData("brain-books-list-wishlist")]
    [InlineData("brain-books-list-up-next")]
    public async Task Mark_as_read_keeps_the_unsaved_typing_with_its_book(string list)
    {
        await using var context = NoteContext(out var shelf);
        shelf.Change(book => book with { Status = BrainBookStatus.Wishlist, Rating = null });
        // Another book on the list, which the side falls to while the marked one leaves it.
        shelf.Add(new BrainBook("resources/books/other.md", "Other", "Ada", null, null, BrainBookStatus.Wishlist, [], null, "Other note."));
        var component = await OpenNote(context, shelf, list: list);
        await TypeNote(component, "Still typing");

        await component.ClickAsync("[data-testid='brain-books-mark-read']");
        component.WaitForAssertion(() => Assert.Equal("· 1", Text(component, "brain-books-count-read")));
        await component.ClickAsync("[data-testid='brain-books-list-read']");

        Assert.Equal("Noted", Text(component, "brain-books-detail-title"));
        Assert.Equal("Still typing", NoteText(component));
        await LeaveNote(component);
        Assert.Equal(["Still typing"], shelf.NotesSent);
    }

    private const string NotedTile = "[data-testid='brain-books-tile-resources-books-noted-md']";
    private const string OtherTile = "[data-testid='brain-books-tile-resources-books-other-md']";

    private static BrainBook OtherReadBook => new("resources/books/other.md", "Other", "Ada", null, null, BrainBookStatus.Read, [], 3, "Other note.");

    private static BunitContext NoteContext(out NoteShelf shelf)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        shelf = new NoteShelf();
        context.Services.AddSingleton<IBrainBookShelf>(shelf);
        context.Services.AddBrainUseCases();
        return context;
    }

    private static async Task<IRenderedComponent<Backlog.Modules.Brain.UI.BrainBookShelfView>> OpenNote(
        BunitContext context,
        NoteShelf shelf,
        IDevbookPersonalSource? source = null,
        string list = "brain-books-list-read")
    {
        var component = context.Render<Backlog.Modules.Brain.UI.BrainBookShelfView>(parameters => parameters
            .Add(view => view.Shelf, shelf)
            .Add(view => view.Source, source));
        await component.ClickAsync($"[data-testid='{list}']");
        Assert.Equal("Old note.", NoteText(component));
        return component;
    }

    private static string? NoteText(IRenderedComponent<Backlog.Modules.Brain.UI.BrainBookShelfView> component) =>
        component.Find("[data-testid='brain-books-note'] textarea").GetAttribute("value");

    private static Task TypeNote(IRenderedComponent<Backlog.Modules.Brain.UI.BrainBookShelfView> component, string text) =>
        component.InputAsync("[data-testid='brain-books-note'] textarea", text);

    private static Task LeaveNote(IRenderedComponent<Backlog.Modules.Brain.UI.BrainBookShelfView> component) =>
        component.InvokeAsync(() => component.Find(".brain-books__note").TriggerEventAsync("onfocusout", new Microsoft.AspNetCore.Components.Web.FocusEventArgs()));

    /// <summary>Saves <paramref name="text"/> and has the parent draw the view again
    /// after the note is written and before the shelf's own read of it lands.</summary>
    private static async Task SaveWithARedrawBeforeTheReadLands(
        IRenderedComponent<Backlog.Modules.Brain.UI.BrainBookShelfView> component,
        NoteShelf shelf,
        string text)
    {
        await TypeNote(component, text);
        var read = shelf.HoldNextRead();
        var leaving = LeaveNote(component);
        await read.Started.Task.WaitAsync(TestContext.Current.CancellationToken);

        component.Render(parameters => parameters.Add(view => view.Shelf, shelf));

        read.Finish.SetResult();
        await leaving.WaitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A shelf in memory, opening with one read book that has a note. Its next read
    /// can be held, and so can the answer to its next note, which is stored by then.</summary>
    private sealed class NoteShelf : IBrainBookShelf
    {
        private const string Path = "resources/books/noted.md";

        private readonly List<BrainBook> _books = [new(Path, "Noted", "Ada", null, null, BrainBookStatus.Read, [], 3, "Old note.")];
        private HeldCall? _hold;
        private HeldCall? _holdNote;

        /// <summary>Every note asked to be written, the refused ones included.</summary>
        public List<string?> NotesSent { get; } = [];

        public bool RefuseNotes { get; set; }

        public void Add(BrainBook book) => _books.Add(book);

        /// <summary>Changes the noted book as another writer would: the view hears nothing of it.</summary>
        public void Change(Func<BrainBook, BrainBook> change) => Edit(Path, change);

        public HeldCall HoldNextRead() => _hold = new HeldCall();

        public HeldCall HoldNextNote() => _holdNote = new HeldCall();

        /// <summary>The noted book's note as it is stored now.</summary>
        public string StoredNote => _books.Single(book => book.Path == Path).Note;

        public async Task<IReadOnlyList<BrainBook>> ReadAsync(CancellationToken cancellationToken = default)
        {
            if (_hold is { } hold)
            {
                _hold = null;
                hold.Started.SetResult();
                await hold.Finish.Task.WaitAsync(cancellationToken);
            }

            return [.. _books];
        }

        public async Task<BrainBookWrite> SetNoteAsync(string path, string? note, CancellationToken cancellationToken = default)
        {
            NotesSent.Add(note);
            var written = RefuseNotes ? BrainBookWrite.Refused("Not now.") : Edit(path, book => book with { Note = note ?? string.Empty });
            if (_holdNote is { } hold)
            {
                _holdNote = null;
                hold.Started.SetResult();
                await hold.Finish.Task.WaitAsync(cancellationToken);
            }

            return written;
        }

        public Task<BrainBookWrite> SetRatingAsync(string path, int rating, CancellationToken cancellationToken = default) =>
            Task.FromResult(Edit(path, book => book with { Rating = rating }));

        public Task<BrainBookWrite> MarkReadAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult(Edit(path, book => book with { Status = BrainBookStatus.Read }));

        public Task<BrainBookWrite> AddAsync(BrainBookDraft draft, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string?> ReadCoverAsync(string bookPath, string cover, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

        private BrainBookWrite Edit(string path, Func<BrainBook, BrainBook> change)
        {
            var index = _books.FindIndex(book => book.Path == path);
            _books[index] = change(_books[index]);
            return BrainBookWrite.To(path);
        }
    }

    private sealed class HeldCall
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>A Brain source that only announces a change.</summary>
    private sealed class ChangingSource : IDevbookPersonalSource
    {
        public event Action? Changed;

        public void NotifyContentChanged() => Changed?.Invoke();

        public string FolderKey => "brain";
        public string? Root => "brain";
        public bool RootPresent() => true;
        public IReadOnlyList<DevbookTab> Tabs() => [];
        public IReadOnlyList<DevbookTab> HiddenTabs() => [];
        public IReadOnlyList<DevbookConflictPair> ConflictPairs() => [];
        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => [];
        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => DevbookFolderLocation.Unavailable(key, "Not used here.");
    }

    /// <summary>A shelf of one wishlist book whose Mark as read waits for the test.</summary>
    private sealed class HeldShelf : IBrainBookShelf
    {
        public const string Path = "resources/books/held.md";

        public int Reads { get; private set; }

        public TaskCompletionSource MarkReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<BrainBookWrite> FinishMarkRead { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<BrainBook>> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Task.FromResult<IReadOnlyList<BrainBook>>([new BrainBook(Path, "Held", "Ada", null, null, BrainBookStatus.Wishlist, [], null, string.Empty)]);
        }

        public Task<BrainBookWrite> MarkReadAsync(string path, CancellationToken cancellationToken = default)
        {
            MarkReadStarted.TrySetResult();
            return FinishMarkRead.Task;
        }

        public Task<BrainBookWrite> SetRatingAsync(string path, int rating, CancellationToken cancellationToken = default) => Task.FromResult(BrainBookWrite.To(path));

        public Task<BrainBookWrite> SetNoteAsync(string path, string? note, CancellationToken cancellationToken = default) => Task.FromResult(BrainBookWrite.To(path));

        public Task<BrainBookWrite> AddAsync(BrainBookDraft draft, CancellationToken cancellationToken = default) => Task.FromResult(BrainBookWrite.To(Path));

        public Task<string?> ReadCoverAsync(string bookPath, string cover, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    }
}
