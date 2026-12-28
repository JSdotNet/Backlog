using Backlog.Infrastructure.GitHub;
using Backlog.UI.Components.Diagrams.C4;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The architecture panel now shows the selected chapter through the same file
/// view every other knowledge area uses, rather than drawing its own frame around
/// a rendering of it. So what is worth pinning is what the move was for: the way in
/// and out of editing on the file's own header, the status drawn once beside the
/// heading it belongs to rather than a second time above the file, a copy button
/// per chapter, and the fact that leaving the editor still re-reads the folder
/// without closing the surface under the caret.
/// <para>
/// The status is the one that used to be drawn twice. The file's own status is in
/// the file view's header now, beside the name it describes, and this panel offers
/// none of its own beside it — the disagreement between the panel's select and the
/// file's own fence was the reason the move happened.
/// </para>
/// </summary>
public sealed class Arc42DevbookPanelTests : IDisposable
{
    private const string DecisionPath = ".arc42/adr/0001-decision.md";

    private const string Decision = "# ADR 0001: Test decision\n\n```meta\nstatus: draft\n```\n\nOriginal prose.\n";

    private readonly List<TemporaryDirectory> _temps = [];

    /// <summary>A decision record opens as its parts; remarks, chapter copies and the
    /// rest of the file view's Markdown body are on the raw view, one press away.
    /// The tests that use the record as an ordinary chapter take that press first.</summary>
    private static void ShowMarkdown(IRenderedComponent<Arc42DevbookPanel> component)
    {
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-decision-raw-toggle']")));
        component.Find("[data-testid='arc42-decision-raw-toggle']").Click();
    }

