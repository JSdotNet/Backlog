namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which remarks each row of the Devbook menu is marked with. A row is asked about by
/// the chapter key the read view keeps its remarks under — the area's folder in front of
/// a section row's path, the review folder in front of a review row's, an instructions
/// path as it is — so a row is marked exactly when opening it shows remarks. A folder
/// rolls up what is beneath it.
/// </summary>
public sealed class DevbookMenuRemarksTests
{
    private const string Alias = "backlog";

    [Fact]
    public void A_section_row_is_asked_about_under_its_areas_folder()
    {
        Assert.Equal(".domain/orders/context.md", DevbookMenuRemarks.ChapterKey(File("domain", "orders/context.md")));
        Assert.Equal(".design/README.md", DevbookMenuRemarks.ChapterKey(File("design", "README.md")));
    }

    [Fact]
    public void A_domain_unit_row_is_asked_about_its_file()
    {
        Assert.Equal(".domain/orders/domain.md", DevbookMenuRemarks.ChapterKey(File("domain", "orders/domain.md#order")));
    }

    [Fact]
    public void A_review_folder_row_is_asked_about_under_the_review_folder()
    {
        var tab = DevbookTabKeys.ReviewTabKey("docs/review");

        Assert.Equal("docs/review/notes/plan.md", DevbookMenuRemarks.ChapterKey(File(tab, "notes/plan.md")));
    }

    [Fact]
    public void An_instructions_row_is_asked_about_as_it_is()
    {
        Assert.Equal(".claude/rules/naming.md", DevbookMenuRemarks.ChapterKey(File("instructions", ".claude/rules/naming.md")));
    }

    [Fact]
    public void A_brain_row_a_message_and_a_folder_that_is_no_page_are_asked_about_nothing()
    {
        Assert.Null(DevbookMenuRemarks.ChapterKey(File(DevbookTabKeys.PersonalTabKey("work"), "work/plan.md")));
        Assert.Null(DevbookMenuRemarks.ChapterKey(new DevbookMenuNode("x", "Unable to read folder", "orders", DevbookMenuNodeKind.Message, "domain", [], false)));
        Assert.Null(DevbookMenuRemarks.ChapterKey(Folder("domain", "orders")));
    }

    [Fact]
    public void A_folder_whose_row_opens_its_own_page_is_asked_about_that_page()
    {
        Assert.Equal(".domain/orders/context.md", DevbookMenuRemarks.ChapterKey(Folder("domain", "orders/context.md")));
    }

    [Fact]
    public void A_page_shows_its_open_and_resolved_remarks()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/domain.md", "Why?");
        Typed(store, ".domain/orders/domain.md", "And this?");
        Typed(store, ".domain/billing/domain.md", "Settled.", resolved: true);
        var open = File("domain", "orders/domain.md");
        var resolved = File("domain", "billing/domain.md");
        var quiet = File("domain", "billing/actors.md");

