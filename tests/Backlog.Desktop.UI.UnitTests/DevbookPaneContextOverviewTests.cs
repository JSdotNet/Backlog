using AngleSharp.Dom;

using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A bounded context's page, reached from the pane.
///
/// <para>The route is the context folder in the menu. It is already a row, it
/// already carries the context's path, and selecting the folder is what a tree
/// row is for: the Domain view opens the context's page on it (local ADR 0047),
/// and the pane keeps that selection across a section switch.</para>
/// </summary>
public sealed class DevbookPaneContextOverviewTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Selecting_a_context_folder_in_the_menu_opens_the_context_overview()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal("context-map", Page(component)));

        MenuItem(component, "Tasks").Click();

        // The folder the reader pressed is the context the page opens on —
        // not the first context the view happened to load.
        component.WaitForAssertion(() => Assert.Equal("context", Page(component)));
        Assert.Equal("tasks", component.FindComponent<DomainView>().Instance.SelectedPath);
    }

    [Fact]
    public async Task The_overview_survives_leaving_the_section_and_coming_back()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal("context-map", Page(component)));

        MenuItem(component, "Tasks").Click();
        component.WaitForAssertion(() => Assert.Equal("context", Page(component)));

        component.Find("#tab-arc42").Click();
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("#tab-arc42").GetAttribute("aria-selected")));

        component.Find("#tab-domain").Click();

        // Switching section runs the pane's "make sure something is selected" pass,
        // and a folder is something: without that, coming back would silently
        // replace the reader's context page with the context map.
        component.WaitForAssertion(() => Assert.Equal("context", Page(component)));
        Assert.Equal("tasks", component.FindComponent<DomainView>().Instance.SelectedPath);
    }

    [Fact]
    public async Task Opening_a_chapter_from_the_menu_leaves_the_overview()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal("context-map", Page(component)));

        MenuItem(component, "Tasks").Click();
        component.WaitForAssertion(() => Assert.Equal("context", Page(component)));

        component.WaitForAssertion(() => MenuItem(component, "Domain"));
        MenuItem(component, "Domain").Click();

        // The way out is the way in reversed. A chapter row selects a chapter, so
        // the context page is not a mode the reader can get stuck in.
        component.WaitForAssertion(() => Assert.Equal("domain", Page(component)));
        Assert.Equal("tasks/domain.md", component.FindComponent<DomainView>().Instance.SelectedPath);
    }

    /// <summary>After devbook contract 39 the domain folder holds no
    /// <c>context-map.md</c>: the map is the C4 workspace's and the menu synthesises
    /// the Context map row when a context names a C4 element. The pane still opens
    /// Domain on that row, not on the first context folder.</summary>
    [Fact]
    public async Task A_migrated_domain_folder_opens_on_the_Context_map_row()
    {
        await using var harness = CreateHarness(migrated: true);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Equal("context-map", Page(component)));

        Assert.False(File.Exists(Path.Combine(harness.Root, ".domain", DevbookMenu.ContextMapRowPath)));
        Assert.Equal(DevbookMenu.ContextMapRowPath, component.FindComponent<DomainView>().Instance.SelectedPath);
        Assert.Contains("devbook-menu__item--active", MenuItem(component, "Context Map").ClassName, StringComparison.Ordinal);
    }

    /// <summary>The page the Domain view is drawing: <c>context-map</c>,
    /// <c>context</c>, <c>domain</c>.</summary>
    private static string? Page(IRenderedComponent<DevbookPane> component) =>
        component.Find("[data-testid='domain-view']").GetAttribute("data-page");

    /// <summary>One menu row, by the label a reader reads. Matched on the row's own
    /// label span rather than on its text, because a folder row also carries a
    /// twisty and a domain row carries a type mark.</summary>
    private static IElement MenuItem(IRenderedComponent<DevbookPane> component, string label) =>
        component.FindAll(".devbook-menu__item")
            .Single(item => string.Equals(item.QuerySelector(".devbook-menu__label")?.TextContent.Trim(), label, StringComparison.Ordinal));

    /// <param name="migrated">Whether the domain folder is past devbook contract 39:
    /// no <c>context-map.md</c>, a C4 workspace in the architecture folder beside it,
    /// and a context naming an element of it, so there is a map to draw.</param>
    private Harness CreateHarness(bool migrated = false)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-context-overview");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "tasks"));
        Directory.CreateDirectory(Path.Combine(root, ".domain", "sessions"));
        Directory.CreateDirectory(Path.Combine(root, ".arc42"));

        if (migrated)
        {
            File.WriteAllText(Path.Combine(root, ".arc42", C4DevbookStore.WorkspaceFile), "workspace \"Backlog\" {\n    model {\n    }\n}\n");
            File.WriteAllText(Path.Combine(root, ".domain", "tasks", "context.md"), "# Tasks\n\n```meta\nstatus: draft\nindex: root\ntype: context\nc4: [backlog.desktop.tasks]\n```\n\nTasks maintains a personal backlog.\n");
        }
        else File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts and what joins them.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "tasks", "domain.md"), "# Domain: Tasks\n\n```meta\nstatus: draft\n```\n\nWhat the tasks context is.\n");
        File.WriteAllText(Path.Combine(root, ".domain", "sessions", "domain.md"), "# Domain: Sessions\n\n```meta\nstatus: proposed\n```\n\nWhat the sessions context is.\n");
        File.WriteAllText(Path.Combine(root, ".arc42", "03-context-and-scope.md"), "# Context and scope\n\nThe system in its surroundings.\n");

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        // Two sections and no more, so the test is not also a test of the folders
        // this machine happens to have. Render presses Domain, the section these
        // tests read.
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" or ".arc42" })]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHub, settings));
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        // The pane publishes its open chapter here for the Ask AI source; a pane
        // rendered without it would fail on inject, as the application hosts would.
        context.Services.AddScoped<DevbookOpenChapter>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context, repository.Alias, root);
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias, string Root) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias)).OpenSection("domain");

        /// <summary>Awaited disposal, because the pane renders the editing surface
        /// and that writes its last pending save on the way out.</summary>
        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
