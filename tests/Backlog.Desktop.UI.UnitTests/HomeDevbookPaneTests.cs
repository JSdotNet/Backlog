using Backlog.Desktop.Composition;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Infrastructure.Copilot;
using Backlog.Modules.Capture.Contracts.Services;
using Backlog.Modules.Capture.Extensions;
using Bunit;
using Backlog.Infrastructure.GitHub;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Backlog.Modules.Capture.FileSystem;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class HomeDevbookPaneTests
{
    [Fact]
    public async Task Clicking_knowledge_pane_renders_without_throwing()
    {
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();

        // The option is offered only once a repository is scoped: a devbook
        // belongs to a repository, and the storage folder is never read as one.
        component.WaitForElement("[data-testid='repository-filter-option']");
        Assert.Empty(component.FindAll("[data-testid='devbook-pane-option']"));

        component.Find("[data-testid='repository-filter-option']").Click();
        var devbookButton = component.WaitForElement("[data-testid='devbook-pane-option']");
        devbookButton.Click();

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-stack']"));
            Assert.NotEmpty(component.FindAll(".devbook-menu__item"));
        });
    }

    /// <summary>
    /// A task's Devbook reference pressed in the Tasks pane opens the Devbook pane
    /// on that chapter — and reads the entry's own repository, even with nothing
    /// scoped in the header, where the pane would otherwise have no repository to
    /// read and its option is not even offered.
    /// </summary>
    [Fact]
    public async Task Pressing_an_entry_s_devbook_reference_opens_it_in_the_devbook_pane()
    {
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");
        Assert.Empty(component.FindAll("[data-testid='devbook-pane-option']"));

        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var alias = Assert.Single(state.Repositories).Alias;

        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var row = state.Rows[^1];
            state.OnRawTextInput(row, $"# Read the task chapter\n`task` `repo:{alias}`\n\nRead it first.\n");
            await state.EndEditAsync(row);
            await state.SetDevbookReferencesAsync(row, [".devbook/domain/tasks/domain.md#task"]);
            await state.SelectAsync(row);
        });

        component.WaitForElement(ReferenceChip);
        await component.ClickAsync(ReferenceChip);

        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-stack']"));
            Assert.EndsWith("tasks/domain.md", DomainPath(component), StringComparison.Ordinal);
        });

        // The scope the reader chose is left alone: the list still shows every
        // repository, and the pane reads the entry's.
        Assert.Empty(state.SelectedRepositoryAliases);
    }

    /// <summary>
    /// A reference opened once is opened once. The shell used to hand the pane the
    /// last request for good, and a pane mounted again — the Devbook pane hidden and
    /// shown — followed it again and jumped back to the task's chapter.
    /// </summary>
    [Fact]
    public async Task Hiding_and_reshowing_the_devbook_pane_does_not_reopen_the_last_reference()
    {
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");

        var state = harness.Context.Services.GetRequiredService<TasksDesktopState>();
        var alias = Assert.Single(state.Repositories).Alias;

        await component.InvokeAsync(async () =>
        {
            state.NewRow();
            var row = state.Rows[^1];
            state.OnRawTextInput(row, $"# Read the task chapter\n`task` `repo:{alias}`\n\nRead it first.\n");
            await state.EndEditAsync(row);
            await state.SetDevbookReferencesAsync(row, [".devbook/domain/tasks/domain.md#task"]);
            await state.SelectAsync(row);
        });

        component.WaitForElement(ReferenceChip);
        await component.ClickAsync(ReferenceChip);
        component.WaitForAssertion(() =>
            Assert.EndsWith("tasks/domain.md", DomainPath(component), StringComparison.Ordinal));

        // Hidden: pressing its toggle closes it.
        await component.ClickAsync("[data-testid='devbook-pane-option']");

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='devbook-stack']")));

        await component.ClickAsync("[data-testid='devbook-pane-option']");

        // Back, with its menu loaded — the moment a request it was still handed
        // would be followed — and on whatever it opens on by itself.
        component.WaitForAssertion(() =>
        {
            Assert.NotEmpty(component.FindAll("[data-testid='devbook-stack']"));
            Assert.NotEmpty(component.FindAll(".devbook-menu__item--active"));
        });

        // The jump, when it happened, landed a moment after the pane's own first
        // file: so this waits for it, and passes only if it never comes.
        Assert.Throws<Bunit.Extensions.WaitForHelpers.WaitForFailedException>(() => component.WaitForAssertion(
            () => Assert.EndsWith("tasks/domain.md", DomainPath(component) ?? string.Empty, StringComparison.Ordinal),
            TimeSpan.FromSeconds(2)));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#shell-header</summary>
    [Fact]
    public async Task The_header_offers_the_devbook_for_a_supplied_tab_alone()
    {
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.LeaveNoDevbookFolder();

        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");
        await component.ClickAsync("[data-testid='repository-filter-option']");
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='repository-filter-option']").GetAttribute("aria-pressed")));
        Assert.Empty(component.FindAll("[data-testid='devbook-pane-option']"));

        harness.Context.Services.SetFactory(true);

        component.WaitForElement("[data-testid='devbook-pane-option']");
        await component.ClickAsync("[data-testid='devbook-pane-option']");
        component.WaitForElement("[data-testid='factory-pane']");
        Assert.Empty(component.FindAll("[data-testid='factory-pane-option']"));
    }

    /// <summary>The panel, then the selection, then the Devbook
    /// (.devbook/design/interaction-guidelines.md#map-keys).</summary>
    [Fact]
    public async Task Escape_serves_the_map_and_then_closes_the_devbook()
    {
        const string card = "[data-testid='factory-pick-feature-implement']";
        await using var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(true);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='repository-filter-option']");
        await component.ClickAsync("[data-testid='repository-filter-option']");
        component.WaitForElement("[data-testid='devbook-pane-option']");
        await component.ClickAsync("[data-testid='devbook-pane-option']");
        component.WaitForElement("#tab-factory");
        await component.ClickAsync("#tab-factory");
        component.WaitForElement(card);

        await component.KeyDownAsync(card, "Escape");
        component.WaitForElement("[data-testid='factory-panel-expand']");
        Assert.Equal("true", component.Find(card).GetAttribute("aria-pressed"));

        await component.KeyDownAsync(card, "Escape");
        component.WaitForAssertion(() => Assert.Equal("false", component.Find(card).GetAttribute("aria-pressed")));
        Assert.NotEmpty(component.FindAll("[data-testid='devbook-stack']"));

        await component.KeyDownAsync(card, "Escape");
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='devbook-stack']")));
    }

    private const string FactoryPage = "[data-testid='factory-pane']";
    private const string DevbookStack = "[data-testid='devbook-stack']";

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public async Task An_older_last_surface_opens_the_factory_tab()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        Navigation(harness).SetLastSurface("factory");

        var component = harness.Context.Render<Home>();

        component.WaitForElement(FactoryPage);
        Assert.NotEmpty(component.FindAll(DevbookStack));
        component.WaitForAssertion(() => Assert.Equal("devbook", Navigation(harness).LastSurface));
    }

    /// <summary>The web harness renders the page twice over one store: a prerender, which never
    /// reaches its after-render, then the page the reader uses.</summary>
    [Fact]
    public async Task A_prerender_leaves_the_older_last_surface_for_the_page_that_follows()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        Navigation(harness).SetLastSurface("factory");

        await PrerenderAsync(harness);
        Assert.Equal("factory", Navigation(harness).LastSurface);
        var component = harness.Context.Render<Home>();

        component.WaitForElement(FactoryPage);
        component.WaitForAssertion(() => Assert.Equal("devbook", Navigation(harness).LastSurface));
        Assert.NotEmpty(component.FindAll(FactoryPage));
    }

    [Fact]
    public async Task A_prerender_leaves_the_atlas_its_older_way_back()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        _ = ((AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.LobesAtlas, true);
        Navigation(harness).SetLastSurface("atlas");
        Navigation(harness).SetAtlasPlace("factory", null);

        await PrerenderAsync(harness);
        Assert.Equal("factory", Navigation(harness).AtlasReturnSurface);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='atlas-surface']");
        component.WaitForAssertion(() => Assert.Equal("devbook", Navigation(harness).AtlasReturnSurface));
        await component.KeyDownAsync("[data-testid='atlas-surface']", "Escape");

        component.WaitForElement(FactoryPage);
    }

    /// <summary>The page as a server prerenders it: in a scope of its own, to its end, with no
    /// after-render.</summary>
    private static async Task PrerenderAsync(Harness harness)
    {
        await using var scope = harness.Context.Services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<Home>()).ToHtmlString());
        Assert.Contains("-surface\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_older_last_surface_opens_the_workspace_while_its_flag_is_off()
    {
        await using var harness = CreateFactoryHarness(factoryOn: false);
        Navigation(harness).SetLastSurface("factory");

        var component = harness.Context.Render<Home>();

        component.WaitForElement("[data-testid='devbook-pane-option']");
        Assert.Empty(component.FindAll(DevbookStack));
    }

    [Fact]
    public async Task The_atlas_opened_over_the_older_surface_goes_back_to_the_factory_tab()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        _ = ((AppFeatureSettingsStore)harness.Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.LobesAtlas, true);
        Navigation(harness).SetLastSurface("atlas");
        Navigation(harness).SetAtlasPlace("factory", null);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='atlas-surface']");

        await component.KeyDownAsync("[data-testid='atlas-surface']", "Escape");

        component.WaitForElement(FactoryPage);
        Assert.Equal("devbook", Navigation(harness).LastSurface);
    }

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public async Task Opening_the_tab_stores_devbook()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='devbook-pane-option']");

        Navigator(harness).Show("factory");

        component.WaitForElement(FactoryPage);
        Assert.Equal("devbook", Navigation(harness).LastSurface);
        Assert.DoesNotContain("factory", File.ReadAllText(NavigationFile(harness)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_older_factory_id_opens_nothing_while_its_flag_is_off()
    {
        await using var harness = CreateFactoryHarness(factoryOn: false);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='devbook-pane-option']");

        await component.InvokeAsync(() => Navigator(harness).Show("factory"));

        Assert.Empty(component.FindAll(DevbookStack));
        Assert.Null(Navigation(harness).LastSurface);
    }

    [Fact]
    public async Task The_newest_of_a_tab_and_a_chapter_asked_for_is_the_one_that_opens()
    {
        await using var harness = CreateFactoryHarness(factoryOn: true);
        var component = harness.Context.Render<Home>();
        component.WaitForElement("[data-testid='devbook-pane-option']");
        var alias = Assert.Single(harness.Context.Services.GetRequiredService<TasksDesktopState>().Repositories).Alias;

        Show(new() { [DevbookSurfaceQuery.Tab] = "factory" });
        component.WaitForElement(FactoryPage);
        Show(new() { [DevbookSurfaceQuery.Chapter] = ".devbook/domain/tasks/domain.md" });
        component.WaitForAssertion(() => Assert.EndsWith("tasks/domain.md", DomainPath(component), StringComparison.Ordinal));
        Show(new() { [DevbookSurfaceQuery.Tab] = "factory" });
        component.WaitForElement(FactoryPage);

        void Show(Dictionary<string, string> query)
        {
            query[DevbookSurfaceQuery.Scope] = alias;
            Navigator(harness).Show(DevbookSurfaceQuery.SurfaceId, query);
        }
    }

    private static ISurfaceNavigator Navigator(Harness harness) => harness.Context.Services.GetRequiredService<ISurfaceNavigator>();

    private static ShellNavigationStore Navigation(Harness harness) => harness.Context.Services.GetRequiredService<ShellNavigationStore>();

    private static string NavigationFile(Harness harness) => Path.Combine(harness.Temp.Path, "shell", "shell-navigation.json");

    /// <summary>The shell with its one repository scoped, and the Factory's page supplied.</summary>
    private static Harness CreateFactoryHarness(bool factoryOn)
    {
        var harness = CreateHarness();
        harness.Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(factoryOn);
        Navigation(harness).SetRepositoryScope([Assert.Single(harness.Context.Services.GetRequiredService<GitHubSettingsStore>().Current.Repositories).Alias]);
        return harness;
    }

    /// <summary>The Domain chapter the Devbook pane has open; null while no Domain
    /// view is drawn or it has nothing selected.</summary>
    private static string? DomainPath(IRenderedComponent<Home> component) =>
        component.FindComponents<DomainView>().SingleOrDefault()?.Instance.SelectedPath;

    private const string ReferenceChip = "[data-testid='entry-devbook-reference'] button.devbook-chip__label";

    private static Harness CreateHarness()
    {
        var temp = new TemporaryDirectory("backlog-home-tests");
        var root = temp.Path;
        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        _ = featureSettings.SetEnabled(DevPcFeatures.SystemTools, false);
        _ = featureSettings.SetEnabled(TasksFeatures.GitHubIntegration, false);

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories);
        var configuredRepository = repository with
        {
            CloneDirectory = WriteClone(Path.Combine(root, "clone")),
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHubSettings.SetRepositories([configuredRepository]).Value);

        var gitHub = new GitHubIntegration(gitHubSettings, new StubGitHubClient(), new StubProbe());
        var devbookFolderSource = new DevbookFolderSource(gitHubSettings, store);

        var context = new BunitContext();
        context.Services.AddShellStorePorts();
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddShellSurfaces();
        context.Services.AddSingleton(new ShellNavigationStore(Path.Combine(root, "shell", "shell-navigation.json")));
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(gitHub)));
        context.Services.AddSingleton<IDevToolService, UnsupportedDevToolService>();
        context.Services.AddSingleton<IAppUpdateService, UnsupportedAppUpdateService>();
        context.Services.AddSingleton<IDevbookFolderSource>(devbookFolderSource);
        // The Roadmap module the way a host wires it: a real plan document under the
        // same storage root, so the band draws what was stored rather than a fixture.
        PlanCalls.AddTo(context.Services, sp =>
            TasksTestHost.PlanningFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        // The band gathers an item's linked and tagged work through this port before it
        // opens the editor, so a host that composes the band composes the rollup with it.
        context.Services.AddSingleton<IRoadmapItemRollup>(sp =>
            new Backlog.Modules.Work.FileSystem.RoadmapItemRollupService(
                TasksTestHost.EntriesFor(sp.GetRequiredService<WorkspaceSettingsStore>()),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory));
        context.Services.AddSingleton<IImportedPlanSource>(sp =>
            TasksTestHost.ImportedPlansFor(sp.GetRequiredService<WorkspaceSettingsStore>()));
        context.Services.AddSingleton<IRoadmapWorkChanges>(TasksTestHost.WorkChanges());
        context.Services.AddSingleton(TasksTestHost.UntouchedPace());
        context.Services.AddSingleton<IRoadmapActualHours>(new ScriptedActualHours());
        context.Services.AddSingleton<IRoadmapViewPreferences>(new Backlog.Modules.Work.FileSystem.RoadmapViewPreferences(null));
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<TechnologyDevbookService>();
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<Arc42DevbookStore>();
        // Every Devbook panel now renders its selected chapter through the
        // shared editing surface, and that surface writes. A host that composes
        // the pane composes the writer with it.
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        // A chapter the pane opens is drawn with its compare control, which asks
        // the file's history; a stub with none keeps that control out of the way.
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        context.Services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddScoped(sp => TasksTestHost.StateFor(
            sp.GetRequiredService<WorkspaceSettingsStore>(),
            sp.GetRequiredService<GitHubIntegration>(),
            TasksCopilotCli.Unavailable,
            toasts: sp.GetRequiredService<IToastChannel>()));
        // Home answers the Inbox's Capture button through the module's runner and
        // injects it hard, so a host that renders Home composes the module and
        // picks where its sources are kept, the same as the application hosts do.
        context.Services.AddSingleton<ICaptureSourceSettings>(
            new CaptureSourcesSettingsStore(Path.Combine(root, "capture", "capture-sources.json")));
        context.Services.AddSingleton<ICaptureRunLog>(
            new CaptureRunLogStore(Path.Combine(root, "capture", "capture-runs.json")));
        context.Services.AddSingleton<ICaptureTargetLedger>(
            new CaptureTargetLedgerStore(Path.Combine(root, "capture", "capture-targets.json")));
        context.Services.AddCaptureModule();
        InboxTestHost.AddCaptureDelivery(context.Services);

        TasksTestHost.AddToastChannel(context.Services);
        // The Inbox pane the shell now composes: its state over the in-memory
        // module, the same terms as the Tasks state above.
        _ = InboxTestHost.AddInboxState(context.Services);

        return new Harness(temp, context);
    }

    /// <summary>
    /// A clone holding the one chapter these tests open —
    /// <c>.devbook/domain/tasks/domain.md</c>, with its <c>Task</c> chapter — beside
    /// what a pane opens on by itself: instruction files at the root and the
    /// domain folder's context map.
    /// <para>
    /// It used to be this repository's own worktree. The pane then walked the live
    /// <c>.devbook/</c> — close to two hundred chapters — and drew the fifty-kilobyte
    /// tasks chapter on the thread pool with no database to read it from, so under
    /// a loaded suite the first render landed after the wait had given up. The tests
    /// are about the shell following a reference, not about how large this
    /// repository's devbook has grown.
    /// </para>
    /// </summary>
    private static string WriteClone(string clone)
    {
        WriteFile(clone, "AGENTS.md", "# Agents\n\nHow agents work in this repository.\n");
        WriteFile(clone, "CLAUDE.md", "# Claude\n\nRead AGENTS.md first.\n");
        WriteFile(clone, ".devbook/domain/context-map.md", "# Context Map\n\n```meta\nstatus: draft\n```\n\nOne bounded context: tasks.\n");
        WriteFile(
            clone,
            ".devbook/domain/tasks/domain.md",
            "# Tasks\n\n```meta\ntype: domain\nstatus: draft\n```\n\nThe tasks context's model.\n\n"
            + "## Task\n\n```meta\ntype: aggregate\nstatus: draft\n```\n\nA refined, actionable item in the personal backlog.\n");
        return clone;
    }

    private static void WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private sealed record Harness(TemporaryDirectory Temp, BunitContext Context) : IAsyncDisposable
    {
        /// <summary>
        /// Awaited disposal, because the editing surface this harness renders
        /// writes its last pending save on the way out. A synchronous
        /// <c>Dispose</c> hands that save to the renderer's dispatcher and returns
        /// before it lands, so the folder delete that follows could arrive while
        /// the file was still being replaced — a locked temp file on a slow
        /// machine and a green suite on a fast one.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            TestDatabases.Release(Temp.Path);
            Temp.Dispose();
        }
    }
}