    /// <summary>
    /// A pull announces the folder change off the renderer's thread, and the
    /// reload it starts can find the folder gone. The chapter that last read stays
    /// on screen rather than the handler's exception ending the process. An unguarded handler
    /// crashes the test run on its thread-pool throw; the markup check confirms
    /// the last good read stays on screen.
    /// </summary>
    [Fact]
    public async Task A_folder_that_cannot_be_read_after_a_change_leaves_the_last_chapter_on_screen()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        var folders = UnreadableDevbookFolderSource.Install(harness.Context);

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));

        folders.MakeUnreadable();
        folders.NotifyContentChanged();
        await component.InvokeAsync(() => { });

        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']"));
        Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// A folder change re-reads the open chapter, and a reader can pick another
    /// one while that read is still coming off disk. The two reads then finish in
    /// either order, and the older one used to land last and win: the decision's
    /// text was drawn under the introduction's name, and Edit opened the decision's
    /// buffer on the introduction's file.
    /// </summary>
    [Fact]
    public async Task A_chapter_read_that_finishes_after_a_newer_one_is_dropped()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        var reader = new HeldChapterFileReader("0001-decision.md") { Holding = false };
        harness.Context.Services.AddSingleton<DevbookChapterFileReader>(reader);

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));

        reader.Holding = true;
        harness.Folders.NotifyContentChanged();
        await reader.Started.WaitAsync(TestContext.Current.CancellationToken);

        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, harness.RepositoryAlias)
            .Add(panel => panel.SelectedPath, ".arc42/01-introduction.md"));
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Markup, StringComparison.Ordinal));

        // The refresh that holds the older read ends in a render whichever way
        // the read is taken up, so that render is what says the stale text had
        // its chance to land.
        var renders = component.RenderCount;
        reader.Release();
        await reader.Returned.WaitAsync(TestContext.Current.CancellationToken);
        component.WaitForState(() => component.RenderCount > renders);

        Assert.Equal("Introduction", component.Find(".file-view__name").TextContent.Trim());
        Assert.Contains("Goals.", component.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Original prose.", component.Markup, StringComparison.Ordinal);

        await component.InvokeAsync(() => component.Find("[data-testid='arc42-chapter-file-edit']").Click());
        component.WaitForAssertion(() => Assert.Equal(
            "# Introduction\n\nGoals.\n",
            component.Find("[data-testid='devbook-chapter-surface'] textarea").GetAttribute("value")));
    }

    /// <summary>
    /// A dropped read can be the only one that saw the chapter change. The reader
    /// edits the decision, picks the introduction while its read is held, and a
    /// folder change re-reads the introduction before that read is back. The
    /// re-read is the one that lands, and it has to know it is opening a different
    /// file: decided against the chapter last asked for, it saw the introduction
    /// both times and left the editor open on a file nobody chose to edit.
    /// </summary>
    [Fact]
    public async Task A_reload_that_overtakes_a_dropped_read_still_leaves_the_editor()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        var reader = new HeldChapterFileReader("01-introduction.md");
        harness.Context.Services.AddSingleton<DevbookChapterFileReader>(reader);

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));
        await component.InvokeAsync(() => component.Find("[data-testid='arc42-chapter-file-edit']").Click());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-chapter-surface'] textarea")));

        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, harness.RepositoryAlias)
            .Add(panel => panel.SelectedPath, ".arc42/01-introduction.md"));
        await reader.Started.WaitAsync(TestContext.Current.CancellationToken);

        // The folder change's read of the same chapter goes straight through, so
        // it lands first, with a record of its own past the identity guard.
        reader.Holding = false;
        harness.Folders.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Markup, StringComparison.Ordinal));

        var renders = component.RenderCount;
        reader.Release();
        await reader.Returned.WaitAsync(TestContext.Current.CancellationToken);
        component.WaitForState(() => component.RenderCount > renders);

        Assert.Equal("Introduction", component.Find(".file-view__name").TextContent.Trim());
        Assert.DoesNotContain("Original prose.", component.Markup, StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']"));
    }

    [Fact]
    public async Task A_selected_chapter_opens_as_the_file_read_and_offers_a_way_in()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        var component = harness.Render(DecisionPath);

        // Read is the resting state now, the same as every other knowledge area:
        // the editing surface is not on screen until someone asks for it, and what
        // is on screen is the chapter and the button that opens it, in the file
        // view's own header. The catalog is read asynchronously, so the first
        // render is the loading line and the chapter arrives on a later one.
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
        Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_puts_the_editing_surface_in_the_file_views_own_body()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));

        component.Find("[data-testid='arc42-chapter-file-edit']").Click();

        // Inside the file view's body rather than merely somewhere on the panel.
        // The header is what keeps the identity on screen while the chapter
        // scrolls, and a body that landed beside the file view instead of in it
        // would take that away while still looking right in a screenshot.
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body'] [data-testid='devbook-chapter-surface']")));

        // The way out is where the way in was, and the Bare editing surface brings
        // no second one of its own: two Edit buttons, one under the other, is what
        // Bare exists to prevent.
        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-done']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-edit']"));
    }

    [Fact]
    public async Task The_selected_chapter_is_shown_through_the_shared_file_view()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body']")));

        component.AssertTheFileIsNamedOnce("ADR 0001: Test decision", "[data-testid='arc42-document']");

        // The kind label sits on the header beside the title and the path: arc42
        // keeps no per-file label of its own, so the header says the one thing its
        // folder does distinguish — a decision record from an ordinary chapter.
        Assert.Contains("Decision record", component.Find(".file-view__meta").TextContent, StringComparison.Ordinal);
        Assert.Empty(component.FindAll(".devbook-document__path"));
    }

    [Fact]
    public async Task The_status_the_body_shows_is_not_offered_a_second_time_beside_it()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body']")));

        // The file states a status under its own title, and the file view is
        // drawing the control for it — in its header, beside the name that status
        // describes, on the part of the pane that stays put while the chapter
        // scrolls. Two controls for one field is how the pane used to disagree
        // with itself — the panel's select and the file's fence — so this panel
        // offers none of its own, and its external select is gone.
        Assert.Single(component.FindAll(".file-view__header .devbook-record__headline"));
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-body'] .devbook-record"));
        Assert.Empty(component.FindAll("[data-testid='devbook-state-select']"));

        // And no raw fence left over: a status drawn as a code block is what the
        // reader was seeing under the panel's own select before.
        Assert.DoesNotContain("status: draft", component.Find("[data-testid='arc42-chapter-file-body']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chapter_can_be_copied_whole_or_a_chapter_at_a_time()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body']")));

        // The file's own copy is in the header with the rest of its actions; the
        // heading in the body carries its chapter's — the same two ways to copy the
        // Domain page offers, in the same places.
        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-copy']"));
        Assert.Single(component.FindAll(".md-chapter-copy"));
        Assert.Single(component.FindAll("[data-testid='markdown-chapter-copy-0']"));
    }

    [Fact]
    public async Task With_nothing_asked_for_the_panel_opens_on_a_chapter()
    {
        await using var harness = CreateHarness(withArc42Folder: true);

        // A host that holds no selection still gets a chapter. This panel used to
        // answer that state with a list of every chapter beside the open one — the
        // left column of a standalone page nobody built — and the Devbook pane,
        // its only host, never produced the state anyway. What is left is the file,
        // which is what a panel with no picker of its own owes its host.
        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-document']")));
        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body']"));
        Assert.Empty(component.FindAll("nav[aria-label='arc42 chapters']"));
    }

    [Fact]
    public async Task A_chapter_that_cannot_be_placed_offers_no_way_in()
    {
        // Nothing to place it against: without an .arc42 folder the panel has no
        // chapter to resolve, so it must not put an editing surface on screen for
        // the reader to type into.
        await using var harness = CreateHarness(withArc42Folder: false);

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Contains("No architecture folder here yet", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-edit']"));
    }

    [Fact]
    public async Task A_chapter_under_a_remapped_indexed_folder_still_offers_a_way_in()
    {
        // The folder is pointed at docs/arch and carries the index the generator
        // writes, whose entries are spelled from the repository down — so the
        // panel lists docs/arch/... rather than .arc42/..., and the chapter behind
        // that name has to stay editable. A folder somebody moved in settings is a
        // supported configuration, and the read-only fallback is for a selection
        // that names no file, not for one this panel just listed.
        await using var harness = CreateHarness(withArc42Folder: true, configuredPath: "docs/arch");

        var component = harness.Render("docs/arch/adr/0001-decision.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));
        Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chapter_under_a_remapped_unindexed_folder_still_offers_a_way_in()
    {
        // The other spelling of the same folder. With no index to read, the reader
        // walks the top of the folder itself and names what it finds relative to
        // the folder — so the panel lists 01-introduction.md under docs/arch, and
        // that chapter has to be as editable as the indexed one beside it.
        await using var harness = CreateHarness(withArc42Folder: true, configuredPath: "docs/arch", withIndex: false);

        var component = harness.Render("docs/arch/01-introduction.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));
        Assert.Contains("Goals.", component.Markup, StringComparison.Ordinal);
    }

    // ---- an arc42 folder pointed somewhere other than .arc42 or .devbook/arc42 ----
    //
    // The catalog spells its documents from the repository down, so a folder pointed
    // at defaults/arc42 lists defaults/arc42/adr/0001-….md. Every one of these was
    // dead before: a press went nowhere because the path named no section, the ADRs
    // read as numbered chapters, and the Decisions fold counted nothing. These press
    // the navigation itself rather than set SelectedPath, because setting it never
    // took the path that failed.

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task Pressing_a_chapter_line_in_an_overridden_folder_opens_that_chapter(string configuredPath)
    {
        await using var harness = CreateOverriddenHarness(configuredPath);
        var component = harness.Render(null);
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));

        await SurfaceChapter(component, "Constraints").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains("The limits.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal);
            Assert.Equal("page", SurfaceChapter(component, "Constraints").GetAttribute("aria-current"));
        });
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task An_overridden_folder_lists_its_records_under_their_folds_and_not_among_the_chapters(string configuredPath)
    {
        await using var harness = CreateOverriddenHarness(configuredPath);
        var component = harness.Render(null);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("09 Decisions, 1", component.Find("[data-testid='arc42-surface-decisions']").GetAttribute("aria-label"));
            Assert.Equal("11 Technical debt, 1", component.Find("[data-testid='arc42-surface-debt']").GetAttribute("aria-label"));

            // The two numbered chapters and the building block; no record, no index.
            var chapters = component.FindAll("[data-testid='arc42-surface-chapter']").Select(line => line.TextContent).ToList();
            Assert.Equal(3, chapters.Count);
            Assert.Contains(chapters, line => line.Contains("Api", StringComparison.Ordinal));
            Assert.DoesNotContain(chapters, line => line.Contains("Test decision", StringComparison.Ordinal));
            Assert.DoesNotContain(chapters, line => line.Contains("Debt", StringComparison.Ordinal));
        });
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task Pressing_a_decision_record_in_an_overridden_folder_opens_it_and_asks_the_host_by_the_folder_relative_path(string configuredPath)
    {
        await using var harness = CreateOverriddenHarness(configuredPath);
        var asked = new List<DevbookChapterLink>();
        var component = harness.Render(null, asked);
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));

        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-decision-log'] [data-testid='arc42-surface-record']")));
        await component.Find("[data-testid='arc42-surface-decision-log'] [data-testid='arc42-surface-record']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Original prose.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal);
            Assert.Equal("page", component.Find("[data-testid='arc42-surface-decision-log'] [data-testid='arc42-surface-record']").GetAttribute("aria-current"));
        });

        var link = Assert.Single(asked);
        Assert.Equal("arc42", link.AreaKey);
        Assert.Equal("adr/0001-decision.md", link.RelativePath);
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task Choosing_a_find_hit_for_a_record_in_an_overridden_folder_opens_it(string configuredPath)
    {
        await using var harness = CreateOverriddenHarness(configuredPath);
        var component = harness.Render(null);
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));

        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").InputAsync(new ChangeEventArgs { Value = "Test decision" }));
        await component.InvokeAsync(() => component.FindAll("[role='option']").Single().ClickAsync(new()));

        component.WaitForAssertion(() =>
            Assert.Contains("Original prose.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task A_relative_link_in_a_chapter_of_an_overridden_folder_opens_its_target(string configuredPath)
    {
        await using var harness = CreateOverriddenHarness(configuredPath);
        var component = harness.Render($"{configuredPath}/adr/README.md");
        component.WaitForAssertion(() => Assert.Contains("The decision log:", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));

        await component.Find("[data-testid='arc42-chapter-file'] .devbook-ref--action").ClickAsync(new());

        component.WaitForAssertion(() =>
            Assert.Contains("Original prose.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>An arc42 folder at <paramref name="configuredPath"/>, unindexed, with
    /// two numbered chapters, a decision record and the index beside it, a building
    /// block and a debt record.</summary>
    private Harness CreateOverriddenHarness(string configuredPath)
    {
        var harness = CreateHarness(withArc42Folder: true, configuredPath: configuredPath, withIndex: false);
        var folder = Path.Combine(harness.Root, configuredPath.Replace('/', Path.DirectorySeparatorChar));

        void Write(string relative, string text)
        {
            var file = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        Write("02-constraints.md", "# Constraints\n\nThe limits.\n");
        Write("adr/README.md", "# Decisions\n\nThe decision log: [ADR 0001](0001-decision.md).\n");
        Write("building-blocks/api.md", "# Api\n\nThe API building block.\n");
        Write("tdr/0001-debt.md", "# TDR 0001: Debt\n\nThe debt.\n");

        return harness;
    }

    /// <summary>The surface's navigation marks a record's remarks, read from the store
    /// the panel keeps them in, and follows the store as a remark is resolved — on the
    /// fold that stands in for a missing 09 here, which says them in its name.</summary>
    [Fact]
    public async Task The_navigation_marks_a_records_remarks_and_follows_the_store()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var remark = store.Add(harness.RepositoryAlias, DecisionPath, 0, "Job");
        store.Edit(remark.Id, "Which alternative did we reject?");

        var component = harness.Render(null);

        component.WaitForAssertion(() => Assert.EndsWith(
            ", 1 open remark",
            component.Find("[data-testid='arc42-surface-decisions']").GetAttribute("aria-label"),
            StringComparison.Ordinal));

        store.SetResolved(remark.Id, true);

        component.WaitForAssertion(() => Assert.EndsWith(
            ", remarks resolved",
            component.Find("[data-testid='arc42-surface-decisions']").GetAttribute("aria-label"),
            StringComparison.Ordinal));
    }

    private static AngleSharp.Dom.IElement SurfaceChapter(IRenderedComponent<Arc42DevbookPanel> component, string title) =>
        component.FindAll("[data-testid='arc42-surface-chapter']").Single(line => line.TextContent.Contains(title, StringComparison.Ordinal));

    [Fact]
    public async Task A_decision_record_in_an_unindexed_folder_is_the_chapter_that_opens()
    {
        // The menu walks the folder all the way down, so it lists adr/ whether or
        // not anything has indexed the repository. The panel has to be able to
        // open what the menu offered: a reader who clicks a decision record on a
        // machine that has never built the index is not looking at a different
        // repository from one who has.
        //
        // The failure this pins is quiet rather than loud. A selection the catalog
        // cannot match leaves the previous chapter on screen, so the tree row goes
        // active and the prose beside it does not change — which reads as nothing
        // having happened rather than as something having gone wrong.
        await using var harness = CreateHarness(withArc42Folder: true, withIndex: false);

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Goals.", component.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// The building block view sets the folder's sync direction on its own block,
    /// which states nothing until then — so its header draws the headline anyway,
    /// and a pick states it in the direction map, never in the file. Any other
    /// arc42 chapter takes no direction and draws no control.
    /// </summary>
    [Fact]
    public async Task The_building_block_view_offers_the_folders_sync_direction_even_with_an_empty_block()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withIndex: false, withSubjects: true);
        var viewPath = Path.Combine(harness.Root, ".arc42", "05-building-block-view.md");
        File.WriteAllText(viewPath, "# Building Block View\n\n```meta\n```\n\nThe blocks.\n");
        var before = File.ReadAllBytes(viewPath);

        var component = harness.Render(".arc42/05-building-block-view.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".file-view__header .sync-select__value")));

        // Left on the picker states pull.
        component.Find(".file-view__header .sync-select__value").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });

        IDevbookSyncDirectionStore directions = harness.Subjects!;
        component.WaitForAssertion(
            () => Assert.Equal("pull", directions.Get(harness.RepositoryAlias, "architecture/05-building-block-view.md")),
            TimeSpan.FromSeconds(5));
        Assert.Equal(before, File.ReadAllBytes(viewPath));

        var introduction = harness.Render(".arc42/01-introduction.md");
        introduction.WaitForAssertion(() => Assert.Contains("Goals.", introduction.Markup, StringComparison.Ordinal));
        Assert.Empty(introduction.FindAll("[data-testid='devbook-sync']"));
    }

    /// <summary>
    /// The record's authored status still reads — it is part of what the file
    /// says until the devbook migration strips it — but as the badge, with no
    /// select to write it: under devbook's branch-true decision a record's state is
    /// the tool's, kept in the subject store, and the status writer that put it in
    /// the file is retired.
    /// </summary>
    [Fact]
    public async Task The_authored_status_reads_as_a_badge_and_nothing_writes_it()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Contains("draft", component.Find(".file-view__header .devbook-record__headline").TextContent, StringComparison.Ordinal));
        Assert.Empty(component.FindAll(".file-view__header .status-editor__select"));
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-body'] .status-editor__select"));
    }

    /// <summary>
    /// A decision record's state is the store's most recently set one for that
    /// path, whichever pull request it was decided in, drawn beside the status — by
    /// "You" when this host set it — and not offered: its key needs the pull
    /// request, which the panel does not know, so it is set over MCP.
    /// </summary>
    [Fact]
    public async Task A_decision_records_state_is_drawn_read_only_from_the_store()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withSubjects: true);
        harness.Subjects!.Apply(Stamped(harness.RepositoryAlias, DevbookSubject.Decision(DecisionPath, 11), "proposed", DevbookLocalAuthor.Name, new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero)));
        harness.Subjects.Apply(Stamped(harness.RepositoryAlias, DevbookSubject.Decision(DecisionPath, 12), "decided", DevbookLocalAuthor.Name, new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero)));

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Equal(
            "decided",
            component.Find(".file-view__header [data-testid='devbook-subject-state']").TextContent.Trim()));
        Assert.Equal(
            "decision state set by You on 2026-10-30",
            component.Find(".file-view__header [data-testid='devbook-state-subject']").TextContent.Trim());
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    /// <summary>A state set on another device — replication applying it, or a
    /// tool call over MCP — redraws the open record, by its author's name.</summary>
    [Fact]
    public async Task A_state_that_arrives_while_the_record_is_open_is_drawn()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withSubjects: true);
        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-state-subject']"));

        await component.InvokeAsync(() => harness.Subjects!.Apply(Stamped(
            harness.RepositoryAlias, DevbookSubject.Decision(DecisionPath, 7), "declined", "ana-laptop", new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero))));

        component.WaitForAssertion(() => Assert.Equal(
            "declined",
            component.Find("[data-testid='devbook-subject-state']").TextContent.Trim()));
        Assert.Equal(
            "decision state set by ana-laptop on 2026-10-30",
            component.Find("[data-testid='devbook-state-subject']").TextContent.Trim());
    }

    /// <summary>With the status display switched off (<c>devbook-status</c>),
    /// a record's state goes with the status: nothing is drawn, and no select is
    /// offered.</summary>
    [Fact]
    public async Task With_the_status_display_off_no_record_state_is_drawn()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withSubjects: true, statusShown: false);
        harness.Subjects!.Apply(Stamped(harness.RepositoryAlias, DevbookSubject.Decision(DecisionPath, 12), "decided", DevbookLocalAuthor.Name, new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero)));

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-state-subject']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    /// <summary>A state document as replication hands it over, stamps and
    /// all.</summary>
    private static DevbookSubjectState Stamped(string alias, DevbookSubject subject, string state, string by, DateTimeOffset at) =>
        new(DevbookSubject.IdFor(alias, subject), alias, subject, state, by, at, null, null, at);

    [Fact]
    public async Task A_debounced_save_leaves_the_editor_open_where_it_was()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        var chapterPath = Path.Combine(harness.Root, ".arc42", "adr", "0001-decision.md");
        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));

        component.Find("[data-testid='arc42-chapter-file-edit']").Click();

        // Waited for rather than found: the panel is still settling its first load
        // when the way in appears, and the render that puts the textarea there is
        // not always the one the click returned from.
        component.WaitForElement("textarea").Input("# ADR 0001: Test decision\n\n```meta\nstatus: draft\n```\n\nTyped and left alone.\n");

        // No gesture at all: the debounce saves, and the panel re-reads the catalog
        // so the chapter list follows the file. Re-reading is not closing — the
        // caret is still in a textarea afterwards, and the way out is still the
        // file view's Done. This is the flush the same-file reload guard protects: a
        // same-path reload must not reset the file view's editing mode under a
        // reader mid-sentence.
        //
        // The save indicator is deliberately not asserted here. The Bare surface
        // hands editing to the file view, so its own edit flag stays down, and the
        // panel's re-read then adopts the freshly saved text and returns the
        // indicator to rest — the same as every other area's Bare surface does. What
        // must survive the reload is the open editor, not the word that was on the
        // indicator for the moment before it settled.
        component.WaitForAssertion(
            () => Assert.Contains("Typed and left alone.", File.ReadAllText(chapterPath), StringComparison.Ordinal),
            TimeSpan.FromSeconds(5));

        component.WaitForAssertion(
            () => Assert.NotEmpty(component.FindAll("textarea")),
            TimeSpan.FromSeconds(5));
        Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-done']"));
    }

    [Fact]
    public async Task A_chapter_that_stops_being_readable_under_an_open_editor_falls_back_to_the_read_view()
    {
        // The hole this pins: editing mode is the file view's now, and it is held on
        // _editing alone until the markup ties it to the same readable-chapter test
        // CanEdit uses. A same-path reload can leave _editing set with the chapter
        // read come back empty — the file locked, gone, or newly unreadable between
        // the catalog read and the chapter read — and an edit mode that outlives the
        // chapter would win over the read-only fallback, blanking the reader's text
        // into a textarea with no chapter behind it and no way out, because the Done
        // button goes with CanEdit. The fallback is exactly what that state is for,
        // so it is what must render.
        await using var harness = CreateHarness(withArc42Folder: true);
        var gitHub = harness.Context.Services.GetRequiredService<GitHubSettingsStore>();

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));

        // A readable chapter, opened: the editing surface is on screen, which is the
        // state the reload has to find the editor in for the hole to be reachable.
        component.Find("[data-testid='arc42-chapter-file-edit']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-body'] [data-testid='devbook-chapter-surface']")));

        // The file goes unreadable on the chapter read of the very next reload, after
        // the catalog has already listed it — so the panel keeps a document to render
        // read-only while the chapter itself comes back None. Re-setting the same
        // repositories is the folder-changed signal the panel reloads on, the same
        // path it takes for a folder that moved underneath it.
        harness.Folders.BreakChapterOnNextReload();
        await component.InvokeAsync(() => gitHub.SetRepositories(gitHub.Current.Repositories));

        // The read-only fallback is what the catalog parsed, drawn through the shared
        // markdown view, and not a blank editor: the surface is gone, and the prose
        // the reader could no longer edit is at least still on the screen.
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-body'] [data-testid='devbook-chapter-surface']"));
            Assert.Contains(
                "Original prose.",
                component.Find("[data-testid='arc42-chapter-file-body'] .devbook-p").TextContent,
                StringComparison.Ordinal);
        });

        // And no way in offered on an unreadable chapter, which is the CanEdit half
        // the mode is now tied to: no Done stranded on a surface that is not there,
        // and no Edit onto a file the first keystroke would fail to save.
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-done']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-edit']"));
    }

    /// <summary>
    /// A remark on an arc42 chapter names the chapter the way every other device
    /// names it, whatever folder this machine has arc42 pointed at.
    /// <para>
    /// This is the panel-level statement of the key rule: the reader writes a
    /// remark while the folder is configured at <c>docs/arch</c>, and the remark
    /// is filed under <c>.arc42/adr/0001-decision.md</c> — the conventional
    /// spelling — because that is the only name a second device, which may have
    /// the folder somewhere else again, can look it up by.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_remark_is_filed_under_the_conventional_folder_when_arc42_is_configured_elsewhere()
    {
        await using var harness = CreateHarness(withArc42Folder: true, configuredPath: "docs/arch", withAnnotations: true);
        var store = harness.Annotations!;

        var component = harness.Render("docs/arch/adr/0001-decision.md");
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid^='markdown-comment-']")));

        await component.Find("[data-testid='markdown-comment-0']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".md-comment__edit textarea")));
        component.Find(".md-comment__edit textarea").Input("Which alternative did we reject?");
        await component.KeyDownAsync(".md-comment__edit textarea", "Enter");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".md-block-row[data-block='0'] .md-comment__body")));

        var stored = Assert.Single(store.List(harness.RepositoryAlias, DecisionPath));
        Assert.Equal("Which alternative did we reject?", stored.Body);
        Assert.Equal(DecisionPath, stored.ChapterPath);
    }

    /// <summary>
    /// The other half of the same rule, in the ordinary layout: a remark written
    /// against the conventional folder is still there under that name. Pinned
    /// beside the relocated case so that canonicalizing cannot be mistaken for
    /// rewriting every arc42 remark into some third spelling.
    /// </summary>
    [Fact]
    public async Task A_remark_in_the_conventional_layout_keeps_its_chapter_path()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid^='markdown-comment-']")));

        await component.Find("[data-testid='markdown-comment-0']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".md-comment__edit textarea")));
        component.Find(".md-comment__edit textarea").Input("Same chapter, ordinary folder.");
        await component.KeyDownAsync(".md-comment__edit textarea", "Enter");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".md-block-row[data-block='0'] .md-comment__body")));

        var stored = Assert.Single(store.List(harness.RepositoryAlias, DecisionPath));
        Assert.Equal(DecisionPath, stored.ChapterPath);
    }

    // --- An archived repository (local ADR 0102 §2) ---------------------------

    /// <summary>
    /// "A clone of an archived repository": the chapter reads, and no edit,
    /// status or remark control is offered. The remark is refused on the
    /// repository being archived, not on the folder being read-only, so a branch
    /// snapshot keeps the remarks it has always had.
    /// </summary>
    [Fact]
    public async Task An_archived_repositorys_chapter_reads_with_no_edit_and_no_remark()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, archived: true);

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='arc42-chapter-file-edit']"));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-']"));
    }

    /// <summary>
    /// A remark kept from before the archive stays readable and nothing more: no
    /// resolve, edit or delete control, since each writes to the replicated store
    /// (local ADR 0102 §2, "with every edit refused"). A draft nobody typed into
    /// is not shown at all — it was never said, and the view would open it in an
    /// editor.
    /// </summary>
    [Fact]
    public async Task An_archived_repositorys_kept_remark_reads_with_no_resolve_edit_or_delete()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, archived: true);
        var store = harness.Annotations!;
        var kept = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        store.Edit(kept.Id, "Kept from before the archive.");
        store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);

        component.WaitForAssertion(() => Assert.Contains("Kept from before the archive.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-resolve-']"));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-edit-']"));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-delete-']"));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-reply-start-']"));
        Assert.Empty(component.FindAll(".md-comment__edit"));
        Assert.Single(component.FindAll("[data-testid^='markdown-comment-body-']"));
    }

    /// <summary>An archived repository's resolved remarks are counted and stay:
    /// removing them writes to the replicated store, so no Remove resolved is
    /// offered.</summary>
    [Fact]
    public async Task An_archived_repositorys_resolved_remarks_offer_no_remove_resolved()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, archived: true);
        var store = harness.Annotations!;
        var kept = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        store.Edit(kept.Id, "Resolved before the archive.");
        store.SetResolved(kept.Id, true);

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);

        component.WaitForAssertion(() => Assert.Equal("1 remark · 1 resolved", component.Find("[data-testid='markdown-remarks-count']").TextContent));
        Assert.Empty(component.FindAll("[data-testid='markdown-remove-resolved']"));
    }

    // --- A remark's thread and Remove resolved ---------------------------------

    /// <summary>
    /// A remark whose body holds folded replies shows the note in its card and the
    /// replies as a thread; editing the note re-folds the replies under the new
    /// text, so the edit never drops them.
    /// </summary>
    [Fact]
    public async Task Editing_a_threaded_remark_keeps_its_replies()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var remark = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        var stored = DevbookNoteReplies.Fold(
            DevbookNoteReplies.Fold("Which alternative did we reject?", "claude/handle-remarks", "2026-12-05T09:15:00Z", "The queue.\nSee §3."),
            "someone", "2026-12-06", "Thanks.");
        store.Edit(remark.Id, stored);

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("ol[aria-label='Replies'] > li").Count));
        Assert.Equal("Which alternative did we reject?", component.Find(".md-comment__body").TextContent);

        component.Find($"[data-testid='markdown-comment-edit-{remark.Id:D}']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".md-comment__edit textarea")));
        component.Find(".md-comment__edit textarea").Input("Which alternatives did we reject?");
        await component.KeyDownAsync(".md-comment__edit textarea", "Enter");

        component.WaitForAssertion(() => Assert.Equal(
            "Which alternatives did we reject?",
            DevbookNoteReplies.Split(store.Find(remark.Id)!.Body).Body));
        Assert.Equal(DevbookNoteReplies.Split(stored).Replies, DevbookNoteReplies.Split(store.Find(remark.Id)!.Body).Replies);
    }

    /// <summary>
    /// A reply posted under an agent's reply on a resolved remark is stored as the
    /// person's, shows as the thread's last reply by "You", and leaves the note and
    /// its resolved state as they were.
    /// </summary>
    [Fact]
    public async Task A_reply_shows_as_the_last_reply_by_you_and_the_remark_stays_resolved()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var remark = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        store.Edit(remark.Id, DevbookNoteReplies.Fold("Which alternative did we reject?", DevbookLocalAuthor.AgentViaMcp, "2026-12-05T09:15:00Z", "The queue."));
        store.SetResolved(remark.Id, resolved: true);

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("ol[aria-label='Replies'] > li")));

        component.Find($"[data-testid='markdown-comment-reply-start-{remark.Id:D}']").Click();
        var box = $"[data-testid='markdown-comment-reply-editor-{remark.Id:D}']";
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(box)));
        component.Find(box).Input("Agreed, the queue.");
        await component.Find(box).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll("ol[aria-label='Replies'] > li").Count));
        var last = component.FindAll("ol[aria-label='Replies'] > li")[^1];
        Assert.Equal("You", last.QuerySelector(".md-comment__author")!.TextContent);
        Assert.Equal("Agreed, the queue.", last.QuerySelector(".md-comment__reply-body")!.TextContent);

        var after = store.Find(remark.Id)!;
        Assert.True(after.Resolved);
        Assert.Equal("Which alternative did we reject?", DevbookNoteReplies.Split(after.Body).Body);
        Assert.Equal(DevbookLocalAuthor.Name, DevbookNoteReplies.Split(after.Body).Replies[^1].By);
    }

    /// <summary>The decision record's parts view takes a reply as the raw view does.</summary>
    [Fact]
    public async Task A_reply_from_a_decision_records_parts_is_stored_under_its_remark()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var remark = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        store.Edit(remark.Id, "Is this still true?");

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));

        component.Find($"[data-testid='markdown-comment-reply-start-{remark.Id:D}']").Click();
        var box = $"[data-testid='markdown-comment-reply-editor-{remark.Id:D}']";
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(box)));
        component.Find(box).Input("It is.");
        await component.Find(box).KeyDownAsync(new KeyboardEventArgs { Key = "Tab" });

        component.WaitForAssertion(() => Assert.Equal(
            "It is.",
            Assert.Single(DevbookNoteReplies.Split(store.Find(remark.Id)!.Body).Replies).Body));
    }

    /// <summary>
    /// Remove resolved, confirmed, takes every resolved remark on the open chapter
    /// and nothing else: an open remark and another chapter's resolved one stay,
    /// and each removed remark is a tombstone.
    /// </summary>
    [Fact]
    public async Task Remove_resolved_removes_only_the_open_chapters_resolved_remarks()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var resolved = Said(store, harness.RepositoryAlias, DecisionPath, "Settled.", resolved: true);
        var open = Said(store, harness.RepositoryAlias, DecisionPath, "Still open.", resolved: false);
        var elsewhere = Said(store, harness.RepositoryAlias, ".devbook/arc42/01-introduction.md", "Other chapter.", resolved: true);

        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.Equal("2 remarks · 1 resolved", component.Find("[data-testid='markdown-remarks-count']").TextContent));

        component.Find("[data-testid='markdown-remove-resolved']").Click();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-remove-resolved-confirm']")));
        component.Find("[data-testid='markdown-remove-resolved-confirm']").Click();

        component.WaitForAssertion(() => Assert.Equal("1 remark · 0 resolved", component.Find("[data-testid='markdown-remarks-count']").TextContent));
        Assert.NotNull(store.Find(resolved.Id)?.DeletedAt);
        Assert.Null(store.Find(open.Id)?.DeletedAt);
        Assert.Null(store.Find(elsewhere.Id)?.DeletedAt);
    }

    private static DevbookAnnotation Said(SessionDevbookAnnotationStore store, string alias, string path, string body, bool resolved)
    {
        var remark = store.Add(alias, path, 0, "someone");
        store.Edit(remark.Id, body);
        if (resolved) store.SetResolved(remark.Id, true);
        return remark;
    }

    /// <summary>"Unarchived again": the same clone is editable again, and takes
    /// remarks again, with nothing re-entered.</summary>
    [Fact]
    public async Task Unarchiving_gives_the_chapter_its_edit_and_its_remarks_back()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, archived: true);
        var component = harness.Render(DecisionPath);
        ShowMarkdown(component);
        component.WaitForAssertion(() => Assert.Contains("Original prose.", component.Markup, StringComparison.Ordinal));

        await component.InvokeAsync(() => Assert.IsType<Ok>(harness.GitHub.SetRepositoryArchived(harness.RepositoryAlias, archived: false).Value));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-file-edit']")));
        Assert.NotEmpty(component.FindAll("[data-testid^='markdown-comment-']"));
    }

    // ---- a decision record read as its parts --------------------------------------

    private const string BackupDecision = "0010-backup-is-the-database-committed-to-a-repository.md";
    private const string BackupDebt = "0027-the-backups-sha-lookup-sends-the-default-media-type.md";

    /// <summary>The model harness with ADR 0010 and the debt record it links, copied
    /// from <c>tests/Fixtures/decision-records</c>.</summary>
    private ModelHarness CreateDecisionHarness()
    {
        var harness = CreateModelHarness();
        foreach (var (folder, name) in new[] { ("adr", BackupDecision), ("tdr", BackupDebt) })
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "decision-records", name),
                Path.Combine(harness.Folder, folder, name));
        }

        return harness;
    }

    [Fact]
    public async Task A_decision_record_opens_as_its_parts()
    {
        await using var harness = CreateDecisionHarness();

        var component = harness.Render($".arc42/adr/{BackupDecision}");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));

        Assert.StartsWith("A backup is one consistent copy of", component.Find("[data-testid='decision-record-headline']").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Single(component.FindAll("[data-testid='decision-record-proposed']"));
        Assert.StartsWith("The candidate choice: the copy also leaves out", component.Find("[data-testid='decision-record-proposed-candidate']").TextContent.Trim(), StringComparison.Ordinal);

        var history = component.FindAll("[data-testid='decision-record-history-row']");
        Assert.Equal(3, history.Count);
        Assert.Contains("2026-12-10", history[0].TextContent, StringComparison.Ordinal);
        Assert.Contains("2026-09-16", history[2].TextContent, StringComparison.Ordinal);

        // Each Why constraint's words sit in one element inside its checkbox, so the
        // label's flex row holds the constraint whole rather than a column per run.
        var why = component.FindAll("[data-testid='decision-record-why-item']");
        Assert.NotEmpty(why);
        Assert.All(why, item => Assert.Single(item.QuerySelectorAll("[data-testid='decision-record-why-text']")));
        Assert.StartsWith("The Storage tab has carried", why[0].QuerySelector("[data-testid='decision-record-why-text']")!.TextContent.Trim(), StringComparison.Ordinal);

        // Rejected is there, folded away.
        Assert.Equal("false", component.Find("[data-testid='decision-record-rejected']").GetAttribute("aria-expanded"));

        // The Consequence that links TDR 0027 carries its severity and its rung.
        var debt = component.Find("[data-testid='decision-record-debt']");
        Assert.EndsWith($"tdr/{BackupDebt}", debt.GetAttribute("data-path"), StringComparison.Ordinal);
        Assert.Equal("High", debt.QuerySelector("[data-testid='decision-record-debt-severity']")!.TextContent);
        Assert.Equal("Identified", debt.QuerySelector("[data-testid='decision-record-debt-rung']")!.TextContent);
    }

    private const string HistoryRows = "[data-testid='decision-record-history-row']";

    private const string RecordWithItsOwnHistory =
        "# ADR 0001: Test decision\n\nOriginal prose.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-01-01 | The record's own row. | It was here. |\n";

    private static void WriteHistory(Harness harness, string folder, params string[] rows)
    {
        var path = Path.Combine(harness.Root, folder.Replace('/', Path.DirectorySeparatorChar), "adr", "history", "0001-decision.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "# ADR 0001: Test decision History\n\n| Date | Change | Why |\n| --- | --- | --- |\n" + string.Concat(rows.Select(row => row + "\n")));
    }

    /// <summary>requirements.md#requirement-a-decision-record-opens-as-its-parts, for a folder
    /// in each layout and one Settings points elsewhere.</summary>
    [Theory]
    [InlineData(".arc42")]
    [InlineData(".devbook/arc42")]
    [InlineData("docs/arch")]
    public async Task A_record_with_a_history_file(string folder)
    {
        // Given: a decision record with its own History section and a history file.
        await using var harness = CreateHarness(withArc42Folder: true, configuredPath: folder, withIndex: false, decision: RecordWithItsOwnHistory);
        WriteHistory(harness, folder, "| 2026-12-20 | The file's newest row. | A. |", "| 2026-09-01 | The file's first row. | B. |");

        // When
        var component = harness.Render($"{folder}/adr/0001-decision.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));

        // Then: the file's rows, newest first, and not the section's.
        Assert.Equal(
            ["The file's newest row.", "The file's first row."],
            component.FindAll($"{HistoryRows} .arc42-decision__change").Select(row => row.TextContent.Trim()));
    }

    /// <summary>requirements.md#requirement-a-decision-record-opens-as-its-parts.</summary>
    [Fact]
    public async Task A_record_without_a_history_file()
    {
        await using var harness = CreateHarness(withArc42Folder: true, decision: RecordWithItsOwnHistory);

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() => Assert.Equal(
            "The record's own row.",
            Assert.Single(component.FindAll($"{HistoryRows} .arc42-decision__change")).TextContent.Trim()));
    }

    /// <summary>requirements.md#requirement-a-decision-record-opens-as-its-parts. The file sits a
    /// folder deeper than its record, so the same target is spelled one <c>../</c> longer.</summary>
    [Theory]
    [InlineData(".arc42")]
    [InlineData("docs/arch")]
    public async Task A_link_in_a_history_file_s_row(string folder)
    {
        await using var harness = CreateHarness(withArc42Folder: true, configuredPath: folder, withIndex: false);
        WriteHistory(harness, folder, "| 2026-12-20 | See [the introduction](../../01-introduction.md). | A. |");
        var asked = new List<DevbookChapterLink>();
        var component = harness.Render($"{folder}/adr/0001-decision.md", asked);
        component.WaitForAssertion(() => Assert.Single(component.FindAll($"{HistoryRows} .devbook-ref--action")));

        await component.Find($"{HistoryRows} .devbook-ref--action").ClickAsync(new());

        Assert.Equal(".arc42/01-introduction.md", Assert.Single(asked).Path);
        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Find("[data-testid='arc42-chapter-file']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>requirements.md#requirement-a-remark-starts-from-any-passage-a-records-parts-draw:
    /// a remark is anchored to a block of the open file, and these rows are in another.</summary>
    [Fact]
    public async Task A_row_from_a_history_file()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: RecordWithItsOwnHistory);
        WriteHistory(harness, ".arc42", "| 2026-12-20 | The file's row. | A. |");

        var component = await OpenRecordAsync(harness);

        Assert.Single(component.FindAll(HistoryRows));
        Assert.NotEmpty(component.FindAll(RemarkButtons));
        Assert.DoesNotContain("Comment on History", component.FindAll(RemarkButtons).Select(button => button.GetAttribute("aria-label")));
    }

    [Fact]
    public async Task A_changed_history_file_redraws_the_open_record()
    {
        await using var harness = CreateHarness(withArc42Folder: true);
        WriteHistory(harness, ".arc42", "| 2026-09-01 | One. | A. |");
        var component = await OpenRecordAsync(harness);
        Assert.Single(component.FindAll(HistoryRows));

        WriteHistory(harness, ".arc42", "| 2026-12-20 | Two. | B. |", "| 2026-09-01 | One. | A. |");
        harness.Folders.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Equal(2, component.FindAll(HistoryRows).Count));
    }

    [Fact]
    public async Task The_raw_toggle_shows_the_markdown_and_holds_across_records()
    {
        await using var harness = CreateDecisionHarness();

        var component = harness.Render($".arc42/adr/{BackupDecision}");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));

        component.Find("[data-testid='arc42-decision-raw-toggle']").Click();
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='decision-record']")));
        // The file view's own Markdown: every section in file order, the Status the parts leave out among them.
        var body = component.Find("[data-testid='arc42-chapter-file-body']").TextContent;
        Assert.Contains("Accepted, and built", body, StringComparison.Ordinal);
        Assert.Contains("The candidate choice", body, StringComparison.Ordinal);

        // Another record opens raw too: the choice is the panel's, not the record's.
        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, harness.RepositoryAlias)
            .Add(panel => panel.SelectedPath, ModelDecisionPath));
        component.WaitForAssertion(() => Assert.Contains("The replica decision.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='decision-record']"));
        Assert.Single(component.FindAll("[data-testid='arc42-decision-raw-toggle']"));

        component.Find("[data-testid='arc42-decision-raw-toggle']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));
    }

    [Fact]
    public async Task A_chapter_that_is_no_decision_record_reads_as_before()
    {
        await using var harness = CreateDecisionHarness();

        var component = harness.Render(".arc42/05-building-block-view.md");
        component.WaitForAssertion(() => Assert.Contains("The static decomposition.", component.Markup, StringComparison.Ordinal));

        Assert.Empty(component.FindAll("[data-testid='decision-record']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-decision-raw-toggle']"));
        Assert.Contains("The containers.", component.Find("[data-testid='arc42-chapter-file-body']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_debt_record_reads_as_before()
    {
        await using var harness = CreateDecisionHarness();

        var component = harness.Render($".arc42/tdr/{BackupDebt}");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-debt']")));

        Assert.Empty(component.FindAll("[data-testid='decision-record']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-decision-raw-toggle']"));
    }

    [Fact]
    public async Task A_remark_on_a_decision_record_shows_in_its_parts()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var remark = store.Add(harness.RepositoryAlias, DecisionPath, 0, "someone");
        store.Edit(remark.Id, "Is this still true?");

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));

        var remarks = component.Find("[data-testid='decision-record-remarks']");
        Assert.Contains("Is this still true?", remarks.TextContent, StringComparison.Ordinal);

        // The parts view draws the remarks itself; the file view around it keeps the
        // plain body layout rather than the raw view's column of notes.
        Assert.DoesNotContain("file-view__body--notes", component.Find("[data-testid='arc42-chapter-file-body']").ClassName, StringComparison.Ordinal);
        Assert.Single(component.FindAll($"[data-testid='markdown-comment-body-{remark.Id}']"));

        // Resolving it from the parts view resolves the stored remark.
        component.Find($"[data-testid='markdown-comment-resolve-{remark.Id}']").Click();
        component.WaitForAssertion(() => Assert.True(store.Find(remark.Id)?.Resolved));
    }

    /// <summary>Two copies would share their ids, and a mark would go to the first. A remarked
    /// note shows with its thread, so the copy among the remarks is then the one.</summary>
    [Theory]
    [InlineData(typeof(MdParagraph), false)]
    [InlineData(typeof(MdFootnotes), true)]
    public async Task A_remarked_records_footnotes_are_drawn_once(Type remarked, bool amongTheRemarks)
    {
        const string footnoted = "# ADR 0001: Test decision\n\nOriginal prose.[^1]\n\n## Why\n\n- One copy.[^1]\n\n[^1]: The note.\n";
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: footnoted);
        var place = MarkdownPreview.ParseDocument(footnoted).Select((block, index) => (block, index))
            .Single(pair => pair.block.GetType() == remarked).index;
        var remark = harness.Annotations!.Add(harness.RepositoryAlias, DecisionPath, place, "someone");
        harness.Annotations.Edit(remark.Id, "Is this still true?");

        var component = harness.Render(DecisionPath);

        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='decision-record-remarks']"));
            var notes = Assert.Single(component.FindAll("[data-testid='decision-record'] .md-footnotes"));
            Assert.Equal(amongTheRemarks, notes.Closest("[data-testid='decision-record-remarks']") is not null);
        });
    }

    [Fact]
    public async Task A_remark_added_from_the_parts_view_keeps_its_passages_digest()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true);
        var store = harness.Annotations!;
        var prose = MarkdownPreview.ParseDocument(Decision).Select((block, index) => (block, index)).First(pair => pair.block is MdParagraph).index;
        var first = store.Add(harness.RepositoryAlias, DecisionPath, prose, "someone");
        store.Edit(first.Id, "Is this still true?");

        var component = harness.Render(DecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record-remarks']")));

        // The remarked prose is the first passage of the Remarks; a second remark on it
        // is stored against the file's block, with the digest the raw view would give.
        await component.Find("[data-testid='decision-record-remarks'] [data-testid='markdown-comment-0']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal(2, store.List(harness.RepositoryAlias, DecisionPath).Count));

        var added = Assert.Single(store.List(harness.RepositoryAlias, DecisionPath), remark => remark.Id != first.Id);
        Assert.Equal(prose, added.BlockIndex);
        Assert.NotNull(added.BlockHash);
        Assert.Equal(MdBlockDigest.Of(MarkdownPreview.ParseDocument(Decision), prose), added.BlockHash);
    }

    // ---- a table in a record's parts -----------------------------------------------

    private const string PartTable = "[data-testid='decision-record'] .arc42-decision__part table";

    [Fact]
    public async Task Rejected_counts_its_alternatives()
    {
        await using var harness = CreateHarness(withArc42Folder: true, decision:
            "# ADR 0001: Test decision\n\nChoice.\n\n## Rejected\n\n| Option | Reason |\n| --- | --- |\n| A | Slow. |\n| B | Costly. |\n| C | Closed. |\n");

        var component = await OpenRecordAsync(harness);

        Assert.EndsWith("Rejected (3)", component.Find("[data-testid='decision-record-rejected']").TextContent.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_in_rejected_is_drawn_as_a_table()
    {
        await using var harness = CreateHarness(withArc42Folder: true, decision:
            "# ADR 0001: Test decision\n\nChoice.\n\n## Rejected\n\n| Option | Reason |\n| --- | --- |\n| A | Slow. |\n| B | Costly. |\n");

        var component = await OpenRecordAsync(harness);

        var table = Assert.Single(component.FindAll(PartTable));
        Assert.Equal(["Option", "Reason"], table.QuerySelectorAll("th[scope='col']").Select(cell => cell.TextContent));
        Assert.Equal(["A", "Slow.", "B", "Costly."], table.QuerySelectorAll("td").Select(cell => cell.TextContent));
        Assert.DoesNotContain("|", component.Find("[data-testid='decision-record']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_in_a_part_is_drawn_in_its_place()
    {
        await using var harness = CreateHarness(withArc42Folder: true, decision:
            "# ADR 0001: Test decision\n\nChoice.\n\n## Why\n\nBefore.\n\n| Force | Weight |\n| --- | --- |\n| Offline | High |\n\nAfter.\n");

        var component = await OpenRecordAsync(harness);

        Assert.Equal(
            ["Before.", "Offline", "High", "After."],
            component.FindAll("[data-testid='decision-record-why'] :is(td, [data-testid='decision-record-why-text'])").Select(element => element.TextContent.Trim()));
        Assert.Equal(2, component.FindAll("[data-testid='decision-record-why-item']").Count);
    }

    [Theory]
    [InlineData("Why", "decision-record-why")]
    [InlineData("Consequences", "decision-record-consequences")]
    public async Task A_part_that_is_only_a_table_is_drawn(string heading, string testId)
    {
        await using var harness = CreateHarness(withArc42Folder: true, decision:
            $"# ADR 0001: Test decision\n\nChoice.\n\n## {heading}\n\n| Name | Meaning |\n| --- | --- |\n| One | First |\n");

        var component = await OpenRecordAsync(harness);

        Assert.Equal(["One", "First"], component.FindAll($"[data-testid='{testId}'] td").Select(cell => cell.TextContent));
    }

    /// <summary>The bullet links the same record, so the missing badge is the table's and not
    /// a debt record nobody found.</summary>
    [Fact]
    public async Task A_debt_link_in_a_table_has_no_badge()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withIndex: false, decision:
            "# ADR 0001: Test decision\n\nChoice.\n\n## Consequences\n\n- A bullet takes on [the debt](../tdr/0001-debt.md).\n\n| Cost | Record |\n| --- | --- |\n| Slow | [the same debt](../tdr/0001-debt.md) |\n");
        var debt = Path.Combine(harness.Root, ".arc42", "tdr", "0001-debt.md");
        Directory.CreateDirectory(Path.GetDirectoryName(debt)!);
        await File.WriteAllTextAsync(debt, "# TDR 0001: Debt\n\n```meta\nseverity: high\n```\n\nThe debt.\n", TestContext.Current.CancellationToken);

        var component = await OpenRecordAsync(harness);

        Assert.Single(component.FindAll("[data-testid='decision-record-consequences'] li [data-testid='decision-record-debt']"));
        var table = Assert.Single(component.FindAll("[data-testid='decision-record-consequences'] table"));
        Assert.Equal("the same debt", Assert.Single(table.QuerySelectorAll("td button, td a")).TextContent.Trim());
        Assert.Empty(table.QuerySelectorAll("[data-testid^='decision-record-debt']"));
    }

    // ---- a remark started from a record's parts -----------------------------------

    /// <summary>A record holding every part the view draws, with one paragraph written
    /// twice, a Why that is a paragraph, a table and a list, and a Consequences that ends on a
    /// table.</summary>
    private const string FullDecision = """
        # ADR 0001: Test decision

        ```meta
        date: 2026-12-16
        ```

        A summary above the parts.

        ## Decision

        One SQLite file holds the backlog.

        Said twice.

        Said twice.

        ### What it holds

        - Tasks.
        - Remarks.

        ## Why

        ```meta
        ```

        The reasons, shortly.

        | Force | Weight |
        | --- | --- |
        | Offline work | High |

        - The app is the only writer.
        - A backup is one file to copy.

        ## Rejected

        - **Markdown files.** Three files disagreed.

        ## Consequences

        - Hand-editing is gone.
        - A backup is one copy.

        | Cost | Who pays |
        | --- | --- |
        | A migration | The app |

        ## Proposed

        Two files, one per device.

        ## Open questions

        Who cleans up?

        ## History

        | Date | Change | Why |
        | --- | --- | --- |
        | 2026-12-16 | One SQLite file. | The app owns editing. |
        """;

    private const string RemarkButtons = "[data-testid='decision-record'] [data-testid^='remark-passage-']";

    private async Task<IRenderedComponent<Arc42DevbookPanel>> OpenRecordAsync(Harness harness)
    {
        var component = harness.Render(DecisionPath);
        await component.WaitForAssertionAsync(() => Assert.Single(component.FindAll("[data-testid='decision-record']")));
        return component;
    }

    private static int BlockSaying(string file, string text, int occurrence = 0) =>
        MarkdownPreview.ParseDocument(file)
            .Select((block, index) => (Text: MdBlockDigest.TextOf(block), index))
            .Where(pair => pair.Text.StartsWith(text, StringComparison.Ordinal))
            .ElementAt(occurrence).index;

    /// <summary>
    /// Every block a part draws has its one button, folded parts included, and nothing that
    /// is no passage of its own has one: not the title, a <c>##</c>, a <c>meta</c> fence, or
    /// the proposal's comparison, which repeats text drawn below it.
    /// </summary>
    [Fact]
    public async Task Each_block_a_record_s_parts_draw_has_one_comment_button()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var component = await OpenRecordAsync(harness);

        var expected = MarkdownPreview.ParseDocument(FullDecision)
            .Select((block, index) => (block, index))
            .Where(pair => pair.block is not MdHeading { Level: <= 2 } and not MdCode)
            .Select(pair => pair.index);
        var drawn = component.FindAll("[data-testid='decision-record'] .md-block-row")
            .Select(row => int.Parse(row.GetAttribute("data-block")!, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(expected, drawn.Order());
        Assert.Equal(expected.Count(), component.FindAll(RemarkButtons).Count);
        Assert.Contains("Comment on History", component.FindAll(RemarkButtons).Select(button => button.GetAttribute("aria-label")));
    }

    /// <summary>A record whose sections each open on the same line, as ADR 0094's do, and
    /// repeat it in a folded part.</summary>
    [Fact]
    public async Task Passages_that_open_alike_each_have_a_button_of_their_own_name()
    {
        const string open = "**[Proposed](#proposed).** No person has accepted this section.";
        var record = $"# ADR 0001: Test decision\n\n## Decision\n\nChoice.\n\n### 1. One\n\n{open}\n\n### 2. Two\n\n{open}\n\n## Why\n\n- A reason.\n\n## Open questions\n\n{open}\n";
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: record);
        var component = await OpenRecordAsync(harness);

        // The names are told apart after the render that draws the passages.
        await component.WaitForAssertionAsync(() =>
        {
            var names = component.FindAll(RemarkButtons).Select(button => button.GetAttribute("aria-label")).ToList();

            Assert.Equal(3, names.Count(name => name!.Contains("No person has", StringComparison.Ordinal)));
            Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
            Assert.Contains("Comment on \"Choice.\"", names);
        });
    }

    /// <summary>The bullets of a Why keep one numbering across its blocks, so a tick lands on
    /// the constraint it was put on.</summary>
    [Fact]
    public async Task A_tick_on_a_constraint_stays_on_it_across_the_whys_passages()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var component = await OpenRecordAsync(harness);
        Assert.Equal(3, component.FindAll("[data-testid='decision-record-why-item']").Count);

        await component.InvokeAsync(() => component.FindAll("[data-testid='decision-record-why-item'] input")[1].ChangeAsync(new() { Value = true }));

        Assert.Equal(
            ["false", "true", "false"],
            component.FindAll("[data-testid='decision-record-why-item'] input").Select(input => input.GetAttribute("aria-checked")));
    }

    [Fact]
    public async Task The_first_remark_on_a_record()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var store = harness.Annotations!;
        var component = await OpenRecordAsync(harness);
        Assert.Empty(component.FindAll("[data-testid='decision-record-remarks']"));

        var headline = BlockSaying(FullDecision, "One SQLite file holds");
        await component.InvokeAsync(() => component.Find($"[data-testid='remark-passage-{headline}']").ClickAsync(new()));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='decision-record-remarks'] .md-comment__edit textarea")));
        Assert.Contains("One SQLite file holds the backlog.", component.Find("[data-testid='decision-record-remarks']").TextContent, StringComparison.Ordinal);

        var stored = Assert.Single(store.List(harness.RepositoryAlias, DecisionPath));
        Assert.Equal(headline, stored.BlockIndex);
        Assert.NotNull(stored.BlockHash);
        Assert.Equal(MdBlockDigest.Of(MarkdownPreview.ParseDocument(FullDecision), headline), stored.BlockHash);
    }

    /// <summary>Every passage stores the index and digest the Markdown view would, the
    /// History table among them.</summary>
    [Fact]
    public async Task Each_passage_is_stored_under_its_own_place_in_the_file()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var store = harness.Annotations!;
        var file = MarkdownPreview.ParseDocument(FullDecision);
        var component = await OpenRecordAsync(harness);
        var buttons = component.FindAll(RemarkButtons).Select(button => button.GetAttribute("data-testid")!).ToList();
        Assert.NotEmpty(buttons);

        foreach (var button in buttons)
        {
            await component.InvokeAsync(() => component.Find($"[data-testid='{button}']").ClickAsync(new()));
        }

        var stored = store.List(harness.RepositoryAlias, DecisionPath);
        Assert.Equal(buttons.Order(StringComparer.Ordinal), stored.Select(remark => $"remark-passage-{remark.BlockIndex}").Order(StringComparer.Ordinal));
        Assert.All(stored, remark => Assert.Equal(MdBlockDigest.Of(file, remark.BlockIndex), remark.BlockHash));
        Assert.Contains(stored, remark => file[remark.BlockIndex] is MdTable);
    }

    [Fact]
    public async Task Words_selected_in_a_constraint()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var store = harness.Annotations!;
        var component = await OpenRecordAsync(harness);
        var constraints = BlockSaying(FullDecision, "The app is the only writer.");

        // What the script calls for the floating button and for Ctrl+Alt+M alike.
        var scope = component.FindComponent<MarkdownRemarkScope>();
        await scope.InvokeAsync(() => scope.Instance.CommentOnSelectionAsync(constraints, "the only writer"));

        component.WaitForAssertion(() => Assert.Equal("the only writer", component.Find("[data-testid='decision-record-remarks'] .md-comment__quote").TextContent));
        var stored = Assert.Single(store.List(harness.RepositoryAlias, DecisionPath));
        Assert.Equal((constraints, "the only writer"), (stored.BlockIndex, stored.Quote));
        Assert.All(component.FindAll("[data-testid='decision-record-why-item'] input"), input => Assert.Equal("false", input.GetAttribute("aria-checked")));
        Assert.Empty(component.FindAll("label .md-block__comment"));
    }

    [Fact]
    public async Task Two_passages_with_the_same_text()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: FullDecision);
        var component = await OpenRecordAsync(harness);
        var second = BlockSaying(FullDecision, "Said twice.", occurrence: 1);

        await component.InvokeAsync(() => component.Find($"[data-testid='remark-passage-{second}']").ClickAsync(new()));

        Assert.Equal(second, Assert.Single(harness.Annotations!.List(harness.RepositoryAlias, DecisionPath)).BlockIndex);
    }

    /// <summary>A lone carriage return leaves the record's passages with no known place.</summary>
    [Fact]
    public async Task A_passage_that_cannot_be_placed_in_the_file()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, decision: "# ADR 0001: Test decision\n\nOne.\r\rTwo.\n\n## Why\n\n- A reason.\n");

        var component = await OpenRecordAsync(harness);

        Assert.Contains("A reason.", component.Find("[data-testid='decision-record-why']").TextContent, StringComparison.Ordinal);
        Assert.Empty(component.FindAll(".md-block__comment"));
    }

    [Fact]
    public async Task An_archived_repository_s_record()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withAnnotations: true, archived: true, decision: FullDecision);
        var store = harness.Annotations!;
        var kept = store.Add(harness.RepositoryAlias, DecisionPath, BlockSaying(FullDecision, "One SQLite file holds"), "someone");
        store.Edit(kept.Id, "Kept from before the archive.");

        var component = await OpenRecordAsync(harness);

        Assert.Contains("Kept from before the archive.", component.Find("[data-testid='decision-record-remarks']").TextContent, StringComparison.Ordinal);
        Assert.Empty(component.FindAll(".md-block__comment"));
        Assert.Empty(component.FindAll("[data-md-select]"));
    }

    // ---- where a decision or debt record lands on the model ----------------------

    [Fact]
    public async Task A_chapter_that_is_no_record_shows_no_model_panel()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(".arc42/05-building-block-view.md");
        component.WaitForAssertion(() => Assert.Contains("The static decomposition.", component.Markup, StringComparison.Ordinal));

        Assert.Empty(component.FindAll("[data-testid='arc42-record-model']"));
    }

    /// <summary>An unnumbered file is neither chapter nor record, so it has no panel: the
    /// split folds to the document and the stylesheet hides its separator
    /// (DevbookStackLayoutTests).</summary>
    [Fact]
    public async Task A_document_with_no_panel_has_the_whole_width()
    {
        await using var harness = CreateHarness(withArc42Folder: true, withIndex: false);
        await File.WriteAllTextAsync(
            Path.Combine(harness.Root, ".arc42", "overview.md"),
            "# Overview\n\nWhere to start.\n",
            TestContext.Current.CancellationToken);

        var component = harness.Render(".arc42/overview.md");
        component.WaitForAssertion(() => Assert.Contains("Where to start.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));

        var columns = component.Find("[data-testid='arc42-document-columns']");
        Assert.Contains("c4-zoom-split--solo", columns.ClassList);
        Assert.Empty(columns.Children.Single(pane => pane.ClassList.Contains("split-pane__end")).Children);
    }

    /// <summary>
    /// The map: every container of the container view, the ones the record is about
    /// ringed as "decides", the ones its consequences name as "touches" — a component
    /// landing on the container it sits in — and the rest dimmed. What it names that is
    /// no container is said under the map rather than dropped.
    /// </summary>
    [Fact]
    public async Task A_decision_record_marks_what_it_decides_and_touches()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(ModelDecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-model']")));

        var roles = component.FindAll("[data-testid='arc42-record-tile']")
            .ToDictionary(tile => tile.GetAttribute("data-element")!, tile => tile.GetAttribute("data-role"));

        Assert.Equal("decides", roles["backlog.cloud"]);
        Assert.Equal("decides", roles["backlog.cloudDb"]);
        Assert.Equal("touches", roles["backlog.store"]);
        Assert.Equal("touches", roles["backlog.desktop"]);
        Assert.Equal("outside", roles["backlog.mobile"]);
        Assert.Contains("GitHub (touches)", component.Find("[data-testid='arc42-record-beyond']").TextContent, StringComparison.Ordinal);
        Assert.Single(component.FindAll(".arc42-devbook-layout--record"));
    }

    [Fact]
    public async Task A_records_panel_is_the_right_hand_side_of_a_split_with_a_named_separator()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(ModelDecisionPath);

        component.WaitForAssertion(() => Assert.Single(component.FindAll(".arc42-devbook-layout--record > .split-pane__end > [data-testid='arc42-record-model']")));
        Assert.Equal("Details width", component.Find("[data-testid='arc42-panel-split-handle']").GetAttribute("aria-label"));
    }

    /// <summary>
    /// The chain: an earlier History row naming ADR 0004 is the choice this record
    /// superseded, its <c>related:</c> ADRs are what it builds on, and the ADRs whose
    /// <c>related:</c> name it build on it — a proposed one drawn dashed. The other side
    /// of supersession reads back from ADR 0004.
    /// </summary>
    [Fact]
    public async Task A_decision_record_shows_its_decision_chain()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(ModelDecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-chain']")));

        Assert.Equal(["0004"], Numbers(component, "supersedes"));
        Assert.Empty(component.FindAll("[data-testid='arc42-record-superseded-by']"));
        Assert.Equal(["0003"], Numbers(component, "builds-on"));
        Assert.Equal(["0006", "0007", "0004"], Numbers(component, "built-on-by"));
        Assert.Equal(["local", "local", "guideline"], Scopes(component, "built-on-by"));

        var builtOnBy = component.FindAll("[data-testid='arc42-record-built-on-by'] [data-testid='arc42-record-chip']");
        Assert.Equal("true", builtOnBy[0].GetAttribute("data-proposed"));
        Assert.Contains("devbook-record-model__chip--proposed", builtOnBy[0].ClassName, StringComparison.Ordinal);
        Assert.Equal("false", builtOnBy[1].GetAttribute("data-proposed"));

        Assert.Equal(["0001"], Numbers(component, "debt"));

        var older = harness.Render(".arc42/adr/0004-older.md");
        older.WaitForAssertion(() => Assert.Equal(["0005"], Numbers(older, "superseded-by")));
    }

    [Fact]
    public async Task A_decision_chain_reads_supersession_from_the_history_file()
    {
        await using var harness = CreateModelHarness();
        var record = Path.Combine(harness.Folder, "adr", "0005-replica.md");
        var text = await File.ReadAllTextAsync(record, TestContext.Current.CancellationToken);
        var section = text.IndexOf("## History", StringComparison.Ordinal);
        await File.WriteAllTextAsync(record, text[..section], TestContext.Current.CancellationToken);
        var history = Path.Combine(harness.Folder, "adr", "history", "0005-replica.md");
        Directory.CreateDirectory(Path.GetDirectoryName(history)!);
        await File.WriteAllTextAsync(
            history,
            "# ADR 0005: An Azure-hosted replica carries sync History\n\n```meta\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\n" + text[(section + "## History".Length)..].TrimStart(),
            TestContext.Current.CancellationToken);

        var newer = harness.Render(ModelDecisionPath);
        newer.WaitForAssertion(() => Assert.Equal(["0004"], Numbers(newer, "supersedes")));
        Assert.Equal(["0006", "0007", "0004"], Numbers(newer, "built-on-by"));

        var older = harness.Render(".arc42/adr/0004-older.md");
        older.WaitForAssertion(() => Assert.Equal(["0005"], Numbers(older, "superseded-by")));
    }

    /// <summary>A guideline numbers from 0001 as the local records do, so local ADR
    /// 0005's History row naming ADR 0004 must not read as superseding guideline 0004.
    /// A chip in the chain is a way to that record, asked of the host.</summary>
    [Fact]
    public async Task A_guideline_sharing_a_local_number_is_superseded_by_nothing_and_a_chip_opens_its_record()
    {
        await using var harness = CreateModelHarness();
        var asked = new List<DevbookChapterLink>();

        var guideline = harness.Render(".arc42/adr/guidelines/0004-guide.md", asked);
        guideline.WaitForAssertion(() => Assert.Single(guideline.FindAll("[data-testid='arc42-record-chain']")));

        Assert.Empty(guideline.FindAll("[data-testid='arc42-record-superseded-by']"));
        Assert.Equal(["0005"], Numbers(guideline, "builds-on"));
        Assert.Equal(["local"], Scopes(guideline, "builds-on"));

        await guideline.Find("[data-testid='arc42-record-builds-on'] [data-testid='arc42-record-chip']").ClickAsync(new());

        var link = Assert.Single(asked);
        Assert.EndsWith("adr/0005-replica.md", link.Path, StringComparison.Ordinal);
    }

    /// <summary>The arc42 sections whose <c>related:</c> name the record, each a way to
    /// that section: a request to the host, which owns the selection.</summary>
    [Fact]
    public async Task A_decision_record_lists_the_chapters_that_cite_it()
    {
        await using var harness = CreateModelHarness();
        var asked = new List<DevbookChapterLink>();

        var component = harness.Render(ModelDecisionPath, asked);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-citation']")));

        var citation = component.Find("[data-testid='arc42-record-citation']");
        Assert.Contains("05", citation.TextContent, StringComparison.Ordinal);
        Assert.Contains("Building Block View › Containers", citation.TextContent, StringComparison.Ordinal);

        await citation.ClickAsync(new());

        var link = Assert.Single(asked);
        Assert.EndsWith("05-building-block-view.md", link.Path, StringComparison.Ordinal);
        Assert.Equal("containers", link.Anchor);
    }

    /// <summary>"Open in the C4 model" closes the record and opens the picture, on the
    /// container view, with the element the record decides selected.</summary>
    [Fact]
    public async Task Open_in_C4_zoom_opens_the_container_view_with_the_decided_element_selected()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(ModelDecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-open-zoom']")));

        await component.Find("[data-testid='arc42-record-open-zoom']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            var zoom = component.FindComponent<C4ZoomExplorer>().Instance;
            Assert.Equal("containers-backlog", zoom.ViewKey);
            Assert.Equal("backlog.cloud", zoom.SelectedElementId);
        });
    }

    /// <summary>
    /// Guideline ADRs number from 0001 as the local ones do, so a guideline in the
    /// chain says so, on the chip and in its accessible name, and the local ADR of the
    /// same number reads apart from it.
    /// </summary>
    [Fact]
    public async Task A_guideline_in_the_chain_is_told_apart_from_the_local_record_of_its_number()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(ModelDecisionPath);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-chain']")));

        var chips = component.FindAll("[data-testid='arc42-record-chip']");
        var guideline = chips.Single(chip => chip.GetAttribute("data-scope") == "guideline");
        Assert.Equal("Guideline ADR 0004 A guideline adopted from elsewhere", guideline.GetAttribute("aria-label"));
        Assert.Equal("guideline", guideline.QuerySelector(".devbook-record-model__scope")!.TextContent);

        var local = chips.Single(chip => chip.GetAttribute("data-scope") == "local" && chip.TextContent.Contains("0004", StringComparison.Ordinal));
        Assert.Equal("ADR 0004 An older sync choice", local.GetAttribute("aria-label"));
        Assert.Null(local.QuerySelector(".devbook-record-model__scope"));
    }

    /// <summary>
    /// A TDR's chain is the decisions it names in <c>related:</c>: the one its
    /// <c>## Origin</c> section says the debt came from as its origin, the rest as
    /// related, a guideline among them marked as one. A decision the prose names but
    /// <c>related:</c> does not is no part of it.
    /// </summary>
    [Fact]
    public async Task A_debt_record_shows_its_originating_and_related_decisions()
    {
        await using var harness = CreateModelHarness();
        var asked = new List<DevbookChapterLink>();

        var component = harness.Render(".arc42/tdr/0001-debt.md", asked);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-chain']")));

        Assert.Equal(["0005"], Numbers(component, "origin"));
        Assert.Equal(["local"], Scopes(component, "origin"));
        Assert.Equal(["0003", "0004"], Numbers(component, "related"));
        Assert.Equal(["local", "guideline"], Scopes(component, "related"));
        Assert.Empty(component.FindAll("[data-testid='arc42-record-supersedes']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-record-debt-caused']"));

        await component.Find("[data-testid='arc42-record-origin'] [data-testid='arc42-record-chip']").ClickAsync(new());

        var link = Assert.Single(asked);
        Assert.EndsWith("adr/0005-replica.md", link.Path, StringComparison.Ordinal);
    }

    /// <summary>An Origin naming a guideline ADR picks the guideline, not the local
    /// record of the same number, which the TDR also names.</summary>
    [Fact]
    public async Task A_debt_record_whose_origin_names_a_guideline_takes_the_guideline_and_not_its_local_namesake()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(".arc42/tdr/0002-guided.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-chain']")));

        Assert.Equal(["0004"], Numbers(component, "origin"));
        Assert.Equal(["guideline"], Scopes(component, "origin"));
        Assert.Equal(["0004"], Numbers(component, "related"));
        Assert.Equal(["local"], Scopes(component, "related"));
    }

    /// <summary>A TDR whose <c>related:</c> names no decision says so, even when its
    /// prose mentions one.</summary>
    [Fact]
    public async Task A_debt_record_that_names_no_decision_says_its_chain_is_empty()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(".arc42/tdr/0003-alone.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-chain']")));

        Assert.Single(component.FindAll("[data-testid='arc42-record-chain-empty']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-record-chip']"));
    }

    /// <summary>A TDR shows the same map, with its severity and where it stands on the
    /// debt ladder.</summary>
    [Fact]
    public async Task A_debt_record_shows_the_map_with_its_severity_and_lifecycle()
    {
        await using var harness = CreateModelHarness();

        var component = harness.Render(".arc42/tdr/0001-debt.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-record-model']")));

        Assert.Equal("High", component.Find("[data-testid='arc42-record-severity']").TextContent);
        Assert.Equal("Planned", component.Find("[data-testid='arc42-record-lifecycle'] [aria-current='step']").TextContent);

        var mobile = component.FindAll("[data-testid='arc42-record-tile']")
            .Single(tile => tile.GetAttribute("data-element") == "backlog.mobile");
        Assert.Equal("decides", mobile.GetAttribute("data-role"));
    }

    // ---- the model's links, for an arc42 folder pointed somewhere else ------------
    //
    // The model's store reads the chapters' c4 and c4-touches fields off disk, where
    // a folder pointed at defaults/arc42 spells its records defaults/arc42/adr/….
    // The panel classifies and links in the conventional .arc42/… spelling, so before
    // the store spelled them that way too, no record of such a folder found its
    // element: the record said it named none, the inspector listed nothing and every
    // debt record read as cross-cutting.

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task A_decision_record_in_an_overridden_folder_marks_what_it_decides_and_touches(string configuredPath)
    {
        await using var harness = CreateModelHarness(configuredPath);

        var component = harness.Render($"{configuredPath}/adr/0005-replica.md");
        component.WaitForAssertion(() => Assert.Single(
            component.FindAll("[data-testid='arc42-record-tile'][data-role='decides']"),
            tile => tile.GetAttribute("data-element") == "backlog.cloud"));

        var roles = component.FindAll("[data-testid='arc42-record-tile']")
            .ToDictionary(tile => tile.GetAttribute("data-element")!, tile => tile.GetAttribute("data-role"));

        Assert.Equal("decides", roles["backlog.cloudDb"]);
        Assert.Equal("touches", roles["backlog.store"]);
        Assert.Equal("touches", roles["backlog.desktop"]);
        Assert.Equal("outside", roles["backlog.mobile"]);
        Assert.Contains("GitHub (touches)", component.Find("[data-testid='arc42-record-beyond']").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("names no element", component.Find("[data-testid='arc42-record-model']").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task A_debt_record_in_an_overridden_folder_lands_on_its_element(string configuredPath)
    {
        await using var harness = CreateModelHarness(configuredPath);

        var component = harness.Render($"{configuredPath}/tdr/0001-debt.md");
        component.WaitForAssertion(() => Assert.Equal("decides", component.FindAll("[data-testid='arc42-record-tile']")
            .Single(tile => tile.GetAttribute("data-element") == "backlog.mobile").GetAttribute("data-role")));
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task The_inspector_and_the_debt_tray_list_an_overridden_folders_records(string configuredPath)
    {
        await using var harness = CreateModelHarness(configuredPath);

        var component = harness.Render(null!);
        component.WaitForState(() => component.FindComponents<C4ZoomExplorer>().Count > 0);
        var explorer = component.FindComponent<C4ZoomExplorer>();

        component.WaitForAssertion(() =>
        {
            var records = explorer.Instance.RecordsFor!("backlog.cloud");
            var decision = Assert.Single(records.Decisions);
            Assert.Equal("0005", decision.Number);
            Assert.Equal(".arc42/adr/0005-replica.md", decision.Path);

            var debt = Assert.Single(explorer.Instance.RecordsFor!("backlog.mobile").Debt);
            Assert.Equal("0001", debt.Number);
            Assert.NotNull(debt.Detail);

            // Only the debt that names no element is cross-cutting; TDR 0001 names the
            // mobile app.
            Assert.Equal(["0002", "0003"], explorer.Instance.CrossCuttingDebt.Select(record => record.Number));
        });
    }

    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task A_chapter_in_an_overridden_folder_still_draws_the_view_it_embeds(string configuredPath)
    {
        await using var harness = CreateModelHarness(configuredPath);
        File.WriteAllText(
            Path.Combine(harness.Folder, "06-runtime-view.md"),
            "# 06. Runtime View\n\n```meta\n```\n\n![The containers](c4:containers-backlog)\n");

        var component = harness.Render($"{configuredPath}/06-runtime-view.md");

        var embed = component.WaitForElement("[data-testid='devbook-c4-embed']");
        Assert.Equal("containers-backlog", embed.GetAttribute("data-c4-view"));
    }

    /// <summary>A <c>references.json</c> entry spelled from the repository down names the
    /// same chapter as the embed in it, so the view lists that chapter once.</summary>
    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task An_overridden_folders_reference_entry_and_embed_are_one_reference(string configuredPath)
    {
        await using var harness = CreateModelHarness(configuredPath);
        File.WriteAllText(
            Path.Combine(harness.Folder, "06-runtime-view.md"),
            "# 06. Runtime View\n\n```meta\n```\n\n![The containers](c4:containers-backlog)\n");
        File.WriteAllText(
            Path.Combine(harness.Folder, C4DevbookStore.ReferenceDirectory, C4DevbookStore.ReferenceFile),
            $$"""{ "views": { "containers-backlog": ["{{configuredPath}}/06-runtime-view.md"] } }""");

        var catalog = await harness.Context.Services.GetRequiredService<C4DevbookStore>().LoadAsync(harness.RepositoryAlias);

        Assert.Equal([".arc42/06-runtime-view.md"], Assert.Single(catalog.Views, view => view.Key == "containers-backlog").Documents);
    }

    private static List<string> Numbers(IRenderedComponent<Arc42DevbookPanel> component, string key) =>
        [.. component.FindAll($"[data-testid='arc42-record-{key}'] [data-testid='arc42-record-chip'] .devbook-record-model__number")
            .Select(chip => chip.TextContent)];

    private static List<string?> Scopes(IRenderedComponent<Arc42DevbookPanel> component, string key) =>
        [.. component.FindAll($"[data-testid='arc42-record-{key}'] [data-testid='arc42-record-chip']")
            .Select(chip => chip.GetAttribute("data-scope"))];

    private const string ModelDecisionPath = ".arc42/adr/0005-replica.md";

    private const string ModelWorkspace = """
        workspace "Test Backlog" "A workspace for the record panel" {
            !identifiers hierarchical
            model {
                me = person "ME" "The owner"
                backlog = softwareSystem "Prompt Backlog" "The system" {
                    desktop = container "Desktop App" "Windows client" ".NET MAUI" {
                        sessions = component "Sessions" "Session records"
                    }
                    mobile = container "Mobile App" "Capture" ".NET MAUI"
                    cloud = container "Cloud Service" "Sync" "ASP.NET Core"
                    cloudDb = container "Cloud Database" "Replica" "Cosmos DB" "Database"
                    store = container "Local Task Store" "Canonical" "SQLite" "Database"
                }
                github = softwareSystem "GitHub" "Issues" "External"
                me -> backlog.desktop "Captures work"
                backlog.desktop -> backlog.store "Reads and writes"
                backlog.desktop -> backlog.cloud "Syncs"
                backlog.mobile -> backlog.cloud "Syncs"
                backlog.cloud -> backlog.cloudDb "Stores"
                backlog.desktop -> github "Syncs issues" "HTTPS"
            }
            views {
                systemContext backlog "context-backlog" "System Context" { include * }
                container backlog "containers-backlog" "Container Diagram" { include * }
            }
        }
        """;

    /// <summary>
    /// A folder with a workspace and a small decision log: ADR 0005 is about the cloud
    /// pair and touches the store, a component of the desktop and GitHub; its History
    /// carries an earlier choice from ADR 0004; it builds on ADR 0003; ADR 0006
    /// (proposed) and ADR 0007 build on it; TDR 0001 names it and the mobile app; and
    /// chapter 05's Containers section cites it.
    /// </summary>
    /// <param name="configuredPath">Where the arc42 folder is pointed, relative to the
    /// repository; null for the conventional <c>.arc42</c>, configured by its full path
    /// as before. The files inside are the same either way, their <c>related:</c>
    /// lists included, which spell the conventional folder.</param>
    private ModelHarness CreateModelHarness(string? configuredPath = null)
    {
        var temp = new TemporaryDirectory("backlog-arc42-panel-tests");
        _temps.Add(temp);
        var root = temp.Path;

        var arc42 = Path.Combine(root, (configuredPath ?? ".arc42").Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.Combine(arc42, "adr"));
        Directory.CreateDirectory(Path.Combine(arc42, "tdr"));
        Directory.CreateDirectory(Path.Combine(arc42, C4DevbookStore.ReferenceDirectory));

        void Write(string relative, string text) =>
            File.WriteAllText(Path.Combine(arc42, relative.Replace('/', Path.DirectorySeparatorChar)), text);

        Write(C4DevbookStore.WorkspaceFile, ModelWorkspace);
        Write("01-introduction.md", "# Introduction\n\nGoals.\n");
        Write("05-building-block-view.md",
            "# 05. Building Block View\n\nThe static decomposition.\n\n## Containers\n\n```meta\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\nThe containers.\n");
        Directory.CreateDirectory(Path.Combine(arc42, "adr", "guidelines"));
        Write("adr/guidelines/0004-guide.md",
            "# ADR 0004: A guideline adopted from elsewhere\n\n```meta\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\nThe guideline.\n");
        Write("adr/0003-store.md", "# ADR 0003: SQLite is the canonical store\n\nThe store decision.\n");
        Write("adr/0004-older.md", "# ADR 0004: An older sync choice\n\nThe older decision.\n");
        Write("adr/0005-replica.md",
            "# ADR 0005: An Azure-hosted replica carries sync\n\n```meta\n" +
            "related: [\".arc42/adr/0003-store.md\"]\n" +
            "c4: [backlog.cloud, backlog.cloudDb]\n" +
            "c4-touches: [backlog.store, backlog.desktop.sessions, github]\n```\n\n" +
            "The replica decision.\n\n## History\n\n| Date | Change | Why |\n| --- | --- | --- |\n" +
            "| 2026-09-03 | An Azure-hosted replica carries sync. | File sync lost edits. |\n" +
            "| 2026-08-27 | ADR 0004: the database syncs through a shared folder. | It needed no service. |\n");
        Write("adr/0006-schema.md",
            "# ADR 0006: Additive schema bootstrapping\n\n```meta\nstatus: proposed\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\nThe schema decision.\n");
        Write("adr/0007-later.md",
            "# ADR 0007: A later decision\n\n```meta\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\nThe later decision.\n");
        Write("tdr/0001-debt.md",
            "# TDR 0001: The mobile app has no offline queue\n\n```meta\nstatus: planned\nseverity: high\n" +
            "related: [\".arc42/adr/0005-replica.md\", \".arc42/adr/0003-store.md\", \".arc42/adr/guidelines/0004-guide.md\", \".arc42/05-building-block-view.md\"]\n" +
            "c4: [backlog.mobile]\n```\n\nThe debt.\n\n## Origin\n\nLocal ADR 0005 put sync on the replica and left the mobile app without a queue.\n\n" +
            "## Links\n\n- Local ADR 0003 and guideline ADR 0004.\n");
        Write("tdr/0002-guided.md",
            "# TDR 0002: A guideline is not followed yet\n\n```meta\nseverity: low\n" +
            "related: [\".arc42/adr/0004-older.md\", \".arc42/adr/guidelines/0004-guide.md\"]\n```\n\nThe debt.\n\n" +
            "## Origin\n\nInherited ADR 0004 asks for something the older sync never did.\n");
        Write("tdr/0003-alone.md",
            "# TDR 0003: A debt no decision made\n\n```meta\nseverity: low\n```\n\nThe debt.\n\n## Origin\n\nA shortcut, ADR 0005 aside.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = repositories[0] with
        {
            CloneDirectory = root,
            DevbookFolders =
            [
                .. DevbookFolderSetting.Defaults().Select(folder =>
                    string.Equals(folder.Key, ".arc42", StringComparison.OrdinalIgnoreCase)
                        ? folder with { Path = configuredPath ?? arc42 }
                        : folder)
            ]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<C4DevbookStore>();

        return new ModelHarness(context, repository.Alias, arc42);
    }

    private sealed record ModelHarness(BunitContext Context, string RepositoryAlias, string Folder) : IAsyncDisposable
    {
        public IRenderedComponent<Arc42DevbookPanel> Render(string selectedPath, List<DevbookChapterLink>? asked = null) =>
            Context.Render<Arc42DevbookPanel>(parameters =>
            {
                parameters
                    .Add(panel => panel.RepositoryAlias, RepositoryAlias)
                    .Add(panel => panel.SelectedPath, selectedPath);

                if (asked is not null)
                {
                    parameters.Add(panel => panel.OnNavigateToChapter, EventCallback.Factory.Create<DevbookChapterLink>(this, asked.Add));
                }
            });

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }

    /// <summary>
    /// Deletes the temp folders once every test has awaited its harness away, so
    /// nothing this class rendered can still be writing into one of them. The
    /// quiet delete stays as a courtesy for a lock this class does not own — a scanner
    /// or an indexer holding a file open — rather than as the thing keeping the
    /// suite green.
    /// </summary>
    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    /// <param name="configuredPath">Where the <c>.arc42</c> devbook folder is
    /// pointed, or null for the conventional folder at the repository root. A
    /// folder somebody has moved is a supported configuration rather than a
    /// degraded one, so the arrangement inside it is the same either way and only
    /// the path to it differs — including the index, whose entries the generator
    /// spells relative to the repository whatever folder they are written into.</param>
    /// <param name="withIndex">Whether the folder carries a generated
    /// <c>_meta/index.json</c>. A folder that has never been indexed is the other
    /// half of what the panel has to read, and the reader names its documents
    /// differently there, so both spellings are worth arranging.</param>
    /// <param name="withAnnotations">Whether the host registers an annotation
    /// store for the panel to find. It is the session-scoped
    /// <c>SessionDevbookAnnotationStore</c> rather than the file-backed
    /// <c>DevbookAnnotationStore</c> both real hosts compose — a remark surviving
    /// the disk is that store's own tests' business, and the panel cannot tell the
    /// two apart. What it does share with the hosts is the part under test here:
    /// it is handed the folder source, which is what lets either store name a
    /// chapter the way every other device names it. Left out, the panel falls back
    /// to a session store of its own with no folder source, which is what every
    /// other test here renders against.</param>
    /// <param name="archived">Whether the repository is archived, with a second,
    /// active repository configured after it — one repository must stay
    /// active.</param>
    /// <param name="withSubjects">Whether the host registers a subject store for
    /// the panel to find, the session one, so a test can set a record's state the
    /// way replication would.</param>
    /// <param name="statusShown">The <c>devbook-status</c> switch, through the
    /// pane's scope; null registers no scope, which shows the status as a host
    /// without one always did.</param>
    /// <param name="decision">The decision record's text, where a test needs more of one
    /// than <see cref="Decision"/>.</param>
    private Harness CreateHarness(
        bool withArc42Folder,
        string? configuredPath = null,
        bool withIndex = true,
        bool withAnnotations = false,
        bool archived = false,
        bool withSubjects = false,
        bool? statusShown = null,
        string decision = Decision)
    {
        var temp = new TemporaryDirectory("backlog-arc42-panel-tests");
        _temps.Add(temp);
        var root = temp.Path;

        var folderPath = configuredPath ?? ".arc42";
        var arc42 = Path.Combine(root, folderPath.Replace('/', Path.DirectorySeparatorChar));

        // What `devbook-meta/build.mjs --write` puts in `_meta/index.json`: every entry is spelled
        // from the repository root down, so an index inside docs/arch reads
        // docs/arch/... and never arch/.... Arranging the folder-relative spelling
        // instead would be arranging a file no generator produces, and the panel
        // would be proved against a repository that cannot exist.
        var indexPrefix = folderPath.TrimEnd('/');

        if (withArc42Folder)
        {
            Directory.CreateDirectory(Path.Combine(arc42, "adr"));
            File.WriteAllText(Path.Combine(arc42, "01-introduction.md"), "# Introduction\n\nGoals.\n");
            File.WriteAllText(Path.Combine(arc42, "adr", "0001-decision.md"), decision);
        }

        if (withArc42Folder && withIndex)
        {
            Directory.CreateDirectory(Path.Combine(arc42, "_meta"));

            // The reader only walks the top of the folder on its own, so the
            // decision record reaches the catalog through the index — which is
            // also how the real folder presents it, and the state dropdown under
            // test only appears for a decision record.
            File.WriteAllText(Path.Combine(arc42, "_meta", "index.json"), $$"""
                {
                  "schemaVersion": 1,
                  "entries": [
                    { "type": "file", "path": "{{indexPrefix}}/adr/0001-decision.md" },
                    { "type": "file", "path": "{{indexPrefix}}/01-introduction.md" }
                  ]
                }
                """);
        }

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText(archived ? "JSdotNet/Backlog\nJSdotNet/Other" : "JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = repositories[0] with
        {
            CloneDirectory = root,
            DevbookFolders =
            [
                .. DevbookFolderSetting.Defaults().Select(folder =>
                    string.Equals(folder.Key, ".arc42", StringComparison.OrdinalIgnoreCase)
                        ? folder with { Path = configuredPath }
                        : folder)
            ]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository, .. repositories.Skip(1)]).Value);
        if (archived) Assert.IsType<Ok>(gitHub.SetRepositoryArchived(repository.Alias, archived: true).Value);

        var context = new BunitContext();

        // The markdown editor watches its textarea through interop for the
        // highlight layer, which is not what any of this is about.
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var folders = new RecordingDevbookFolderSource(
            new DevbookFolderSource(gitHub, settings),
            Path.Combine(arc42, "adr", "0001-decision.md"));

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();

        var annotations = withAnnotations ? new SessionDevbookAnnotationStore(folders: folders) : null;
        if (annotations is not null) context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);

        var subjects = withSubjects ? new SessionDevbookSubjectStateStore() : null;
        if (subjects is not null) context.Services.AddSingleton<IDevbookSubjectStateStore>(subjects);

        if (statusShown is { } shown)
        {
            var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
            _ = features.SetEnabled(DevbookFeatures.Status, shown);
            context.Services.AddSingleton<IAppFeatureSettings>(features);
            context.Services.AddSingleton<DevbookScope>();
        }

        return new Harness(root, context, repository.Alias, folders, annotations, gitHub, subjects);
    }

    private sealed record Harness(
        string Root,
        BunitContext Context,
        string RepositoryAlias,
        RecordingDevbookFolderSource Folders,
        SessionDevbookAnnotationStore? Annotations,
        GitHubSettingsStore GitHub,
        SessionDevbookSubjectStateStore? Subjects = null) : IAsyncDisposable
    {
        public IRenderedComponent<Arc42DevbookPanel> Render(string? selectedPath) =>
            Context.Render<Arc42DevbookPanel>(parameters => parameters
                .Add(panel => panel.RepositoryAlias, RepositoryAlias)
                .Add(panel => panel.SelectedPath, selectedPath));

        /// <summary>The same, recording every chapter the panel asks the host for.</summary>
        public IRenderedComponent<Arc42DevbookPanel> Render(string? selectedPath, List<DevbookChapterLink> asked) =>
            Context.Render<Arc42DevbookPanel>(parameters => parameters
                .Add(panel => panel.RepositoryAlias, RepositoryAlias)
                .Add(panel => panel.SelectedPath, selectedPath)
                .Add(panel => panel.OnNavigateToChapter, EventCallback.Factory.Create<DevbookChapterLink>(this, asked.Add)));

        /// <summary>
        /// Awaited disposal, because the editing surface this harness renders
        /// writes its last pending save on the way out. A synchronous
        /// <c>Dispose</c> hands that save to the renderer's dispatcher and returns
        /// before it lands, so the folder delete that follows could arrive while
        /// the file was still being replaced — a locked temp file on a slow
        /// machine and a green suite on a fast one.
        /// </summary>
        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
