using Backlog.Desktop.UI.Devbook;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A review folder in the Devbook pane (local ADR 0077 §2–§3): one tab per folder
/// the registry lists, after the section tabs, opening onto a read-only panel
/// whose records in adr/ and tdr/ carry their state (local ADR 0044 §5).
/// </summary>
public sealed class ReviewFolderDevbookTests : IDisposable
{
    private const string DebtRecord = "defaults/tdr/0001-sync-lag.md";
    private const string DecisionRecord = "defaults/adr/0001-use-sqlite.md";

    private readonly List<TemporaryDirectory> _temps = [];

    // --- the tab and the menu ----------------------------------------------------

    [Fact]
    public void A_review_folder_is_a_tab_after_the_section_tabs()
    {
        var (gitHub, settings, root) = Repository();
        var scope = new DevbookScope(gitHub, new DevbookFolderSource(gitHub, settings), Features(root));

        var areas = scope.VisibleAreas("backlog");

        Assert.Equal(new DevbookArea("review/defaults", "defaults"), areas[^1]);
        Assert.All(areas.SkipLast(1), area => Assert.False(DevbookTabKeys.IsReviewTabKey(area.Key)));
        Assert.Contains("backlog", scope.DevbookRepositoryAliases());
    }

    [Fact]
    public async Task The_menu_lists_a_review_folder_after_the_sections_with_paths_inside_it()
    {
        var (gitHub, settings, _) = Repository();
        var menu = new DevbookMenu(new DevbookFolderSource(gitHub, settings));

        var tree = await menu.LoadAsync(["design", "review/defaults"], "backlog", TestContext.Current.CancellationToken);

        Assert.Equal(["design", "review/defaults"], tree.Roots.Select(node => node.AreaKey));
        var review = tree.Roots[^1];
        Assert.True(review.Available);
        Assert.Equal("defaults", review.Label);
        Assert.Contains(review.Children, node => node.Kind == DevbookMenuNodeKind.File && node.Path == "guide.md");
        Assert.DoesNotContain(review.Children, node => node.Path.StartsWith('.'));
        var tdr = Assert.Single(review.Children, node => node.Kind == DevbookMenuNodeKind.Folder && node.Path == "tdr");
        Assert.Contains(tdr.Children, node => node.Path == "tdr/0001-sync-lag.md");
    }

    // --- the panel ----------------------------------------------------------------

    /// <summary>A clone with Edit switched on still offers no Edit: a review
    /// folder is read-only by decision, not by source.</summary>
    [Fact]
    public void The_panel_reads_the_file_and_offers_no_edit_even_on_an_editable_clone()
    {
        using var context = Panel(out _);

        var component = Render(context, "guide.md");

        component.WaitForAssertion(() => Assert.Contains("How the defaults are read.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='review-folder-file-edit']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-chapter-surface']"));
    }

    [Fact]
    public void The_panel_keeps_a_remark_under_the_files_repository_path()
    {
        using var context = Panel(out _);
        var annotations = new SessionDevbookAnnotationStore();
        context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);

