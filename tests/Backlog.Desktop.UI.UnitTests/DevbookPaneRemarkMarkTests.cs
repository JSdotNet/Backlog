using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Devbook menu marks each page that has remarks: the open count while any is open,
/// a quiet ring once all are resolved, nothing otherwise; a folder carries the mark of
/// the pages beneath it. The marks follow the store as it changes, are read on the
/// branch being read, and are never read on a render. An open count is pressed to go to
/// the first open remark.
/// </summary>
public sealed class DevbookPaneRemarkMarkTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Pages_with_open_and_with_resolved_remarks_are_marked_apart_and_a_page_without_is_not()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/glossary.md", "Which term?");
        Typed(harness, ".domain/glossary.md", "And this one?");
        Typed(harness, ".domain/vision.md", "Settled.", resolved: true);

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Equal(("open", ", 2 open remarks"), MarkOf(component, "Glossary")));
        Assert.Equal(("resolved", ", remarks resolved"), MarkOf(component, "Vision"));
        Assert.Null(MarkOf(component, "Roadmap"));
    }

    [Fact]
    public async Task A_folder_carries_the_mark_of_the_pages_beneath_it()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/orders/notes.md", "Open beneath.");

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Equal(("open", ", 1 open remark"), MarkOf(component, "Orders")));
    }

    [Fact]
    public async Task A_remark_left_after_the_menu_is_drawn_marks_its_page_and_resolving_it_quietens_the_mark()
    {
        await using var harness = CreateHarness();
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item--file")));
        Assert.Null(MarkOf(component, "Vision"));

        var remark = Typed(harness, ".domain/vision.md", "Left over MCP.");
        component.WaitForAssertion(() => Assert.Equal(("open", ", 1 open remark"), MarkOf(component, "Vision")));

        harness.Store.SetResolved(remark.Id, true);
        component.WaitForAssertion(() => Assert.Equal(("resolved", ", remarks resolved"), MarkOf(component, "Vision")));

        harness.Store.Delete(remark.Id);
        component.WaitForAssertion(() => Assert.Null(MarkOf(component, "Vision")));
    }

    [Fact]
    public async Task A_parent_render_with_unchanged_parameters_does_not_read_the_store()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/glossary.md", "Which term?");
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Glossary")));
        // The Domain view under the menu reads the shown page's remarks once, when its
        // files land; its cards' add icons appear then, and the count is taken after it.
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='domain-card-remark-add']")));
        var reads = harness.Store.Lists;

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));
        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.RepositoryAlias));

        Assert.Equal(reads, harness.Store.Lists);
        Assert.NotNull(MarkOf(component, "Glossary"));
    }

    [Fact]
    public async Task A_named_branch_shows_only_that_branchs_remarks()
    {
        await using var harness = CreateHarness(remarkBranch: "feature/menu-marks");
        Typed(harness, ".domain/glossary.md", "On the default branch.");
        Typed(harness, ".domain/vision.md", "On the feature.", branch: "feature/menu-marks");

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Equal(("open", ", 1 open remark"), MarkOf(component, "Vision")));
        Assert.Null(MarkOf(component, "Glossary"));
    }

    [Fact]
    public async Task Pressing_a_pages_count_opens_it_as_written_at_its_open_remarks()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/glossary.md", "Settled.", resolved: true);
        var open = Typed(harness, ".domain/glossary.md", "Which term?");
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Glossary")));

        await ActionOf(component, "Glossary")!.ClickAsync(new());

        component.WaitForAssertion(() => Assert.Equal([open.Id.ToString()], Assert.Single(Revealed(harness))));
        Assert.Equal("true", RowOf(component, "Glossary").GetAttribute("aria-selected"));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-testid='markdown-comment-body-{open.Id}']")));
    }

    [Fact]
    public async Task Pressing_a_folders_count_opens_the_first_page_beneath_it_with_an_open_remark()
    {
        await using var harness = CreateHarness();
        var open = Typed(harness, ".domain/orders/notes.md", "Open beneath.");
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Orders")));

        await ActionOf(component, "Orders")!.ClickAsync(new());

        component.WaitForAssertion(() => Assert.Equal([open.Id.ToString()], Assert.Single(Revealed(harness))));
        Assert.Equal("true", RowOf(component, "Notes").GetAttribute("aria-selected"));
    }

    /// <summary>The comparison stands where the remarks are drawn.</summary>
    [Fact]
    public async Task Pressing_the_count_leaves_a_comparison_the_page_is_read_in()
    {
        await using var harness = CreateHarness();
        var open = Typed(harness, ".domain/glossary.md", "Which term?");
        var card = $"[data-testid='markdown-comment-body-{open.Id}']";
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Glossary")));
        await ActionOf(component, "Glossary")!.ClickAsync(new());
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(card)));
        var file = component.FindComponent<Backlog.UI.Components.Layout.FileView>();
        await component.InvokeAsync(() => file.Instance.ComparingChanged.InvokeAsync(true));
        component.WaitForAssertion(() => Assert.Empty(component.FindAll(card)));

        await ActionOf(component, "Glossary")!.ClickAsync(new());

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(card)));
    }

    [Fact]
    public async Task Pressing_the_count_again_goes_to_the_remark_again()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/glossary.md", "Which term?");
        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Glossary")));

        await ActionOf(component, "Glossary")!.ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(Revealed(harness)));
        await ActionOf(component, "Glossary")!.ClickAsync(new());

        component.WaitForAssertion(() => Assert.Equal(2, Revealed(harness).Count));
    }

    [Fact]
    public async Task A_page_with_only_resolved_remarks_has_no_count_to_press()
    {
        await using var harness = CreateHarness();
        Typed(harness, ".domain/vision.md", "Settled.", resolved: true);

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotNull(MarkOf(component, "Vision")));
        Assert.Null(ActionOf(component, "Vision"));
    }

    private static IReadOnlyList<string[]> Revealed(Harness harness) =>
        [.. harness.Context.JSInterop.Invocations[DevbookPane.RevealRemarkFunction].Select(call => (string[])call.Arguments[1]!)];

    private static AngleSharp.Dom.IElement RowOf(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__row > [role='treeitem']")
            .Single(button => string.Equals(button.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    private static AngleSharp.Dom.IElement? ActionOf(IRenderedComponent<DevbookPane> component, string label) =>
        RowOf(component, label).ParentElement!.QuerySelector(".devbook-menu__action button");

    private static (string? State, string Spoken)? MarkOf(IRenderedComponent<DevbookPane> component, string label)
    {
        // The words are the row's own; the open mark stands beside it, a button.
        var row = RowOf(component, label);
        var mark = row.ParentElement!.QuerySelector("[data-testid='devbook-remark-mark']");

        return mark is null ? null : (mark.GetAttribute("data-state"), row.QuerySelector(".devbook-menu__trail .sr-only")!.TextContent);
    }

    private static DevbookAnnotation Typed(Harness harness, string path, string body, bool resolved = false, string? branch = null)
    {
        var store = harness.Store;
        var remark = store.Add(harness.RepositoryAlias, path, 0, "Job", branch: branch);
        store.Edit(remark.Id, body);
        if (resolved) store.SetResolved(remark.Id, true);
        return remark;
    }

    private Harness CreateHarness(string? remarkBranch = null)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-remarks");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "orders"));
        File.WriteAllText(Path.Combine(root, ".domain", "glossary.md"), "# Glossary\n\nThe terms.\n\n## Order\n\nWhat a customer asks for.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "vision.md"), "# Vision\n\nWhere it goes.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "roadmap.md"), "# Roadmap\n\nWhen it gets there.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "orders", "notes.md"), "# Notes\n\nAbout orders.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        List<DevbookFolderSetting> folders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" })];
        var repository = repositories[0] with { CloneDirectory = root, DevbookFolders = folders };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var source = new BranchKeyedFolderSource(new DevbookFolderSource(gitHub, settings), remarkBranch);
        var store = new CountingAnnotationStore(new SessionDevbookAnnotationStore(folders: source));
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IDevbookFolderSource>(source);
        context.Services.AddSingleton<IDevbookAnnotationStore>(store);
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context, repository.Alias, store);
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias, CountingAnnotationStore Store) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias));

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }

    /// <summary>The real folder source, answering <paramref name="remarkBranch"/> as the
    /// branch remarks are kept under — what a repository read from a named branch's
    /// snapshot answers — while its folders stay the clone on disk.</summary>
    // Differs from StubFolderSource: wraps the real source, which the pane's menu lists, and only answers the remark branch.
    private sealed class BranchKeyedFolderSource(IDevbookFolderSource inner, string? remarkBranch) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public IReadOnlyList<string> ReviewFolders(string? repositoryAlias) => inner.ReviewFolders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default) =>
            inner.PrepareListingAsync(key, repositoryAlias, cancellationToken);

        public Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default) =>
            inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);

        public string? RemarkBranch(string? repositoryAlias) => remarkBranch;

        public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);
    }

    /// <summary>The session store, counting how often it is asked for a chapter's remarks.</summary>
    private sealed class CountingAnnotationStore(IDevbookAnnotationStore inner) : IDevbookAnnotationStore
    {
        private int _lists;

        public int Lists => Volatile.Read(ref _lists);

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookAnnotation> List(string? repositoryAlias, string chapterPath, string? branch = null)
        {
            Interlocked.Increment(ref _lists);
            return inner.List(repositoryAlias, chapterPath, branch);
        }

        public DevbookAnnotation? Find(Guid id) => inner.Find(id);

        public DevbookAnnotation Add(
            string? repositoryAlias,
            string chapterPath,
            int blockIndex,
            string author,
            string? blockHash = null,
            DevbookAnnotationKind kind = DevbookAnnotationKind.Comment,
            string? branch = null,
            string? quote = null) =>
            inner.Add(repositoryAlias, chapterPath, blockIndex, author, blockHash, kind, branch, quote);

        public void Edit(Guid id, string body) => inner.Edit(id, body);

        public void SetResolved(Guid id, bool resolved) => inner.SetResolved(id, resolved);

        public void Delete(Guid id) => inner.Delete(id);

        public void Apply(DevbookAnnotation replicated) => inner.Apply(replicated);

        public int ImportIfAbsent(IReadOnlyList<DevbookAnnotation> imported) => inner.ImportIfAbsent(imported);

        public IReadOnlyList<DevbookAnnotation> ListChangedSince(DateTimeOffset watermark) => inner.ListChangedSince(watermark);
    }
}
