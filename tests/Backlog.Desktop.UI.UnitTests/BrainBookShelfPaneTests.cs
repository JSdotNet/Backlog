using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Books collection tab as the shelf (local ADR 0076 §6,
/// <c>.devbook/domain/brain/features.md#books</c>, the canvas's "Books — shelf"):
/// Read and Wishlist with their counts, the search and the Author and Series
/// chips, the table in series order, the selected book with its stars, note and
/// Mark as read, and Add book — every change landing in the book's own file.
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

    private static IRenderedComponent<DevbookPane> OpenBooks(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Books", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Books").Click();
        component.WaitForAssertion(() => Assert.Equal(5, Titles(component).Count));
        return component;
    }

    private static IReadOnlyList<string> Titles(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-books-table'] .brain-books__title").Select(title => title.TextContent.Trim())];

    private static IReadOnlyList<string> Chips(IRenderedComponent<DevbookPane> component, string group) =>
        [.. component.FindAll($"[data-testid='{group}'] [role='radio']").Select(chip => chip.TextContent.Trim())];

    [Fact]
    public async Task The_books_tab_is_the_shelf_with_read_first_in_series_order()
    {
        await using var harness = Shelf();
        var component = OpenBooks(harness);

        // The shelf takes the tab whole: no chapter tree beside it.
        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));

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
        var component = OpenBooks(harness);

        Assert.Equal(["All", "Mistborn", "The Expanse", "The Stormlight Archive", "Standalone"], Chips(component, "brain-books-series"));

        await component.ClickAsync("[data-testid='brain-books-author-brandon-sanderson']");
        component.WaitForAssertion(() => Assert.Equal(["All", "Mistborn", "The Stormlight Archive", "Standalone"], Chips(component, "brain-books-series")));
        Assert.Equal(["The Final Empire", "The Way of Kings", "Words of Radiance"], Titles(component));

        await component.ClickAsync("[data-testid='brain-books-series-the-stormlight-archive']");
        component.WaitForAssertion(() => Assert.Equal(["The Way of Kings", "Words of Radiance"], Titles(component)));

        await component.ClickAsync("[data-testid='brain-books-author-all']");
        await component.ClickAsync("[data-testid='brain-books-series-standalone']");
        component.WaitForAssertion(() => Assert.Equal(["Getting Things Done"], Titles(component)));

        await component.ClickAsync("[data-testid='brain-books-series-all']");
        await component.InputAsync("[data-testid='brain-books-search'] input", "expanse");
        component.WaitForAssertion(() => Assert.Equal(["Leviathan Wakes"], Titles(component)));
    }

    [Fact]
    public async Task A_star_writes_the_rating_into_the_book()
    {
        await using var harness = Shelf();
        var component = OpenBooks(harness);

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
        var component = OpenBooks(harness);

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
        var component = OpenBooks(harness);

        await component.ClickAsync("[data-testid='brain-books-row-resources-books-getting-things-done-md']");
        component.WaitForAssertion(() => Assert.Equal("Weekly review is the useful part.", component.Find("[data-testid='brain-books-note'] textarea").GetAttribute("value") ?? component.Find("[data-testid='brain-books-note'] textarea").TextContent));

        await component.InputAsync("[data-testid='brain-books-note'] textarea", "Weekly review.\nAnd contexts.");
        component.Find(".brain-books__note").TriggerEvent("onfocusout", new Microsoft.AspNetCore.Components.Web.FocusEventArgs());

        var path = Path.Combine(harness.BrainFolder, "resources", "books", "getting-things-done.md");
        component.WaitForAssertion(() => Assert.Equal(
            Gtd.Replace("Weekly review is the useful part.\n", "Weekly review.\nAnd contexts.\n", StringComparison.Ordinal),
            File.ReadAllText(path)));
    }

    [Fact]
    public async Task Add_book_writes_a_new_note_under_resources_books()
    {
        await using var harness = Shelf();
        var component = OpenBooks(harness);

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

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Books", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Books").Click();
        component.WaitForAssertion(() => Assert.Equal(4, Titles(component).Count));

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
}