        var component = Render(context, "guide.md");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));

        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());

        component.WaitForAssertion(() => Assert.Single(annotations.List("backlog", "defaults/guide.md")));
    }

    [Fact]
    public void A_debt_record_in_a_review_folder_takes_its_state_keyed_by_its_repository_path()
    {
        using var context = Panel(out var subjects);

        var component = Render(context, "tdr/0001-sync-lag.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");

        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get("backlog", DevbookSubject.Debt(DebtRecord))?.State));
    }

    [Fact]
    public void A_decision_record_in_a_review_folder_shows_its_state_and_offers_none()
    {
        using var context = Panel(out var subjects);
        var at = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var decision = DevbookSubject.Decision(DecisionRecord, 42);
        subjects.Apply(new DevbookSubjectState(DevbookSubject.IdFor("backlog", decision), "backlog", decision, "accepted", "someone", at, null, null, at));

        var component = Render(context, "adr/0001-use-sqlite.md");

        component.WaitForAssertion(() => Assert.Equal("accepted", component.Find("[data-testid='devbook-subject-state']").TextContent.Trim()));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    /// <summary>Archived (local ADR 0029 §4): the file reads, and neither a remark
    /// nor a state is offered.</summary>
    [Fact]
    public void An_archived_repository_withdraws_remarks_and_state()
    {
        using var context = Panel(out _, archived: true);

        var component = Render(context, "tdr/0001-sync-lag.md");

        component.WaitForAssertion(() => Assert.Contains("The deployed service lags.", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid^='markdown-comment-']"));
        Assert.Empty(component.FindAll("[data-testid='devbook-subject-state-select']"));
    }

    [Fact]
    public void A_file_outside_the_folder_is_not_read()
    {
        using var context = Panel(out _);

        var component = Render(context, "../secret.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='review-folder-empty']")));
        Assert.DoesNotContain("Not for the review folder.", component.Markup, StringComparison.Ordinal);
    }

    // --- the pane -------------------------------------------------------------------

    [Fact]
    public async Task The_pane_opens_a_review_tab_onto_the_review_folder_panel()
    {
        await using var context = Pane();

        var component = context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, "backlog"));
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[id='tab-review/defaults']")));

        await component.InvokeAsync(() => component.Find("[id='tab-review/defaults']").Click());
        component.WaitForAssertion(() => Assert.Contains(
            component.FindAll(".devbook-menu__item--file"),
            item => item.TextContent.Contains("Guide", StringComparison.OrdinalIgnoreCase)));

        await component.InvokeAsync(() => component.FindAll(".devbook-menu__item--file")
            .First(item => item.TextContent.Contains("Guide", StringComparison.OrdinalIgnoreCase))
            .Click());

        component.WaitForAssertion(() =>
        {
            Assert.Single(component.FindAll("[data-testid='review-folder-panel']"));
            Assert.Contains("How the defaults are read.", component.Find("[data-testid='review-folder-panel']").TextContent, StringComparison.Ordinal);
        });
    }

    // --- keys (local ADR 0077 §3) ------------------------------------------------------

    /// <summary>A root review folder named like a section's alias, the sections at
    /// their <c>.devbook/</c> defaults: a remark from the review tab stays on the
    /// review folder's file and never lands on the section's.</summary>
    [Theory]
    [InlineData("design", "brief.md")]
    [InlineData("arc42", "adr/0001-x.md")]
    public void A_remark_in_a_review_folder_named_like_an_alias_stays_on_its_file(string reviewFolder, string selected)
    {
        using var context = AliasPanel(reviewFolder, arc42Path: null, out _, out var annotations);

        var component = RenderIn(context, reviewFolder, selected);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='markdown-comment-0']")));
        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());

        var reviewPath = $"{reviewFolder}/{selected}";
        component.WaitForAssertion(() => Assert.Equal(reviewPath, Assert.Single(annotations.List("backlog", reviewPath)).ChapterPath));
        Assert.Empty(annotations.List("backlog", $".devbook/{reviewPath}"));
    }

    [Fact]
    public void A_debt_record_in_a_review_folder_named_design_is_its_own()
    {
        using var context = AliasPanel("design", arc42Path: null, out var subjects, out _);

        var component = RenderIn(context, "design", "tdr/0001-x.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");

        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get("backlog", DevbookSubject.Debt("design/tdr/0001-x.md"))?.State));
    }

    /// <summary>The architecture folder at <c>docs/arch</c> inside review folder
    /// <c>docs</c>: from the review tab a record keys as the section's — the remark
    /// under the section's key, the state under the arc42 panel's path.</summary>
    [Fact]
    public void A_section_inside_a_review_folder_keys_its_record_as_the_section_does()
    {
        using var context = AliasPanel("docs", arc42Path: "docs/arch", out var subjects, out var annotations);

        var component = RenderIn(context, "docs", "arch/tdr/0001-x.md");
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-subject-state-select']")));
        component.Find("[data-testid='devbook-subject-state-select'] select").Change("planned");
        component.WaitForAssertion(() => Assert.Equal("planned", subjects.Get("backlog", DevbookSubject.Debt("docs/arch/tdr/0001-x.md"))?.State));

        component.InvokeAsync(() => component.Find("[data-testid='markdown-comment-0']").Click());
        component.WaitForAssertion(() => Assert.Equal(".arc42/tdr/0001-x.md", Assert.Single(annotations.List("backlog", "docs/arch/tdr/0001-x.md")).ChapterPath));
    }

    /// <summary>ADR 0077 adds review folders independently of the sections: a
    /// repository that reads no section still has its review tabs.</summary>
    [Fact]
    public void A_review_tab_shows_when_no_section_is_configured()
    {
        var (gitHub, settings, root) = Repository(sectionEnabled: _ => false);
        var switchedOff = new DevbookScope(gitHub, new DevbookFolderSource(gitHub, settings), Features(root));

        // A source that answers no section list at all, beside the registry's
        // every-section-switched-off: both still offer the review tab.
        var noList = new DevbookScope(gitHub, new StubFolderSource([]) { ReviewFolderPaths = ["defaults"] }, Features(root));

        Assert.Equal([new DevbookArea("review/defaults", "defaults")], switchedOff.VisibleAreas("backlog"));
        Assert.Contains("backlog", switchedOff.DevbookRepositoryAliases());
        Assert.Equal([new DevbookArea("review/defaults", "defaults")], noList.VisibleAreas("backlog"));
    }

    // --- fixtures -------------------------------------------------------------------

    private static IRenderedComponent<ReviewFolderDevbookPanel> RenderIn(BunitContext context, string folder, string selected) =>
        context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, "backlog")
            .Add(panel => panel.Folder, folder)
            .Add(panel => panel.SelectedPath, selected));

    /// <summary>A clone in the devbook layout with every section at its default,
    /// plus one root review folder — or the architecture folder moved to
    /// <paramref name="arc42Path"/> — and an annotation store that canonicalizes
    /// through the folder source, as the app's does.</summary>
    private BunitContext AliasPanel(string reviewFolder, string? arc42Path, out SessionDevbookSubjectStateStore subjects, out SessionDevbookAnnotationStore annotations)
    {
        var temp = new TemporaryDirectory("review-folder-alias-tests");
        _temps.Add(temp);
        var root = temp.Path;

        foreach (var section in new[] { "arc42", "design" })
        {
            Directory.CreateDirectory(Path.Combine(root, ".devbook", section));
            File.WriteAllText(Path.Combine(root, ".devbook", section, "index.md"), "# Section\n");
        }

        Write(root, "design/brief.md", "# Brief\n\nThe review folder's brief.\n");
        Write(root, "design/tdr/0001-x.md", "# TDR 0001: X\n\nA debt.\n");
        Write(root, "arc42/adr/0001-x.md", "# ADR 0001: X\n\nA decision.\n");
        Write(root, "docs/arch/tdr/0001-x.md", "# TDR 0001: X\n\nA moved debt.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => arc42Path is not null && folder.Key == ".arc42" ? folder with { Path = arc42Path } : folder)]
        };
        Assert.Null(gitHub.SetRepositories([repository]));
        Assert.Null(gitHub.AddReviewFolder("backlog", reviewFolder));

        var folders = new DevbookFolderSource(gitHub, settings);
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        subjects = new SessionDevbookSubjectStateStore();
        annotations = new SessionDevbookAnnotationStore(folders: folders);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<IAppFeatureSettings>(Features(root));
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<IDevbookSubjectStateStore>(subjects);
        context.Services.AddSingleton<IDevbookAnnotationStore>(annotations);

        return context;
    }

    private static void Write(string root, string relativePath, string text)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static IRenderedComponent<ReviewFolderDevbookPanel> Render(BunitContext context, string selected) =>
        context.Render<ReviewFolderDevbookPanel>(parameters => parameters
            .Add(panel => panel.RepositoryAlias, "backlog")
            .Add(panel => panel.Folder, "defaults")
            .Add(panel => panel.SelectedPath, selected));

    private BunitContext Panel(out SessionDevbookSubjectStateStore subjects, bool archived = false)
    {
        var (gitHub, settings, root) = Repository(archived);
        var folders = new DevbookFolderSource(gitHub, settings);
        var features = Features(root);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        subjects = new SessionDevbookSubjectStateStore();
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<IDevbookSubjectStateStore>(subjects);

        return context;
    }

    private BunitContext Pane()
    {
        var (gitHub, settings, root) = Repository();

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(Features(root));
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddScoped<DevbookOpenChapter>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return context;
    }

    /// <summary>A clone with one section (.design) and the review folder
    /// <c>defaults</c>: a guide, a debt record, a decision record, a dot folder the
    /// menu skips — and a file beside the folder that must stay out of reach.</summary>
    private (GitHubSettingsStore GitHub, WorkspaceSettingsStore Settings, string Root) Repository(bool archived = false, Func<DevbookFolderSetting, bool>? sectionEnabled = null)
    {
        sectionEnabled ??= folder => folder.Key is ".design";

        var temp = new TemporaryDirectory("review-folder-devbook-tests");
        _temps.Add(temp);
        var root = temp.Path;

        Directory.CreateDirectory(Path.Combine(root, ".design"));
        File.WriteAllText(Path.Combine(root, ".design", "colors.md"), "# Colors\n\nPalette prose.\n");
        Directory.CreateDirectory(Path.Combine(root, "defaults", "tdr"));
        Directory.CreateDirectory(Path.Combine(root, "defaults", "adr"));
        Directory.CreateDirectory(Path.Combine(root, "defaults", ".hidden"));
        File.WriteAllText(Path.Combine(root, "defaults", "guide.md"), "# Guide\n\nHow the defaults are read.\n");
        File.WriteAllText(Path.Combine(root, "defaults", ".hidden", "skip.md"), "# Skip\n");
        File.WriteAllText(Path.Combine(root, DebtRecord), "# TDR 0001: Sync lag\n\nThe deployed service lags.\n");
        File.WriteAllText(Path.Combine(root, DecisionRecord), "# ADR 0001: Use SQLite\n\nOne file per device.\n");
        File.WriteAllText(Path.Combine(root, "secret.md"), "# Secret\n\nNot for the review folder.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        // A second repository, because the registry keeps one active.
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog\nJSdotNet/Other");
        Assert.Empty(errors);

        var repository = repositories[0] with
        {
            CloneDirectory = root,
            Archived = archived,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = sectionEnabled(folder) })]
        };
        Assert.Null(gitHub.SetRepositories([repository, repositories[1]]));
        Assert.Null(gitHub.AddReviewFolder("backlog", "defaults"));

        return (gitHub, settings, root);
    }

    /// <summary>Every switch on — Edit included, so a missing Edit is the panel's
    /// decision — and the status shown.</summary>
    private static AppFeatureSettingsStore Features(string root)
    {
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        _ = features.SetEnabled(DevbookFeatures.Status, true);
        _ = features.SetEnabled(DevbookFeatures.Editing, true);
        return features;
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }
}
