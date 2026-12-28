using Backlog.Infrastructure.GitHub;
using Backlog.UI.Components.Diagrams.C4;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Architecture pane as one surface (local ADR 0090 §1): no header row — the find field heads the left
/// navigation — the zoom bar always there, the left navigation — the C4 views, the chapters that
/// document the open view, the records — and a chapter, an ADR or a TDR opened inside
/// the surface with its own left list and right-hand panel.
/// <para>
/// The folder: chapters 01, 05, 09 and 11; ADR 0003, 0005, 0006 (proposed) and a
/// guideline; TDR 0001 on the mobile app; a workspace with a context and a container
/// view; the views map saying chapter 05 documents the containers view.
/// </para>
/// </summary>
public sealed class Arc42SurfaceTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    private const string ChapterPath = ".arc42/05-building-block-view.md";

    // ---- the pure reads --------------------------------------------------------

    [Fact]
    public async Task The_chapter_list_is_the_numbered_chapters_with_their_badges()
    {
        var (catalog, c4) = await LoadAsync();

        var chapters = Arc42Surface.Chapters(catalog, c4);

        Assert.Equal(["01", "05", "09", "11"], chapters.Select(chapter => chapter.Number));
        Assert.Equal("Building Block View", chapters[1].Title);
        Assert.Equal(1, chapters[1].Views);
    }

    [Fact]
    public async Task The_decision_log_lists_the_local_records_first_with_the_proposed_marked()
    {
        var (catalog, _) = await LoadAsync();

        var decisions = Arc42Surface.Decisions(catalog);

        Assert.Equal(["0003", "0005", "0006", "0004"], decisions.Select(record => record.Number));
        Assert.True(decisions.Single(record => record.Number == "0006").Proposed);
        Assert.Equal("proposed", decisions.Single(record => record.Number == "0006").Note);
        Assert.True(decisions[^1].Guideline);

        // A record with no state stored stands: accepted, as the log's filter counts it.
        Assert.Equal([true, true, false, true], decisions.Select(record => record.Accepted));

        var debt = Assert.Single(Arc42Surface.Debt(catalog));
        Assert.Equal("High · planned", debt.Note);
    }

    /// <summary>A record whose file carries no number — `package-management.md` — is
    /// given one, after the highest a file carries, in the log's order and at the width
    /// the numbered files use; its slug stays on the record for the tooltip.</summary>
    [Fact]
    public async Task An_unnumbered_record_is_numbered_after_the_highest_number_a_file_carries()
    {
        var unnumbered = new Dictionary<string, string>
        {
            ["adr/package-management.md"] = "# Package Management\n\nCentral packages.\n",
            ["adr/zeta-sync.md"] = "# Zeta sync\n\nThe sync.\n"
        };

        var (catalog, _) = await LoadAsync(extra: unnumbered);

        var decisions = Arc42Surface.Decisions(catalog);

        Assert.Equal(["0003", "0005", "0006", "0007", "0008", "0004"], decisions.Select(record => record.Number));
        var package = decisions.Single(record => record.Title == "Package Management");
        Assert.False(package.Numbered);
        Assert.Equal("package-management", package.Slug);
        Assert.True(decisions.Single(record => record.Number == "0005").Numbered);
    }

    /// <summary>Find knows an unnumbered record by its slug, and never by the number the
    /// log gave it: no file carries that number, so it is no identifier to search by or
    /// to label the hit with.</summary>
    [Fact]
    public async Task Find_knows_an_unnumbered_record_by_its_slug_and_not_by_the_logs_number()
    {
        var unnumbered = new Dictionary<string, string>
        {
            ["adr/package-management.md"] = "# Package Management\n\nCentral packages.\n"
        };

        var (catalog, _) = await LoadAsync(extra: unnumbered);

        var hit = Assert.Single(Arc42Surface.Find(catalog, null, "package-management"));
        Assert.Equal(Arc42FindKind.Decision, hit.Kind);
        Assert.Equal("Package Management", hit.Label);
        Assert.Contains("package-management", hit.Detail, StringComparison.Ordinal);

        Assert.Empty(Arc42Surface.Find(catalog, null, "0007"));
        Assert.Empty(Arc42Surface.Find(catalog, null, "ADR 0007"));

        // A numbered record is still found, and labelled, by its number.
        Assert.Equal("ADR 0005 An Azure-hosted replica carries sync", Assert.Single(Arc42Surface.Find(catalog, null, "ADR 0005")).Label);
    }

    [Fact]
    public async Task A_log_of_unnumbered_records_is_numbered_from_01()
    {
        var unnumbered = new Dictionary<string, string>
        {
            ["adr/package-management.md"] = "# Package Management\n\nCentral packages.\n",
            ["adr/zeta-sync.md"] = "# Zeta sync\n\nThe sync.\n"
        };

        var (catalog, _) = await LoadAsync(extra: unnumbered, records: false);

        Assert.Equal(["01", "02"], Arc42Surface.Decisions(catalog).Select(record => record.Number));
        Assert.All(Arc42Surface.Decisions(catalog), record => Assert.False(record.Numbered));
    }

    [Fact]
    public async Task A_chapters_links_are_its_views_the_decisions_citing_it_and_the_debt_on_its_elements()
    {
        var (catalog, c4) = await LoadAsync();
        var chapter = catalog.Documents.Single(document => document.Path.EndsWith("05-building-block-view.md", StringComparison.Ordinal));

        var links = Arc42Surface.ChapterLinks(catalog, c4, chapter);

        var view = Assert.Single(links.Views);
        Assert.Equal("containers-backlog", view.View.Key);
        Assert.Equal("Container View", view.Section);

        // 0005 is named by the chapter's related list; 0006 names the chapter.
        Assert.Equal(["0005", "0006"], links.Decisions.Select(record => record.Number));

        // TDR 0001 is on the mobile app, which the containers view draws.
        Assert.Equal(["0001"], links.Debt.Select(record => record.Number));
    }

    /// <summary>The views map may list another folder's chapter against a view — the
    /// domain's context map beside the container view — or a record; "arc42 ·
    /// documents this view" lists the arc42 chapters only, as the inspector's
    /// "Documented in arc42" does.</summary>
    [Fact]
    public async Task The_chapters_documenting_a_view_are_the_arc42_chapters_only()
    {
        const string Mixed = """
            {
              "views": {
                "containers-backlog": [
                  ".arc42/05-building-block-view.md#container-view",
                  ".devbook/domain/context-map.md",
                  ".domain/context-map.md",
                  ".arc42/adr/0005-replica.md"
                ]
              }
            }
            """;

        var (catalog, c4) = await LoadAsync(Mixed);

        var documenting = Arc42Surface.DocumentsView(catalog, c4.Workspaces[0], "containers-backlog");

        var only = Assert.Single(documenting);
        Assert.Equal("05", only.Number);
    }

    [Fact]
    public async Task Find_offers_elements_chapters_and_records_by_name_or_number()
    {
        var (catalog, c4) = await LoadAsync();
        var workspace = c4.Workspaces[0].Workspace;

        var mobile = Assert.Single(Arc42Surface.Find(catalog, workspace, "mobile"), hit => hit.Kind == Arc42FindKind.Element);
        Assert.Equal("backlog.mobile", mobile.Key);
        Assert.NotNull(mobile.ViewKey);

        Assert.Contains(Arc42Surface.Find(catalog, workspace, "building"), hit => hit.Kind == Arc42FindKind.Chapter);
        Assert.Contains(Arc42Surface.Find(catalog, workspace, "ADR 0005"), hit => hit.Kind == Arc42FindKind.Decision && hit.Key.EndsWith("0005-replica.md", StringComparison.Ordinal));
        Assert.Contains(Arc42Surface.Find(catalog, workspace, "offline"), hit => hit.Kind == Arc42FindKind.Debt);
        Assert.Empty(Arc42Surface.Find(catalog, workspace, "m"));
    }

    [Fact]
    public async Task A_history_file_is_in_neither_the_decision_log_nor_find()
    {
        var (catalog, c4) = await LoadAsync(extra: new Dictionary<string, string>
        {
            ["adr/history/0005-replica.md"] = "# ADR 0005: An Azure-hosted replica carries sync History\n\n| Date | Change | Why |\n| --- | --- | --- |\n| 2026-12-20 | A row. | Why. |\n"
        });

        Assert.Equal(["0003", "0005", "0006", "0004"], Arc42Surface.Decisions(catalog).Select(record => record.Number));
        Assert.Single(Arc42Surface.Find(catalog, c4.Workspaces[0].Workspace, "ADR 0005"));
    }

    /// <summary>The link's file name is the record's own, so only its folder tells it is the
    /// history that is linked.</summary>
    [Fact]
    public void An_origin_linking_a_history_file_does_not_name_its_record()
    {
        DevbookDocument Debt(string target) => DevbookMarkdownParser.Parse(
            DebtPath,
            $"# TDR 0001: Debt\n\n```meta\nrelated: [.arc42/adr/0003-store.md]\n```\n\nThe debt.\n\n## Origin\n\nSee [the record]({target}).\n");
        var record = DevbookMarkdownParser.Parse(".arc42/adr/0003-store.md", "# ADR 0003: Store\n\nThe store.\n");

        Assert.Single(C4RecordPlacement.OriginDecisions(Debt("../adr/0003-store.md"), [record]));
        Assert.Empty(C4RecordPlacement.OriginDecisions(Debt("../adr/history/0003-store.md"), [record]));
    }

    /// <summary>A folder Settings points somewhere other than <c>.arc42</c> keeps its
    /// documents spelled from the repository down; read in the conventional spelling,
    /// its records sit under their folds, its building block is a chapter, and no ADR
    /// is mistaken for a numbered chapter.</summary>
    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task An_overridden_folder_in_the_conventional_spelling_lists_as_the_conventional_folder_does(string folder)
    {
        await using var harness = CreateHarness(folder: folder, extra: new Dictionary<string, string>
        {
            ["building-blocks/api.md"] = "# Api\n\nThe API building block.\n",
            ["adr/README.md"] = "# Decisions\n\nThe index.\n"
        });
        var catalog = await harness.Context.Services.GetRequiredService<Arc42DevbookStore>().LoadAsync(harness.RepositoryAlias);
        var c4 = await harness.Context.Services.GetRequiredService<C4DevbookStore>().LoadAsync(harness.RepositoryAlias);
        var folders = harness.Context.Services.GetRequiredService<IDevbookFolderSource>().Folders(harness.RepositoryAlias);

        // On disk the documents keep the spelling every file read and write goes by.
        Assert.All(catalog.Documents, document => Assert.StartsWith(folder + "/", document.Path, StringComparison.Ordinal));

        var surface = catalog.InConventionalSpelling(folders);

        var chapters = Arc42Surface.Chapters(surface, c4);
        Assert.Equal(["01", "05", "09", "11", null], chapters.Select(chapter => chapter.Number));
        Assert.Equal("Api", chapters[^1].Title);

        Assert.Equal(["0003", "0005", "0006", "0004"], Arc42Surface.Decisions(surface).Select(record => record.Number));
        Assert.Equal("High · planned", Assert.Single(Arc42Surface.Debt(surface)).Note);
        Assert.DoesNotContain(surface.Documents.Where(Arc42Surface.IsChapter), document => Arc42DevbookCatalog.IsDecisionRecord(document.Path));
    }

    // ---- the surface, rendered --------------------------------------------------

    [Fact]
    public async Task The_surface_opens_on_the_model_with_the_header_the_bar_and_the_left_navigation()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        // No breadcrumb and no header row: the find field heads the left navigation.
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-crumb']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-header']"));
        Assert.NotNull(component.Find(".arc42-surface__side > [data-testid='arc42-surface-find-box'] + [data-testid='arc42-surface-nav']"));
        Assert.Equal("Find element, chapter, ADR, TDR", component.Find("[data-testid='arc42-surface-find'] input").GetAttribute("placeholder"));
        component.WaitForAssertion(() => Assert.Equal("System context", OpenLine(component)));
        Assert.Single(component.FindAll("[data-testid='c4-zoom-bar']"));

        // One tree, arc42 a group heading under the C4 views, its records folded on the model.
        Assert.Equal(Groups, NavGroups(component));
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-all-chapters']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-records']"));
        Assert.NotEmpty(component.FindAll("[data-testid='arc42-surface-chapter']"));
        Assert.Equal("false", Expanded(component, "arc42-surface-decisions"));
        Assert.Equal("false", Expanded(component, "arc42-surface-debt"));

        var views = component.FindAll("[data-testid='arc42-surface-view']");
        Assert.Equal(["Systemcontext", "Containers5"], views.Select(view => string.Concat(view.TextContent.Where(character => !char.IsWhiteSpace(character)))));
        Assert.Equal("page", views[0].GetAttribute("aria-current"));

        // Short, level-based names; the view's own title is the tooltip.
        Assert.Equal("System Context", views[0].GetAttribute("title"));
        Assert.Equal("Container Diagram", views[1].GetAttribute("title"));

        Assert.Equal("Decisions, 3 · 1 proposed", DecisionsLabel(component));
        Assert.Equal("Technical debt, 1", component.Find("[data-testid='arc42-surface-debt']").GetAttribute("aria-label"));
    }

    /// <summary>The records sit under the chapter that holds them: Decisions right after
    /// 09, Technical debt right after 11, each inside the arc42 group.</summary>
    [Fact]
    public async Task The_records_fold_under_the_chapters_that_hold_them()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() =>
        {
            var chapters = component.Find("[data-testid='arc42-surface-chapters']");
            Assert.Equal("09", LineOf(chapters, "arc42-surface-decisions"));
            Assert.Equal("11", LineOf(chapters, "arc42-surface-debt"));
        });

        static string? LineOf(AngleSharp.Dom.IElement chapters, string fold) =>
            chapters.QuerySelector($"[data-testid='{fold}']")!.Closest(".arc42-surface-nav__branch")!
                .QuerySelector(".arc42-surface-nav__number")?.TextContent.Trim();
    }

    /// <summary>The building blocks are no chapters: they fold under 05, closed, without
    /// the "Building Block:" their titles open with — a file name that opens with a number
    /// included — and opening one folds the list open.</summary>
    [Fact]
    public async Task The_building_blocks_fold_under_the_building_block_view()
    {
        await using var harness = CreateHarness(extra: new Dictionary<string, string>
        {
            ["building-blocks/api.md"] = "# Building Block: Api\n\nThe api.\n",
            ["building-blocks/09-devbook.md"] = "# Devbook\n\nThe devbook building block.\n"
        });
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() =>
        {
            Assert.Equal(["01", "05", "09", "11"], Slots(component));
            Assert.Equal("Building blocks · 2", component.Find("[data-testid='arc42-surface-building-blocks']").GetAttribute("title"));
            Assert.Equal(["Devbook", "Api"], component.FindAll($"{BuildingBlocks} .arc42-surface-nav__label").Select(label => label.TextContent));
        });
        Assert.Equal("false", Expanded(component, "arc42-surface-building-blocks"));
        Assert.Equal("Building Block: Api", component.FindAll($"{BuildingBlocks} [data-testid='arc42-surface-chapter']")[1].GetAttribute("title"));
        Assert.Contains(
            "05",
            component.Find("[data-testid='arc42-surface-building-blocks']").Closest(".arc42-surface-nav__branch")!.TextContent,
            StringComparison.Ordinal);

        await component.FindAll($"{BuildingBlocks} [data-testid='arc42-surface-chapter']")[1].ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Api", OpenLine(component));
            Assert.Equal("true", Expanded(component, "arc42-surface-building-blocks"));
            Assert.Equal("false", Expanded(component, "arc42-surface-decisions"));
        });
    }

    /// <summary>No building blocks, no fold for them.</summary>
    [Fact]
    public async Task Without_building_blocks_nothing_folds_under_05()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        Assert.Empty(component.FindAll("[data-testid='arc42-surface-building-blocks']"));
    }

    /// <summary>A fold whose chapter the folder does not have stands in the chapter's
    /// numbered place, not under whichever line happens to be last.</summary>
    [Fact]
    public async Task A_fold_whose_chapter_is_missing_takes_its_numbered_place()
    {
        await using var harness = CreateHarness(
            extra: new Dictionary<string, string>
            {
                ["12-glossary.md"] = "# 12. Glossary\n\nThe terms.\n",
                ["building-blocks/api.md"] = "# Building Block: Api\n\nThe api.\n"
            },
            without: ["05-building-block-view.md", "09-architecture-decisions.md", "11-risks-and-technical-debt.md"]);
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(["01", "05", "09", "11", "12"], Slots(component)));
        Assert.Equal(3, component.FindAll(".arc42-surface-nav__fold--orphan").Count);
    }

    /// <summary>A block that documents the open view is marked on its closed fold, so the
    /// mark is not folded away with it.</summary>
    [Fact]
    public async Task A_folded_building_block_that_documents_the_view_marks_its_fold()
    {
        await using var harness = CreateHarness(
            references: """{ "views": { "context-backlog": [".arc42/building-blocks/api.md"] } }""",
            extra: new Dictionary<string, string> { ["building-blocks/api.md"] = "# Building Block: Api\n\nThe api.\n" });
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-building-blocks-mark']")));

        await component.Find("[data-testid='arc42-surface-building-blocks']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='arc42-surface-building-blocks-mark']")));
        Assert.Single(component.FindAll(Documenting));
    }

    /// <summary>A log with one status to show has nothing to filter.</summary>
    [Fact]
    public async Task A_log_whose_every_decision_is_accepted_has_no_status_filter()
    {
        await using var harness = CreateHarness(without: ["adr/0006-schema.md"]);
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll(DecisionRecords).Count));
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-decision-filter']"));
    }

    /// <summary>The chapter's line is the list's heading: no second one names it. The
    /// fold is a twisty before the line, with nothing on the row but the chevron — the
    /// count is its name.</summary>
    [Fact]
    public async Task A_chapter_that_holds_a_list_is_its_only_heading()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(string.Empty, component.Find("[data-testid='arc42-surface-decisions'] .fold__label").TextContent.Trim()));
        var branch = component.Find("[data-testid='arc42-surface-decisions']").Closest(".arc42-surface-nav__branch")!;
        Assert.Equal(["arc42-surface-decisions", "arc42-surface-chapter"], branch.QuerySelectorAll("button").Select(button => button.GetAttribute("data-testid")));
        Assert.Empty(component.FindAll("[data-testid$='-count']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-chapters'] h3:not(.arc42-surface-nav__subheading)"));
    }

    /// <summary>Every view group comes before the chapters.</summary>
    [Fact]
    public async Task The_flows_and_deployments_come_before_the_chapters()
    {
        await using var harness = CreateHarness(workspace: Workspace.Replace(
            "views {",
            """
            views {
                    dynamic backlog "sync-flow" "Sync" { backlog.desktop -> backlog.cloud "Syncs" }
            """,
            StringComparison.Ordinal));
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(["C4 views", "Flows", "arc42"], NavGroups(component)));
    }

    [Fact]
    public async Task A_chapter_line_is_one_line_with_its_number_and_title_as_the_tooltip()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(4, component.FindAll("[data-testid='arc42-surface-chapter']").Count));

        // Each line is one line: the full number and title are its tooltip.
        Assert.Contains(component.FindAll("[data-testid='arc42-surface-chapter']"), line => line.GetAttribute("title") == "09 Architecture Decisions");
    }

    [Fact]
    public async Task A_view_line_opens_its_view_and_lists_the_chapters_that_document_it()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        Assert.Empty(component.FindAll(Documenting));

        await component.FindAll("[data-testid='arc42-surface-view']").Single(view => view.GetAttribute("data-view") == "containers-backlog").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Equal("containers-backlog", component.Find("[data-testid='c4-zoom-key']").TextContent);
            var document = Assert.Single(component.FindAll(Documenting));
            Assert.Contains("05", document.TextContent, StringComparison.Ordinal);
            Assert.Contains("documented by 05", component.Find("[data-testid='arc42-surface-documented-by']").TextContent, StringComparison.Ordinal);
            Assert.Equal("Containers", OpenLine(component));
            Assert.Equal("Container Diagram", component.Find("[data-testid='c4-zoom-title']").TextContent);
        });
    }

    [Fact]
    public async Task A_chapter_opens_inside_the_surface_with_its_list_and_its_links_and_Back_returns_to_the_model()
    {
        await using var harness = CreateHarness();
        var asked = new List<DevbookChapterLink>();
        var component = harness.Render(null, asked);
        Settle(component);

        // The arc42 group lists its chapters beside the picture.
        Assert.Single(component.FindAll("[data-testid='c4-zoom-frame']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-document']"));

        await component.FindAll("[data-testid='arc42-surface-chapter']").Single(chapter => chapter.TextContent.Contains("01", StringComparison.Ordinal)).ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("Goals.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));
        Assert.Contains(asked, link => link.Path.EndsWith("01-introduction.md", StringComparison.Ordinal));

        // The same tree beside the chapter; pick 05 from it.
        Assert.Equal(Groups, NavGroups(component));
        await component.FindAll("[data-testid='arc42-surface-chapter']").Single(chapter => chapter.TextContent.Contains("05", StringComparison.Ordinal)).ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains("05", OpenLine(component), StringComparison.Ordinal);
            var open = component.FindAll("[data-testid='arc42-surface-chapter']").Single(chapter => chapter.GetAttribute("aria-current") == "page");
            Assert.Contains("C4 1", open.TextContent, StringComparison.Ordinal);
            Assert.Single(component.FindAll("[data-testid='arc42-chapter-links']"));
            Assert.Single(component.FindAll("[data-testid='arc42-chapter-links-view']"));
            Assert.Equal(2, component.FindAll("[data-testid='arc42-chapter-links-adr']").Count);
            Assert.Single(component.FindAll("[data-testid='arc42-chapter-links-tdr']"));
        });

        // The bar stays, with no step current, and the picture is gone.
        Assert.Single(component.FindAll("[data-testid='c4-zoom-bar']"));
        Assert.Empty(component.FindAll("[data-testid='c4-zoom-frame']"));
        Assert.Empty(component.FindAll("[data-testid='c4-zoom-step'][aria-current]"));

        // No "Back to the C4 model": a view line is the way back to the picture.
        Assert.Empty(component.FindAll("[data-testid='arc42-surface-back']"));
        await component.FindAll("[data-testid='arc42-surface-view']").Single(view => view.GetAttribute("data-view") == "context-backlog").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            Assert.Single(component.FindAll("[data-testid='c4-zoom-frame']"));
            Assert.Equal("System context", OpenLine(component));
        });
    }

    [Fact]
    public async Task The_chapter_links_and_the_model_share_the_width_the_reader_set()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(ChapterPath);
        Settle(component);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-links']")));

        var handle = component.Find("[data-testid='arc42-panel-split-handle']");
        Assert.Equal("separator", handle.GetAttribute("role"));
        Assert.Equal("24", handle.GetAttribute("aria-valuenow"));
        await component.InvokeAsync(() => handle.KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" }));
        Assert.Equal("26", component.Find("[data-testid='arc42-panel-split-handle']").GetAttribute("aria-valuenow"));

        await component.Find("[data-testid='arc42-chapter-links-view']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal("26", component.Find("[data-testid='c4-zoom-aside-split-handle']").GetAttribute("aria-valuenow")));
    }

    [Fact]
    public async Task A_view_the_chapter_documents_opens_in_the_picture()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(ChapterPath);
        Settle(component);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-chapter-links-view']")));
        await component.Find("[data-testid='arc42-chapter-links-view']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            Assert.Equal("containers-backlog", component.Find("[data-testid='c4-zoom-key']").TextContent);
        });
    }

    /// <summary>One of every block a record can hold, under its parts and in a section no
    /// part claims.</summary>
    private const string EveryBlock = """
        # ADR 0007: Every block

        The standing choice.

        A detail paragraph.

        - A bullet.
          - A nested bullet.

        1. A step.

        > A quote.

        | Column | Other |
        | --- | --- |
        | Cell | Cell |

        ```text
        a listing
        ```

        ![A picture](https://example.org/picture.png)

        ## Why

        - A constraint.

        ## Rejected

        - An alternative.

        ## Consequences

        - A consequence.

        ## History

        | Date | Change | Why |
        | --- | --- | --- |
        | 2026-12-16 | A change. | A reason. |

        ## Notes

        A paragraph no part claims.
        """;

    /// <summary>The measure reaches every prose block a rendered record emits, under
    /// whatever class it emits it, and no table, listing or picture: the stylesheet's own
    /// selectors are matched against the markup.</summary>
    [Fact]
    public async Task Every_prose_block_of_a_decision_record_has_the_measure_and_nothing_else_does()
    {
        var css = await File.ReadAllTextAsync(
            RepositoryRoot.File("src", "Modules", "Devbook", "Backlog.Modules.Devbook.UI", "wwwroot", "devbook.css"),
            TestContext.Current.CancellationToken);
        var measure = Regex.Match(css, @"\*/\s*([^{}]+)\{[^{}]*max-width:\s*70ch;").Groups[1].Value;
        Assert.NotEmpty(measure);

        await using var harness = CreateHarness(extra: new Dictionary<string, string> { ["adr/0007-every-block.md"] = EveryBlock });
        var component = harness.Render(".arc42/adr/0007-every-block.md");
        Settle(component);
        component.WaitForAssertion(() => Assert.Contains("A detail paragraph.", component.Find("[data-testid='decision-record']").TextContent, StringComparison.Ordinal));

        await component.Find("[data-testid='decision-record-rejected'] button, button[data-testid='decision-record-rejected']").ClickAsync(new());
        await component.Find("[data-testid='decision-record-other'] button, button[data-testid='decision-record-other']").ClickAsync(new());

        var record = component.Find("[data-testid='decision-record']");
        const string notProse = "img, pre, table, [role='table']";

        // A list of paragraphs, the History, is measured on its paragraphs.
        var prose = record.QuerySelectorAll("p, ul:not(:has(p)), ol:not(:has(p)), blockquote")
            .Where(block => block.QuerySelector(notProse) is null && block.Closest(notProse) is null)
            .ToList();

        string[] samples = ["A detail paragraph.", "A nested bullet.", "A step.", "A quote.", "An alternative.", "A consequence.", "A reason.", "A paragraph no part claims."];
        Assert.All(samples, sample => Assert.Contains(prose, block => block.TextContent.Contains(sample, StringComparison.Ordinal)));
        Assert.Empty(prose.Where(block => block.Closest(measure) is null).Select(block => block.OuterHtml));

        Assert.Single(record.QuerySelectorAll("img"));
        Assert.Single(record.QuerySelectorAll("pre"));
        Assert.Single(record.QuerySelectorAll("table, [role='table']"));
        Assert.All(record.QuerySelectorAll(notProse), block => Assert.Null(block.Closest(measure)));
    }

    /// <summary>A view the chapter embeds inline (`![…](c4:key)`) is drawn once, and its
    /// way across names the C4 model — the surface has no C4 tab — and opens the
    /// picture at that view.</summary>
    [Fact]
    public async Task An_embedded_view_opens_in_the_picture_and_says_the_C4_model()
    {
        await using var harness = CreateHarness(embed: true);
        var component = harness.Render(ChapterPath);
        Settle(component);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-c4-embed']")));
        var open = component.Find("[data-testid='devbook-c4-embed-open']");
        Assert.Equal("Open in the C4 model", open.TextContent.Trim());

        await open.ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            Assert.Equal("containers-backlog", component.Find("[data-testid='c4-zoom-key']").TextContent);
        });
    }

    [Fact]
    public async Task Decisions_opens_the_decisions_chapter_beside_the_decision_log_and_a_record_shows_where_it_lands()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        // Decisions folds open in place, the C4 views above it and the picture up.
        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Equal("true", Expanded(component, "arc42-surface-decisions")));
        Assert.Single(component.FindAll("[data-testid='c4-zoom-frame']"));
        Assert.NotEmpty(component.FindAll("[data-testid='arc42-surface-view']"));

        var records = component.FindAll(DecisionRecords);
        Assert.Equal(4, records.Count);
        Assert.Single(component.FindAll("[data-testid='arc42-surface-decision-log'] [data-testid='arc42-surface-record-note']"));

        // Its chapter, 09, opens the decisions chapter beside the log.
        await Chapter(component, "09").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains("The decision log.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal);
            Assert.Equal("page", Chapter(component, "09").GetAttribute("aria-current"));
            Assert.Equal("true", Expanded(component, "arc42-surface-decisions"));
        });

        await component.FindAll(DecisionRecords).Single(record => record.TextContent.Contains("0005", StringComparison.Ordinal)).ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", Expanded(component, "arc42-surface-decisions"));
            Assert.Single(component.FindAll("[data-testid='arc42-record-model']"));
            Assert.Equal("page", component.FindAll(DecisionRecords).Single(record => record.TextContent.Contains("0005", StringComparison.Ordinal)).GetAttribute("aria-current"));
            Assert.Single(component.FindAll("[data-testid='arc42-surface-nav'] [aria-current='page']"));
            Assert.Equal(Groups, NavGroups(component));
        });
    }

    /// <summary>The design's decision log: All, Accepted or Proposed, each with its
    /// count, the list narrowed to the choice.</summary>
    [Fact]
    public async Task The_decision_log_filters_by_status()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-decision-filter']")));

        string[] Numbers() =>
        [
            .. component.FindAll($"{DecisionRecords} .arc42-surface-nav__number").Select(number => number.TextContent.Trim())
        ];

        var choices = component.FindAll("[data-testid='arc42-surface-decision-filter'] button");
        Assert.Equal(["All 3", "Accepted 2", "Proposed 1"], choices.Select(choice => choice.TextContent.Trim()));
        Assert.Equal("true", choices[0].GetAttribute("aria-checked"));
        Assert.Equal(["0003", "0005", "0006", "0004"], Numbers());

        await component.Find("[data-testid='arc42-surface-decision-filter-proposed']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal(["0006"], Numbers()));

        await component.Find("[data-testid='arc42-surface-decision-filter-accepted']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal(["0003", "0005", "0004"], Numbers()));
        Assert.Equal("true", component.Find("[data-testid='arc42-surface-decision-filter-accepted']").GetAttribute("aria-checked"));
    }

    /// <summary>requirements.md#requirement-the-decision-log-filters-by-status:
    /// 0006 proposed, 0005 accepted, 0003 stating no status.</summary>
    [Fact]
    public async Task A_record_with_no_status()
    {
        // Given: three decisions, one proposed, one accepted and one stating no status.
        await using var harness = CreateHarness(
            extra: new Dictionary<string, string>
            {
                ["adr/0005-replica.md"] = "# ADR 0005: An Azure-hosted replica carries sync\n\n```meta\nstatus: accepted\n```\n\nThe replica decision.\n"
            },
            without: ["adr/guidelines/0004-guide.md"]);
        var component = harness.Render(null);
        Settle(component);
        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-decision-filter']")));

        // When
        await component.Find("[data-testid='arc42-surface-decision-filter-accepted']").ClickAsync(new());

        // Then
        component.WaitForAssertion(() => Assert.Equal(
            ["0003", "0005"],
            component.FindAll($"{DecisionRecords} .arc42-surface-nav__number").Select(number => number.TextContent.Trim())));
        Assert.Equal("Accepted 2", component.Find("[data-testid='arc42-surface-decision-filter-accepted']").TextContent.Trim());
    }

    /// <summary>The filter's choice stays while the reader moves between records, and
    /// a group the open record belongs to still folds by hand.</summary>
    [Fact]
    public async Task The_filter_keeps_its_choice_across_records_and_a_group_folds_by_hand()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal("true", Expanded(component, "arc42-surface-decisions")));

        await component.Find("[data-testid='arc42-surface-decision-filter-proposed']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(DecisionRecords)));

        await component.Find(DecisionRecords).ClickAsync(new());
        component.WaitForAssertion(() => Assert.Contains("The schema decision.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));

        Assert.Equal("true", component.Find("[data-testid='arc42-surface-decision-filter-proposed']").GetAttribute("aria-checked"));
        Assert.Single(component.FindAll(DecisionRecords));

        // Folded by hand with its record open, it stays folded, and the record stays open.
        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Equal("false", Expanded(component, "arc42-surface-decisions")));
        Assert.Single(component.FindAll("[data-testid='arc42-document']"));
    }

    [Fact]
    public async Task Technical_debt_opens_the_risks_chapter_beside_the_debt()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(null);
        Settle(component);

        await component.Find("[data-testid='arc42-surface-debt']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", Expanded(component, "arc42-surface-debt"));
            Assert.Single(component.FindAll(DebtRecords));
        });

        await Chapter(component, "11").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Contains("The risks.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal));

        await component.Find(DebtRecords).ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Contains("0001", OpenLine(component), StringComparison.Ordinal);
            Assert.Contains("The debt.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_bar_step_with_a_document_open_returns_to_the_model()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(ChapterPath);
        Settle(component);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-document']")));

        await component.FindAll("[data-testid='c4-zoom-step']").Single(step => step.GetAttribute("data-level") == "2").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            Assert.Equal("containers-backlog", component.Find("[data-testid='c4-zoom-key']").TextContent);
        });
    }

    [Fact]
    public async Task Finding_an_element_opens_its_view_with_it_selected_and_finding_a_record_opens_it()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(ChapterPath);
        Settle(component);

        // Found and typed into in one dispatch: the surface is still settling, and a
        // render between the two would leave the handler stale.
        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").InputAsync(new ChangeEventArgs { Value = "Mobile" }));
        await component.InvokeAsync(() => component.FindAll("[role='option']").First(candidate => candidate.TextContent.Contains("Mobile App", StringComparison.Ordinal)).ClickAsync(new()));

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
            Assert.Equal("backlog.mobile", component.FindComponent<C4ZoomExplorer>().Instance.SelectedElementId);
        });

        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").InputAsync(new ChangeEventArgs { Value = "offline" }));
        await component.InvokeAsync(() => component.FindAll("[role='option']").Single().ClickAsync(new()));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", Expanded(component, "arc42-surface-debt"));
            Assert.Equal("page", component.Find(DebtRecords).GetAttribute("aria-current"));
            Assert.Contains("The debt.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>The field was left once with a search still in it, so there is a last
    /// committed text to go back to: Escape empties the field all the same.</summary>
    [Fact]
    public async Task Escape_empties_the_find_field()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(ChapterPath);
        Settle(component);

        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").InputAsync(new ChangeEventArgs { Value = "nothing by this name" }));
        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").ChangeAsync(new ChangeEventArgs { Value = "nothing by this name" }));
        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" }));

        component.WaitForAssertion(() =>
            Assert.Equal(string.Empty, component.Find("[data-testid='arc42-surface-find'] input").GetAttribute("value")));
    }

    /// <summary>A views map that still names a chapter since renamed: its line is
    /// offered, and pressing it leaves the picture up rather than showing whichever
    /// chapter was selected under the other one's name.</summary>
    [Fact]
    public async Task A_chapter_the_views_map_names_but_the_folder_lacks_leaves_the_picture_up()
    {
        const string Stale = """
            {
              "views": {
                "containers-backlog": [".arc42/06-renamed-away.md"]
              }
            }
            """;

        await using var harness = CreateHarness(references: Stale);
        var component = harness.Render(null);
        Settle(component);

        await component.FindAll("[data-testid='arc42-surface-view']").Single(view => view.GetAttribute("data-view") == "containers-backlog").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll(Documenting)));

        await component.Find(Documenting).ClickAsync(new());

        Assert.Empty(component.FindAll("[data-testid='arc42-document']"));
        Assert.Equal("containers-backlog", component.Find("[data-testid='c4-zoom-key']").TextContent);
        Assert.Equal("Containers", OpenLine(component));
    }

    // ---- a record's state, from the subject store (local ADRs 0089 §12 and 0090 §2) ----

    private const string DebtPath = ".arc42/tdr/0001-debt.md";

    [Fact]
    public async Task A_stored_state_wins_over_the_record_file_and_the_file_stands_where_nothing_is_stored()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        await using var harness = CreateHarness(subjects: subjects);
        var catalog = await harness.Context.Services.GetRequiredService<Arc42DevbookStore>().LoadAsync(harness.RepositoryAlias);
        var c4 = await harness.Context.Services.GetRequiredService<C4DevbookStore>().LoadAsync(harness.RepositoryAlias);

        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Debt(DebtPath), "resolved", "test").IsRefused);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Decision(".arc42/adr/0006-schema.md", 12), "decided", "test").IsRefused);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Decision(".arc42/adr/0003-store.md", 7), "proposed", "test").IsRefused);

        var states = C4RecordStates.From(subjects.List(harness.RepositoryAlias));
        var stated = states.Apply(catalog);

        // The debt record: the store's rung, beside the file's severity.
        Assert.Equal("High · resolved", Assert.Single(Arc42Surface.Debt(stated)).Note);

        // The decisions: 0006's file says proposed and the store says decided; 0003's
        // file says nothing and the store says proposed; 0005 has nothing stored.
        var decisions = Arc42Surface.Decisions(stated);
        Assert.False(decisions.Single(record => record.Number == "0006").Proposed);
        Assert.True(decisions.Single(record => record.Number == "0003").Proposed);
        Assert.False(decisions.Single(record => record.Number == "0005").Proposed);

        // The record panel and the inspector read the same.
        var placement = C4RecordPlacement.For(stated, c4, states.Apply(stated.Documents.Single(document => document.Path.EndsWith("0001-debt.md", StringComparison.Ordinal))));
        Assert.Equal(DevbookDebtLifecycle.Resolved, placement!.Lifecycle);

        var debt = Assert.Single(C4ElementInspection.For(c4, c4.Workspaces[0], catalog.Documents, "backlog.mobile", states).Debt);
        Assert.Equal("resolved", debt.Lifecycle);
        Assert.False(debt.OpenDebt);

        // Nothing stored: the files stand.
        Assert.Equal("High · planned", Assert.Single(Arc42Surface.Debt(C4RecordStates.None.Apply(catalog))).Note);
        Assert.True(Arc42Surface.Decisions(C4RecordStates.None.Apply(catalog)).Single(record => record.Number == "0006").Proposed);
        Assert.Equal("planned", Assert.Single(C4ElementInspection.For(c4, c4.Workspaces[0], catalog.Documents, "backlog.mobile").Debt).Lifecycle);
    }

    /// <summary>A folder Settings points elsewhere keeps the store's keys on the path the
    /// header files them under — the on-disk one — while the surface classifies in the
    /// conventional spelling: the stored states still reach the decision log, its
    /// filter and the debt rung, and an opened record still gets its panel.</summary>
    [Theory]
    [InlineData("defaults/arc42")]
    [InlineData("docs/arch")]
    public async Task A_stored_state_reaches_the_surface_and_a_record_opens_its_panel_in_an_overridden_folder(string folder)
    {
        var subjects = new SessionDevbookSubjectStateStore();
        await using var harness = CreateHarness(subjects: subjects, folder: folder);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Debt($"{folder}/tdr/0001-debt.md"), "resolved", "test").IsRefused);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Decision($"{folder}/adr/0003-store.md", 7), "proposed", "test").IsRefused);

        var component = harness.Render(null);
        Settle(component);

        // 0006's file says proposed; 0003's stored state says so too.
        component.WaitForAssertion(() => Assert.Equal("Decisions, 3 · 2 proposed", DecisionsLabel(component)));

        await component.Find("[data-testid='arc42-surface-debt']").ClickAsync(new());
        component.WaitForAssertion(() =>
            Assert.Equal("High · resolved", component.Find($"{DebtRecords} [data-testid='arc42-surface-record-note']").TextContent));

        await component.Find("[data-testid='arc42-surface-decisions']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-decision-filter']")));
        Assert.EndsWith("2", component.Find("[data-testid='arc42-surface-decision-filter-proposed']").TextContent.Trim(), StringComparison.Ordinal);

        await component.FindAll(DecisionRecords).Single(record => record.TextContent.Contains("0005", StringComparison.Ordinal)).ClickAsync(new());
        component.WaitForAssertion(() =>
        {
            Assert.Contains("The replica decision.", component.Find("[data-testid='arc42-document']").TextContent, StringComparison.Ordinal);
            Assert.Single(component.FindAll("[data-testid='arc42-record-model']"));
        });
    }

    [Fact]
    public async Task A_state_set_in_the_store_redraws_the_surface_without_a_reload()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        await using var harness = CreateHarness(subjects: subjects, status: true);
        var component = harness.Render(DebtPath);
        Settle(component);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Planned", component.Find("[data-testid='arc42-record-lifecycle'] [aria-current='step']").TextContent);
            Assert.Equal("High · planned", component.Find($"{DebtRecords} [data-testid='arc42-surface-record-note']").TextContent);
        });

        // Set the way the header's pick, a tool call over MCP or replication sets it:
        // through the store, which tells the panel it changed.
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Debt(DebtPath), "in-progress", "test").IsRefused);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("In progress", component.Find("[data-testid='arc42-record-lifecycle'] [aria-current='step']").TextContent);
            Assert.Equal("High · in progress", component.Find($"{DebtRecords} [data-testid='arc42-surface-record-note']").TextContent);
        });
    }

    /// <summary>The inspector and the decision log read the store too, and redraw when
    /// it changes: the selected element's debt rung, and a decision the store says is
    /// proposed counted as proposed.</summary>
    [Fact]
    public async Task The_inspector_and_the_decision_log_redraw_from_the_store()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        await using var harness = CreateHarness(subjects: subjects, status: true);
        var component = harness.Render(null);
        Settle(component);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='arc42-surface-decisions']")));

        // Found and typed into in one dispatch: the surface is still settling, and a
        // render between the two would leave the handler stale.
        await component.InvokeAsync(() => component.Find("[data-testid='arc42-surface-find'] input").InputAsync(new ChangeEventArgs { Value = "Mobile" }));
        await component.InvokeAsync(() => component.FindAll("[role='option']").First(candidate => candidate.TextContent.Contains("Mobile App", StringComparison.Ordinal)).ClickAsync(new()));

        component.WaitForAssertion(() =>
        {
            // Debt on the selected element is drawn as its card: the severity, and the rung.
            Assert.Equal("Severity High", component.Find("[data-testid='c4-inspector-debt-severity']").TextContent.Trim());
            Assert.Equal("Planned", component.Find("[data-testid='c4-inspector-debt-lifecycle'] [aria-current='step']").TextContent.Trim());
            Assert.Equal("Decisions, 3 · 1 proposed", DecisionsLabel(component));
        });

        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Debt(DebtPath), "resolved", "test").IsRefused);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Decision(".arc42/adr/0005-replica.md", 3), "proposed", "test").IsRefused);

        component.WaitForAssertion(() =>
        {
            // Debt on the selected element is drawn as its card: the severity, and the rung.
            Assert.Equal("Severity High", component.Find("[data-testid='c4-inspector-debt-severity']").TextContent.Trim());
            Assert.Equal("Resolved", component.Find("[data-testid='c4-inspector-debt-lifecycle'] [aria-current='step']").TextContent.Trim());
            Assert.Equal("Decisions, 3 · 2 proposed", DecisionsLabel(component));
        });
    }

    /// <summary>With the status display off nothing of a subject's state is drawn
    /// (local ADR 0089 §12), so the surface reads the record files as it did.</summary>
    [Fact]
    public async Task With_the_status_display_off_the_surface_reads_the_record_files()
    {
        var subjects = new SessionDevbookSubjectStateStore();
        await using var harness = CreateHarness(subjects: subjects, status: false);
        Assert.False(subjects.SetState(harness.RepositoryAlias, DevbookSubject.Debt(DebtPath), "resolved", "test").IsRefused);

        var component = harness.Render(DebtPath);
        Settle(component);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Planned", component.Find("[data-testid='arc42-record-lifecycle'] [aria-current='step']").TextContent);
            Assert.Equal("High · planned", component.Find($"{DebtRecords} [data-testid='arc42-surface-record-note']").TextContent);
        });
    }

    // ---- the harness ------------------------------------------------------------

    /// <summary>The tree's groups, in order, whatever is open.</summary>
    private static readonly string[] Groups = ["C4 views", "arc42"];

    private static AngleSharp.Dom.IElement Chapter(IRenderedComponent<Arc42DevbookPanel> component, string number) =>
        component.FindAll("[data-testid='arc42-surface-chapter']").Single(line => line.QuerySelector(".arc42-surface-nav__number")?.TextContent.Trim() == number);

    private const string DecisionRecords = "[data-testid='arc42-surface-decision-log'] [data-testid='arc42-surface-record']";

    private const string BuildingBlocks = "[data-testid='arc42-surface-building-block-list']";

    // ---- reads that overlap ------------------------------------------------------

    private const string LinkedRecordPath = ".arc42/adr/0005-replica.md";

    private const string LinkedRecord = "An Azure-hosted replica carries sync 0005";

    /// <summary>Chapter 05 with a diagram of its own, which makes it the chapter the panel
    /// falls back on when nothing is named.</summary>
    private static readonly Dictionary<string, string> DiagramChapter = new()
    {
        ["05-building-block-view.md"] = "# 05. Building Block View\n\n```mermaid\nflowchart LR\n  a --> b\n```\n"
    };

    [Fact]
    public async Task A_named_record_stays_open_when_a_second_first_read_lands_after_it()
    {
        await using var harness = CreateHarness(extra: DiagramChapter);
        var folders = HoldingFolderSource.Install(harness.Context);

        var component = harness.Render(LinkedRecordPath);
        var secondPass = component.InvokeAsync(() => component.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(Arc42DevbookPanel.RepositoryAlias)] = harness.RepositoryAlias,
            [nameof(Arc42DevbookPanel.SelectedPath)] = LinkedRecordPath
        })));
        Assert.Equal(2, folders.HeldReads);

        folders.LetFirstReadGo();
        component.WaitForAssertion(() => Assert.Equal(LinkedRecord, OpenLine(component)));

        folders.LetEveryReadGo();
        await secondPass.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(LinkedRecord, OpenLine(component));
    }

    [Fact]
    public async Task A_named_record_stays_open_when_the_folder_changes_during_the_first_read()
    {
        await using var harness = CreateHarness(extra: DiagramChapter);
        var folders = HoldingFolderSource.Install(harness.Context);

        var component = harness.Render(LinkedRecordPath);
        var refreshed = folders.ChangeAsync();
        Assert.True(folders.HeldReads > 1, "The change started no read.");

        folders.LetFirstReadGo();
        component.WaitForAssertion(() => Assert.Equal(LinkedRecord, OpenLine(component)));

        folders.LetEveryReadGo();
        await refreshed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(LinkedRecord, OpenLine(component));
    }

    [Fact]
    public async Task A_chapter_opened_while_a_folder_change_is_read_stays_open()
    {
        await using var harness = CreateHarness();
        var folders = HoldingFolderSource.Install(harness.Context);
        var component = harness.Render(LinkedRecordPath);
        folders.LetFirstReadGo();
        component.WaitForAssertion(() => Assert.Contains("The replica decision.", component.Markup, StringComparison.Ordinal));

        folders.HoldReads();
        var refreshed = folders.ChangeAsync();
        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, harness.RepositoryAlias)
            .Add(panel => panel.SelectedPath, ".arc42/01-introduction.md"));
        component.WaitForAssertion(() => Assert.Equal("Introduction and Goals 01", OpenLine(component)));
        Assert.False(refreshed.IsCompleted);

        folders.LetEveryReadGo();
        await refreshed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal("Introduction and Goals 01", OpenLine(component));
    }

    [Fact]
    public async Task A_named_record_stays_open_under_another_alias_of_the_same_clone()
    {
        await using var harness = CreateHarness(extra: DiagramChapter);
        var second = AddAliasOfTheSameClone(harness);
        var component = harness.Render(LinkedRecordPath);
        Settle(component);
        component.WaitForAssertion(() => Assert.Equal(LinkedRecord, OpenLine(component)));

        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, second)
            .Add(panel => panel.SelectedPath, LinkedRecordPath));
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal(LinkedRecord, OpenLine(component)));
    }

    [Fact]
    public async Task A_chapter_kept_under_another_alias_has_that_repositorys_remarks_and_edit_permission()
    {
        await using var harness = CreateHarness();
        var remarks = new SessionDevbookAnnotationStore();
        harness.Context.Services.AddSingleton<IDevbookAnnotationStore>(remarks);
        var second = AddAliasOfTheSameClone(harness, archived: true);
        remarks.Edit(remarks.Add(harness.RepositoryAlias, DecisionLogPath, 0, "someone").Id, "Said in the first repository.");
        var component = harness.Render(DecisionLogPath);
        component.WaitForAssertion(() => Assert.Contains("Said in the first repository.", component.Markup, StringComparison.Ordinal));
        Assert.Single(component.FindAll(EditButton));

        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, second)
            .Add(panel => panel.SelectedPath, DecisionLogPath));
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal("Architecture Decisions 09", OpenLine(component)));
        Assert.DoesNotContain("Said in the first repository.", component.Markup, StringComparison.Ordinal);
        Assert.Empty(component.FindAll(EditButton));
    }

    /// <summary>The clock stands still, so only the closing editor can save the text, and the
    /// new alias's folder is not read before it has.</summary>
    [Fact]
    public async Task A_chapter_being_edited_is_saved_and_let_go_under_another_alias()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        var folders = HoldingFolderSource.Install(harness.Context);
        var second = AddAliasOfTheSameClone(harness);
        var file = Path.Combine(_temps[^1].Path, DecisionLogPath);
        var component = harness.Render(DecisionLogPath);
        folders.LetFirstReadGo();
        component.WaitForAssertion(() => Assert.Single(component.FindAll(EditButton)));
        await component.InvokeAsync(() => component.Find(EditButton).ClickAsync(new MouseEventArgs()));
        component.WaitForElement("[data-testid='devbook-chapter-surface'] textarea").Input("# 09. Architecture Decisions\n\nTyped just now.\n");

        folders.HoldReads();
        component.Render(parameters => parameters
            .Add(panel => panel.RepositoryAlias, second)
            .Add(panel => panel.SelectedPath, DecisionLogPath));
        await Polling.WaitUntilAsync(() => Task.FromResult(ReadWhileSaved(file).Contains("Typed just now.", StringComparison.Ordinal)));
        folders.LetEveryReadGo();
        Settle(component);

        component.WaitForAssertion(() => Assert.Equal("Introduction and Goals 01", OpenLine(component)));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
    }

    /// <summary>The file's text, or nothing at the moment it is being replaced. Opened so that
    /// the read never keeps the save from replacing it.</summary>
    private static string ReadWhileSaved(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException)
        {
            return string.Empty;
        }
    }

    private const string DecisionLogPath = ".arc42/09-architecture-decisions.md";

    private const string EditButton = "[data-testid='arc42-chapter-file-edit']";

    /// <summary>Registers a second repository on the harness's own clone.</summary>
    /// <returns>Its alias.</returns>
    private static string AddAliasOfTheSameClone(Harness harness, bool archived = false)
    {
        var gitHub = harness.Context.Services.Select(descriptor => descriptor.ImplementationInstance).OfType<GitHubSettingsStore>().Single();
        var first = Assert.Single(gitHub.Current.Repositories);
        var second = Assert.Single(GitHubSettings.ParseText("mirror = JSdotNet/Mirror").Item1) with
        {
            CloneDirectory = first.CloneDirectory,
            DevbookFolders = first.DevbookFolders,
            Archived = archived
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([first, second]).Value);
        return second.Alias;
    }

    /// <summary>The numbers down the chapter list: the chapters, and a fold standing in
    /// for a chapter the folder does not have.</summary>
    private static string[] Slots(IRenderedComponent<Arc42DevbookPanel> component) =>
    [
        .. component.FindAll("[data-testid='arc42-surface-documents'] .arc42-surface-nav__number")
            .Where(number => number.Closest(".arc42-surface-nav__region") is null)
            .Select(number => number.TextContent.Trim())
    ];

    private const string DebtRecords = "[data-testid='arc42-surface-debt-log'] [data-testid='arc42-surface-record']";

    /// <summary>The chapter lines marked as documenting the view the zoom is at.</summary>
    private const string Documenting = "[data-testid='arc42-surface-chapter'][data-documents]";

    private static string[] NavGroups(IRenderedComponent<Arc42DevbookPanel> component) =>
    [
        .. component.FindAll("[data-testid='arc42-surface-nav'] > .arc42-surface-nav__group h2")
            .Select(heading => heading.TextContent.Trim())
    ];

    private const string FootnotedRecord = """
        # ADR 0007: Notes

        One file holds it.[^1]

        ## Why

        - One copy.[^2]

        ## Rejected

        - Two files.[^1]

        ## History

        | Date | Change | Why |
        | --- | --- | --- |
        | 2026-12-16 | One file. | Simple. |

        [^1]: The first note.
        [^2]: The second note.
        """;

    /// <summary>The notes stand under the parts, outside every fold, so no mark leads into a
    /// closed one; and they are no part of the section the file happens to end on.</summary>
    [Fact]
    public async Task A_decision_records_footnotes_are_drawn_under_its_parts()
    {
        await using var harness = CreateHarness(extra: new Dictionary<string, string> { ["adr/0007-notes.md"] = FootnotedRecord });

        var component = harness.Render(".arc42/adr/0007-notes.md");

        component.WaitForAssertion(() =>
        {
            var record = component.Find("[data-testid='decision-record']");
            Assert.Equal(["fn-1", "fn-2"], record.QuerySelectorAll(".md-footnotes li").Select(note => note.Id));
            Assert.Null(record.QuerySelector(".md-footnotes")!.Closest("[hidden]"));
            Assert.Contains("The second note.", record.QuerySelector("#fn-2")!.TextContent, StringComparison.Ordinal);
            Assert.Equal("#fn-2", record.QuerySelector("[data-testid='decision-record-why-text'] .md-fnref a")!.GetAttribute("href"));
        });
    }

    /// <summary>Two passes of the first read overlap a folder that comes back: the second finds the
    /// chapters, and the model still as the first pass left it, unread.</summary>
    [Fact]
    public async Task A_requested_view_opens_once_the_model_is_read_though_the_chapters_were_read_before_it()
    {
        await using var harness = CreateHarness();
        var registered = harness.Context.Services.Last(service => service.ServiceType == typeof(IDevbookFolderSource));
        var folder = new ReturningFolderSource((IDevbookFolderSource)registered.ImplementationInstance!);
        harness.Context.Services.AddSingleton<IDevbookFolderSource>(folder);
        var asked = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(Arc42DevbookPanel.RepositoryAlias)] = harness.RepositoryAlias,
            [nameof(Arc42DevbookPanel.SelectedC4View)] = ".arc42/workspace.dsl#containers-backlog"
        });

        var component = harness.Context.Render<Arc42DevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, harness.RepositoryAlias)
            .Add(panel => panel.SelectedC4View, ".arc42/workspace.dsl#containers-backlog"));
        var secondPass = component.InvokeAsync(() => component.Instance.SetParametersAsync(asked));
        Assert.Equal(2, folder.Held);

        folder.LetGo(0);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-empty")));
        folder.IsThere = true;
        folder.LetGo(1);
        await secondPass.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        folder.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Equal("containers-backlog", component.FindComponent<C4ZoomExplorer>().Instance.ViewKey));
    }

    /// <summary>A refresh of the repository on screen that lands after the reader moved on is
    /// dropped, and must not answer the view asked for in the next one.</summary>
    [Fact]
    public async Task A_view_requested_with_a_move_to_another_repository_waits_for_that_repositorys_model()
    {
        await using var harness = CreateHarness();
        var other = AddRepositoryWithItsOwnView(harness);
        var registered = harness.Context.Services.Last(service => service.ServiceType == typeof(IDevbookFolderSource));
        var folder = new ReturningFolderSource((IDevbookFolderSource)registered.ImplementationInstance!) { IsThere = true, Holds = 0 };
        harness.Context.Services.AddSingleton<IDevbookFolderSource>(folder);
        var component = harness.Render(null);
        component.WaitForAssertion(() => Assert.Equal("context-backlog", component.FindComponent<C4ZoomExplorer>().Instance.ViewKey));

        // The panel hears one change from both its stores and refreshes for each.
        folder.Holds = 3;
        folder.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Equal(2, folder.Held));
        var move = component.InvokeAsync(() => component.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(Arc42DevbookPanel.RepositoryAlias)] = other,
            [nameof(Arc42DevbookPanel.SelectedC4View)] = ".arc42/workspace.dsl#containers-other"
        })));
        component.WaitForAssertion(() => Assert.Equal(3, folder.Held));

        // A dropped refresh ends in a render, which says it is over.
        var renders = component.RenderCount;
        folder.LetGo(0);
        component.WaitForAssertion(() => Assert.True(component.RenderCount > renders));
        folder.LetGo(1);
        folder.LetGo(2);
        await move.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        component.WaitForAssertion(() => Assert.Equal("containers-other", component.FindComponent<C4ZoomExplorer>().Instance.ViewKey));
    }

    /// <summary>A second repository whose container view has a key the first one lacks; its alias.</summary>
    private string AddRepositoryWithItsOwnView(Harness harness)
    {
        var temp = new TemporaryDirectory("backlog-arc42-surface-tests");
        _temps.Add(temp);
        Directory.CreateDirectory(Path.Combine(temp.Path, ".arc42"));
        File.WriteAllText(Path.Combine(temp.Path, ".arc42", C4DevbookStore.WorkspaceFile), Workspace.Replace("containers-backlog", "containers-other", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(temp.Path, ".arc42", "01-introduction.md"), "# 01. Introduction and Goals\n\nOther goals.\n");

        var gitHub = (GitHubSettingsStore)harness.Context.Services.Last(service => service.ServiceType == typeof(GitHubSettingsStore)).ImplementationInstance!;
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Other");
        Assert.Empty(errors);
        var first = Assert.Single(gitHub.Current.Repositories);
        var second = repositories[0] with
        {
            CloneDirectory = temp.Path,
            DevbookFolders = [.. first.DevbookFolders.Select(setting => setting.Key == ".arc42" ? setting with { Path = Path.Combine(temp.Path, ".arc42") } : setting)]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([first, second]).Value);
        return second.Alias;
    }

    /// <summary>A folder that is not there until the test says so, and whose first
    /// <see cref="Holds"/> content reads wait to be let go.</summary>
    // Differs from StubFolderSource: wraps the real source, so what comes back is read from disk.
    private sealed class ReturningFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
    {
        private readonly List<TaskCompletionSource> _held = [];

        public bool IsThere { get; set; }

        public int Holds { get; set; } = 2;

        public int Held => _held.Count;

        public void LetGo(int read) => _held[read].SetResult();

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) =>
            IsThere ? inner.Resolve(key, repositoryAlias) : DevbookFolderLocation.Unavailable(key, "Not there yet.");

        public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public async Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default)
        {
            if (_held.Count < Holds)
            {
                var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _held.Add(read);
                await read.Task.WaitAsync(cancellationToken);
            }

            return Resolve(key, repositoryAlias);
        }
    }

    private static string? DecisionsLabel(IRenderedComponent<Arc42DevbookPanel> component) =>
        component.Find("[data-testid='arc42-surface-decisions']").GetAttribute("aria-label");

    private static string? Expanded(IRenderedComponent<Arc42DevbookPanel> component, string testId) =>
        component.Find($"[data-testid='{testId}']").GetAttribute("aria-expanded");

    /// <summary>The left navigation's open line — a view, a chapter or a record — as
    /// its label reads, without the count or tag beside it.</summary>
    private static string OpenLine(IRenderedComponent<Arc42DevbookPanel> component) =>
        component.Find("[data-testid='arc42-surface-nav'] [aria-current='page'] .arc42-surface-nav__label").TextContent.Trim()
        + (component.Find("[data-testid='arc42-surface-nav'] [aria-current='page']").QuerySelector(".arc42-surface-nav__number")?.TextContent is { } number ? " " + number : string.Empty);

    private static void Settle(IRenderedComponent<Arc42DevbookPanel> component) =>
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='arc42-loading']"));
            Assert.True(component.FindAll("[data-testid='arc42-surface-nav']").Count > 0 || component.FindAll("[data-testid='arc42-surface']").Count == 0);
        });

    private const string Workspace = """
        workspace "Test Backlog" "A workspace for the surface" {
            !identifiers hierarchical
            model {
                me = person "ME" "The owner"
                backlog = softwareSystem "Prompt Backlog" "The system" {
                    desktop = container "Desktop App" "Windows client" ".NET MAUI"
                    mobile = container "Mobile App" "Capture" ".NET MAUI"
                    cloud = container "Cloud Service" "Sync" "ASP.NET Core"
                    cloudDb = container "Cloud Database" "Replica" "Cosmos DB" "Database"
                    store = container "Local Task Store" "Canonical" "SQLite" "Database"
                }
                me -> backlog.desktop "Captures work"
                backlog.desktop -> backlog.cloud "Syncs"
                backlog.mobile -> backlog.cloud "Syncs"
                backlog.cloud -> backlog.cloudDb "Stores"
                backlog.desktop -> backlog.store "Reads and writes"
            }
            views {
                systemContext backlog "context-backlog" "System Context" { include * }
                container backlog "containers-backlog" "Container Diagram" { include * }
            }
        }
        """;

    private const string References = """
        {
          "views": {
            "containers-backlog": [".arc42/05-building-block-view.md#container-view"]
          }
        }
        """;

    private async Task<(Arc42DevbookCatalog Catalog, C4Catalog C4)> LoadAsync(string references = References, IReadOnlyDictionary<string, string>? extra = null, bool records = true)
    {
        await using var harness = CreateHarness(references: references, extra: extra, records: records);
        var store = harness.Context.Services.GetRequiredService<Arc42DevbookStore>();
        var c4 = harness.Context.Services.GetRequiredService<C4DevbookStore>();
        return (await store.LoadAsync(harness.RepositoryAlias), await c4.LoadAsync(harness.RepositoryAlias));
    }

    /// <param name="extra">More files of the folder, by their path under it.</param>
    /// <param name="records">False leaves out the numbered ADRs and the guideline.</param>
    /// <param name="without">Files of the folder to leave out, by their path under it.</param>
    /// <param name="folder">Where the folder sits in the repository: the conventional
    /// <c>.arc42</c>, or a path Settings points arc42 at, as the person types it.</param>
    private Harness CreateHarness(string references = References, bool embed = false, IDevbookSubjectStateStore? subjects = null, bool? status = null, IReadOnlyDictionary<string, string>? extra = null, bool records = true, string folder = ".arc42", string workspace = Workspace, IReadOnlyList<string>? without = null)
    {
        var temp = new TemporaryDirectory("backlog-arc42-surface-tests");
        _temps.Add(temp);
        var root = temp.Path;

        var arc42 = Path.Combine(root, folder.Replace('/', Path.DirectorySeparatorChar));
        var configured = folder == ".arc42" ? arc42 : folder;
        Directory.CreateDirectory(Path.Combine(arc42, "adr", "guidelines"));
        Directory.CreateDirectory(Path.Combine(arc42, "tdr"));
        Directory.CreateDirectory(Path.Combine(arc42, C4DevbookStore.ReferenceDirectory));

        void Write(string relative, string text)
        {
            var file = Path.Combine(arc42, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        Write(C4DevbookStore.WorkspaceFile, workspace);
        Write($"{C4DevbookStore.ReferenceDirectory}/{C4DevbookStore.ReferenceFile}", references);
        Write("01-introduction.md", "# 01. Introduction and Goals\n\nGoals.\n");
        Write("05-building-block-view.md",
            "# 05. Building Block View\n\n```meta\nrelated: [\".arc42/adr/0005-replica.md\"]\n```\n\nThe static decomposition.\n\n## Container View\n\nThe containers.\n"
            + (embed ? "\n![Container Diagram](c4:containers-backlog)\n" : string.Empty));
        Write("09-architecture-decisions.md", "# 09. Architecture Decisions\n\nThe decision log.\n");
        Write("11-risks-and-technical-debt.md", "# 11. Risks and Technical Debt\n\nThe risks.\n");
        if (records)
        {
            Write("adr/guidelines/0004-guide.md", "# ADR 0004: A guideline adopted from elsewhere\n\nThe guideline.\n");
            Write("adr/0003-store.md", "# ADR 0003: SQLite is the canonical store\n\nThe store decision.\n");
            Write("adr/0005-replica.md",
                "# ADR 0005: An Azure-hosted replica carries sync\n\n```meta\nc4: [backlog.cloud, backlog.cloudDb]\n```\n\nThe replica decision.\n");
            Write("adr/0006-schema.md",
                "# ADR 0006: Additive schema bootstrapping\n\n```meta\nstatus: proposed\nrelated: [\".arc42/05-building-block-view.md\"]\n```\n\nThe schema decision.\n");
        }

        foreach (var (relative, text) in extra ?? new Dictionary<string, string>()) Write(relative, text);
        Write("tdr/0001-debt.md",
            "# TDR 0001: The mobile app has no offline queue\n\n```meta\nstatus: planned\nseverity: high\nc4: [backlog.mobile]\n```\n\nThe debt.\n");

        foreach (var relative in without ?? []) File.Delete(Path.Combine(arc42, relative));

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        if (status is { } shown) Assert.Null(features.SetEnabled(DevbookFeatures.Status, shown));

        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = repositories[0] with
        {
            CloneDirectory = root,
            DevbookFolders =
            [
                .. DevbookFolderSetting.Defaults().Select(setting =>
                    string.Equals(setting.Key, ".arc42", StringComparison.OrdinalIgnoreCase)
                        ? setting with { Path = configured }
                        : setting)
            ]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.JSInterop.Setup<bool>("backlogC4Zoom.attach", _ => true).SetResult(true);

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<C4DevbookStore>();
        if (subjects is not null) context.Services.AddSingleton(subjects);

        // The status display is a Devbook switch; a host that composes no scope shows
        // it, so a test that turns it either way composes one.
        if (status is not null) context.Services.AddSingleton<DevbookScope>();

        return new Harness(context, repository.Alias);
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias) : IAsyncDisposable
    {
        public IRenderedComponent<Arc42DevbookPanel> Render(string? selectedPath, List<DevbookChapterLink>? asked = null) =>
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

    /// <summary>Holds the first content read of every load until the test lets it go, in the
    /// order they were asked for. It holds from the start.</summary>
    // Differs from StubFolderSource: wraps another source and holds its content reads one by one.
    private sealed class HoldingFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
    {
        private readonly List<TaskCompletionSource> _held = [];
        private bool _holding = true;

        public static HoldingFolderSource Install(BunitContext context)
        {
            var registered = context.Services.Last(descriptor => descriptor.ServiceType == typeof(IDevbookFolderSource));
            var source = new HoldingFolderSource((IDevbookFolderSource)registered.ImplementationInstance!);
            context.Services.AddSingleton<IDevbookFolderSource>(source);
            return source;
        }

        public int HeldReads => _held.Count;

        /// <summary>The first read goes on, and no later read is held.</summary>
        public void LetFirstReadGo()
        {
            _holding = false;
            _held[0].TrySetResult();
        }

        public void HoldReads() => _holding = true;

        public void LetEveryReadGo()
        {
            _holding = false;
            foreach (var read in _held) read.TrySetResult();
        }

        /// <summary>Announces a change; done once every handler of it has run to its end.</summary>
        public Task ChangeAsync()
        {
            var handlers = new AsyncVoidHandlers();
            var before = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(handlers);
            try
            {
                NotifyContentChanged();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }

            return handlers.AllRaisedAsync();
        }

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public async Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default)
        {
            if (_holding)
            {
                var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _held.Add(read);
                await read.Task.WaitAsync(cancellationToken);
            }

            return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
        }
    }

    /// <summary>Follows the <c>async void</c> handlers started under it: they hand back no task,
    /// and report their start and end to the context they were started on.</summary>
    private sealed class AsyncVoidHandlers : SynchronizationContext
    {
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // One for the raise itself, so a handler that ends at once does not end the wait.
        private int _running = 1;

        public Task AllRaisedAsync()
        {
            OperationCompleted();
            return _done.Task;
        }

        public override void OperationStarted() => Interlocked.Increment(ref _running);

        public override void OperationCompleted()
        {
            if (Interlocked.Decrement(ref _running) == 0) _done.TrySetResult();
        }
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }
}