        var remarks = DevbookMenuRemarks.Tally(Tree(Root("domain", open, resolved, quiet)), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(2, 0), remarks.For(open));
        Assert.Equal(new DevbookRemarkTally(0, 1), remarks.For(resolved));
        Assert.True(remarks.For(quiet).IsNone);
    }

    [Fact]
    public void Only_the_branch_being_read_counts()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/domain.md", "On main.");
        Typed(store, ".domain/orders/domain.md", "On the feature.", branch: "feature/x");
        var page = File("domain", "orders/domain.md");
        var tree = Tree(Root("domain", page));

        Assert.Equal(new DevbookRemarkTally(1, 0), DevbookMenuRemarks.Tally(tree, store, Alias, branch: null).For(page));
        Assert.Equal(new DevbookRemarkTally(1, 0), DevbookMenuRemarks.Tally(tree, store, Alias, branch: "feature/x").For(page));
        Assert.True(DevbookMenuRemarks.Tally(tree, store, Alias, branch: "other").For(page).IsNone);
    }

    [Fact]
    public void A_remark_left_through_the_relocated_folder_marks_the_row()
    {
        var store = new SessionDevbookAnnotationStore(folders: new StubFolderSource(DevbookFolderSetting.Defaults()));
        Typed(store, ".devbook/domain/orders/domain.md", "Left by the panel's spelling.");
        var page = File("domain", "orders/domain.md");

        var remarks = DevbookMenuRemarks.Tally(Tree(Root("domain", page)), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(1, 0), remarks.For(page));
    }

    [Fact]
    public void A_review_folder_file_a_section_also_reads_shows_the_sections_remark()
    {
        var folders = new StubFolderSource(DevbookFolderSetting.Defaults()) { ReviewFolderPaths = [".devbook"] };
        var store = new SessionDevbookAnnotationStore(folders: folders);
        Typed(store, ".arc42/adr/0001-use-blazor.md", "Left on the architecture surface.");
        var tab = DevbookTabKeys.ReviewTabKey(".devbook");
        var page = File(tab, "arc42/adr/0001-use-blazor.md");

        var remarks = DevbookMenuRemarks.Tally(Tree(Root(tab, page)), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(1, 0), remarks.For(page));
    }

    [Fact]
    public void A_folder_with_an_open_remark_beneath_it_shows_the_summed_open_count()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/context.md", "On the context.");
        Typed(store, ".domain/orders/domain.md", "One.");
        Typed(store, ".domain/orders/domain.md", "Two.");
        Typed(store, ".domain/orders/actors.md", "Done.", resolved: true);
        var context = Folder("domain", "orders/context.md", File("domain", "orders/domain.md"), File("domain", "orders/actors.md"));
        var root = Root("domain", context);

        var remarks = DevbookMenuRemarks.Tally(Tree(root), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(3, 1), remarks.For(context));
        Assert.Equal(new DevbookRemarkTally(3, 1), remarks.For(root));
    }

    [Fact]
    public void The_first_open_remarks_are_the_first_pages_in_menu_order_past_resolved_ones()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/actors.md", "Done.", resolved: true);
        Typed(store, ".domain/orders/domain.md", "One.");
        Typed(store, ".domain/orders/domain.md", "Done.", resolved: true);
        Typed(store, ".domain/orders/features.md", "Later.");
        var actors = File("domain", "orders/actors.md");
        var domain = File("domain", "orders/domain.md");
        var folder = Folder("domain", "orders", actors, domain, File("domain", "orders/features.md"));
        var root = Root("domain", folder);

        var remarks = DevbookMenuRemarks.Tally(Tree(root), store, Alias, branch: null);

        var first = remarks.FirstOpen(root)!;
        Assert.Same(domain, first.Row);
        Assert.Equal(store.List(Alias, ".domain/orders/domain.md").Single(remark => !remark.Resolved).Id, Assert.Single(first.Remarks));
        Assert.Same(domain, remarks.FirstOpen(folder)!.Row);
        Assert.Null(remarks.FirstOpen(actors));
    }

    [Fact]
    public void A_folder_with_only_resolved_remarks_beneath_it_shows_them_resolved()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/domain.md", "Done.", resolved: true);
        var folder = Folder("domain", "orders", File("domain", "orders/domain.md"));

        var remarks = DevbookMenuRemarks.Tally(Tree(Root("domain", folder)), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(0, 1), remarks.For(folder));
    }

    [Fact]
    public void A_folder_with_nothing_beneath_it_shows_nothing()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/billing/domain.md", "Elsewhere.");
        var folder = Folder("domain", "orders", File("domain", "orders/domain.md"));

        var remarks = DevbookMenuRemarks.Tally(Tree(Root("domain", folder, File("domain", "billing/domain.md"))), store, Alias, branch: null);

        Assert.True(remarks.For(folder).IsNone);
    }

    /// <summary>A domain file read by several unit rows is one page: the rows each show
    /// its remarks, and the folder above them counts them once.</summary>
    [Fact]
    public void A_file_two_rows_open_counts_once_in_the_folder_above()
    {
        var store = new SessionDevbookAnnotationStore();
        Typed(store, ".domain/orders/domain.md", "One remark.");
        var first = File("domain", "orders/domain.md#order");
        var second = File("domain", "orders/domain.md#invoice");
        var folder = Folder("domain", "orders", first, second);

        var remarks = DevbookMenuRemarks.Tally(Tree(Root("domain", folder)), store, Alias, branch: null);

        Assert.Equal(new DevbookRemarkTally(1, 0), remarks.For(first));
        Assert.Equal(new DevbookRemarkTally(1, 0), remarks.For(second));
        Assert.Equal(new DevbookRemarkTally(1, 0), remarks.For(folder));
    }

    [Fact]
    public void A_brain_tree_is_never_marked()
    {
        var store = new SessionDevbookAnnotationStore();
        var tab = DevbookTabKeys.PersonalTabKey("work");
        Typed(store, "work/plan.md", "A note on a note.");
        var page = File(tab, "work/plan.md");

        var remarks = DevbookMenuRemarks.Tally(Tree(Root(tab, page)), store, Alias, branch: null);

        Assert.True(remarks.For(page).IsNone);
    }

    [Fact]
    public void Paths_are_tallied_by_the_spelling_they_were_asked_in_and_unmarked_ones_are_left_out()
    {
        var store = new SessionDevbookAnnotationStore(folders: new StubFolderSource(DevbookFolderSetting.Defaults()));
        Typed(store, ".arc42/05-building-block-view.md", "Open.");
        Typed(store, ".arc42/adr/0001-use-blazor.md", "Done.", resolved: true);

        var tallies = DevbookMenuRemarks.ForPaths(
            [".devbook/architecture/05-building-block-view.md", ".arc42/adr/0001-use-blazor.md", ".arc42/01-introduction.md"],
            store,
            Alias,
            branch: null);

        Assert.Equal(new DevbookRemarkTally(1, 0), tallies[".devbook/architecture/05-building-block-view.md"]);
        Assert.Equal(new DevbookRemarkTally(0, 1), tallies[".arc42/adr/0001-use-blazor.md"]);
        Assert.False(tallies.ContainsKey(".arc42/01-introduction.md"));
    }

    private static void Typed(IDevbookAnnotationStore store, string path, string body, bool resolved = false, string? branch = null)
    {
        var remark = store.Add(Alias, path, 0, "Job", branch: branch);
        store.Edit(remark.Id, body);
        if (resolved) store.SetResolved(remark.Id, true);
    }

    private static DevbookMenuTree Tree(params DevbookMenuNode[] roots) => new(roots);

    private static DevbookMenuNode Root(string areaKey, params DevbookMenuNode[] children) =>
        new(areaKey, areaKey, "." + areaKey, DevbookMenuNodeKind.Folder, areaKey, children, true);

    private static DevbookMenuNode Folder(string areaKey, string path, params DevbookMenuNode[] children) =>
        new(path.ToLowerInvariant(), path, path, DevbookMenuNodeKind.Folder, areaKey, children, true);

    private static DevbookMenuNode File(string areaKey, string path) =>
        new(path.ToLowerInvariant(), path, path, DevbookMenuNodeKind.File, areaKey, [], true);
}
