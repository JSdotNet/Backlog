using System.Diagnostics;
using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// <see cref="IDevbookFolderSource"/> publishes <c>Changed</c> so that open
/// panels can reload when a folder, a repository or the storage root moves.
/// Two of the four knowledge stores used to swallow that signal, so the domain
/// and design panels kept rendering documents read from the folder configured
/// before the change — the arc42 and technology panels, behind the same
/// interface, refreshed correctly. The instructions panel and the pane holding
/// all five swallowed it too, and were the remainder of the same defect: half a
/// pane that reacts and half that does not is the more visible version of it.
/// <para>
/// The chain breaks in two places per panel and both have to hold, so each is
/// asserted separately: the store must re-publish the event, and the panel must
/// subscribe and re-read. The panel tests repoint the repository's clone
/// directory rather than editing files in place, because a moved folder is the
/// case the cached read got wrong: it changes neither the component parameters
/// nor the repository alias, so the load guard short-circuits and only the
/// event can invalidate it.
/// </para>
/// </summary>
public sealed class DevbookFolderChangeRefreshTests
{
    [Fact]
    public void Domain_knowledge_store_publishes_the_folder_source_change()
    {
        using var workspace = DevbookWorkspace.Create();
        var store = new DomainDevbookStore(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        store.Changed += Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Domain_knowledge_store_stops_publishing_once_unsubscribed()
    {
        using var workspace = DevbookWorkspace.Create();
        var store = new DomainDevbookStore(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        store.Changed += Handler;
        store.Changed -= Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void Design_knowledge_provider_publishes_the_folder_source_change()
    {
        using var workspace = DevbookWorkspace.Create();
        var provider = new DesignDevbookProvider(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        provider.Changed += Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Design_knowledge_provider_stops_publishing_once_unsubscribed()
    {
        using var workspace = DevbookWorkspace.Create();
        var provider = new DesignDevbookProvider(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        provider.Changed += Handler;
        provider.Changed -= Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void Devbook_menu_publishes_the_folder_source_change()
    {
        using var workspace = DevbookWorkspace.Create();
        var menu = new DevbookMenu(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        menu.Changed += Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Devbook_menu_stops_publishing_once_unsubscribed()
    {
        using var workspace = DevbookWorkspace.Create();
        var menu = new DevbookMenu(workspace.Folders);
        var raised = 0;
        void Handler() => raised++;

        menu.Changed += Handler;
        menu.Changed -= Handler;
        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        Assert.Equal(0, raised);
    }

    [Fact]
    public void Domain_knowledge_panel_reloads_when_the_knowledge_folder_moves()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<DomainView>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias)
            .Add(parameter => parameter.SelectedPath, "context-map.md"));

        component.WaitForAssertion(() => Assert.Contains("Context Map: Alpha", component.Markup, StringComparison.Ordinal));

        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Context Map: Beta", component.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Context Map: Alpha", component.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Design_knowledge_view_reloads_when_the_knowledge_folder_moves()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<DesignDevbookView>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() => Assert.Contains("Design: Alpha", component.Markup, StringComparison.Ordinal));

        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Design: Beta", component.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Design: Alpha", component.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Instructions_knowledge_panel_reloads_when_the_knowledge_folder_moves()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() => Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal));

        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Instructions: Beta", component.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Instructions: Alpha", component.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Instructions_knowledge_panel_rereads_when_the_folder_content_is_announced_replaced()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() => Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal));

        // The panel reads the selected document asynchronously after the first
        // render — DevbookChapterContent.LoadAsync, and so File.ReadAllTextAsync,
        // which opens the file with FileShare.Read and therefore denies writers.
        // The assertion above is satisfied by the synchronous discovery, so it does
        // not wait for that read, and rewriting the file underneath it is a sharing
        // violation rather than a test of anything. The edit affordance renders only
        // once the chapter has loaded, so waiting for it is waiting for the handle
        // to have closed — the same guard the editor-buffer test below already uses.
        component.WaitForAssertion(() =>
            Assert.Single(component.FindAll("[data-testid='instructions-document-edit']")));

        workspace.RewriteContextMap(workspace.RepositoryPath, "Pulled");
        workspace.Folders.NotifyContentChanged();

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Instructions: Pulled", component.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Instructions: Alpha", component.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// A refresh, not a reset. The panel re-reads the file behind an open editing
    /// surface, and the surface keeps a buffer nobody saved yet — the same
    /// contract <see cref="Arc42DevbookPanel"/> states for its own handler,
    /// because a background event does not get to throw away what someone is
    /// still typing.
    /// </summary>
    [Fact]
    public void An_open_instructions_editor_keeps_its_buffer_across_a_folder_content_change()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias)
            .Add(parameter => parameter.SelectedPath, ".github/copilot-instructions.md"));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='instructions-document-edit']")));
        component.Find("[data-testid='instructions-document-edit']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("textarea")));
        component.Find("textarea").Input("# Instructions: Typed\n\nNot saved yet.\n");

        workspace.RewriteContextMap(workspace.RepositoryPath, "Pulled");
        workspace.Folders.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Contains("Instructions: Typed", component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal));
    }

    /// <summary>
    /// The other half of the same contract: a folder that <em>moves</em> rather
    /// than one replaced where it stands. The distinction matters because the two
    /// reach <see cref="DevbookChapterEditor"/> differently — a move changes the
    /// chapter's <c>FullPath</c>, which is the identity the editor decides on — so
    /// the buffer surviving one does not imply it survives the other. It does, and
    /// this is what says so: the panel re-reads on both, and the editor declines
    /// the re-read while a save is pending either way.
    /// </summary>
    [Fact]
    public void An_open_instructions_editor_keeps_its_buffer_across_a_folder_move()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias)
            .Add(parameter => parameter.SelectedPath, ".github/copilot-instructions.md"));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='instructions-document-edit']")));
        component.Find("[data-testid='instructions-document-edit']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("textarea")));
        component.Find("textarea").Input("# Instructions: Typed\n\nNot saved yet.\n");

        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Instructions: Typed", component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal);
            Assert.DoesNotContain("Instructions: Beta", component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal);
        });

    }

    [Fact]
    public void Devbook_pane_menu_reloads_when_the_knowledge_folder_moves()
    {
        using var workspace = DevbookWorkspace.Create();
        workspace.SetFolderEnabled("instructions", false);
        workspace.SetFolderEnabled(".arc42", false);
        workspace.SetFolderEnabled(".tech", false);
        using var context = workspace.CreateBunitContext();
        var component = context.Render<DevbookPane>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() => Assert.Contains("Alpha Notes", MenuMarkup(component), StringComparison.Ordinal));

        workspace.PointRepositoryAt(workspace.SecondRepositoryPath);

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Beta Notes", MenuMarkup(component), StringComparison.Ordinal);
            Assert.DoesNotContain("Alpha Notes", MenuMarkup(component), StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// The other half of the pane the menu reload does not cover: which sections
    /// exist at all. Nothing moves on disk here — a folder is turned off in
    /// Settings — so the alias and the parameters are the same as they were, which
    /// is exactly the case the pane's load guard is written to skip.
    /// </summary>
    [Fact]
    public void Devbook_pane_sections_follow_a_knowledge_folder_being_turned_off()
    {
        using var workspace = DevbookWorkspace.Create();
        workspace.SetFolderEnabled("instructions", false);
        workspace.SetFolderEnabled(".arc42", false);
        workspace.SetFolderEnabled(".tech", false);
        using var context = workspace.CreateBunitContext();
        var component = context.Render<DevbookPane>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("#tab-design")));
        Assert.Single(component.FindAll("#tab-domain"));

        workspace.SetFolderEnabled(".design", false);

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("#tab-design"));
            Assert.Single(component.FindAll("#tab-domain"));
        });
    }

    /// <summary>
    /// One handler and no more. The pane has two collaborators standing between it
    /// and the folder source, and subscribing to a forwarder on each of them would
    /// reload the menu twice for one folder change. Counted on a repository with
    /// no devbook, because a pane with sections in it holds the subscriptions of
    /// the panels it renders as well as its own.
    /// </summary>
    [Fact]
    public void Devbook_pane_attaches_one_handler_to_the_folder_source()
    {
        using var workspace = DevbookWorkspace.Create();
        var source = new CountingDevbookFolderSource(workspace.Folders);
        using var context = workspace.CreateBunitContext(source);
        context.Render<DevbookPane>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, "no-devbook"));

        Assert.Equal(1, source.SubscriberCount);
    }

    /// <summary>Awaited disposal, because the pane renders the editing surface and
    /// that writes its last pending save on the way out — the same reason the
    /// other pane suites dispose their harness asynchronously.</summary>
    [Fact]
    public async Task Devbook_pane_detaches_from_the_folder_source_when_disposed()
    {
        using var workspace = DevbookWorkspace.Create();
        workspace.SetFolderEnabled("instructions", false);
        workspace.SetFolderEnabled(".arc42", false);
        workspace.SetFolderEnabled(".tech", false);
        var source = new CountingDevbookFolderSource(workspace.Folders);
        var context = workspace.CreateBunitContext(source);
        context.Render<DevbookPane>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        Assert.True(source.SubscriberCount > 0);

        await context.DisposeAsync();

        Assert.Equal(0, source.SubscriberCount);
    }

    private static string MenuMarkup(IRenderedComponent<DevbookPane> component) =>
        component.Find(".devbook-stack__menu").InnerHtml;

    /// <summary>
    /// The folder source outlives any one panel — it is registered as a
    /// singleton — so a panel that subscribes without unsubscribing leaves a
    /// disposed component attached to it, and every later folder change reaches
    /// a disposed renderer. That failure surfaces as an unobserved exception
    /// from the <c>async void</c> handler rather than as a failing render, so
    /// the subscription is counted directly instead of being inferred from a
    /// raised event.
    /// </summary>
    /// <summary>
    /// The pull case, which is the folder staying exactly where it is while
    /// everything in it is replaced. Nothing about the component's parameters or
    /// the repository alias changes, so the panel's own load guard short-circuits
    /// and the announcement is the only thing that can invalidate it — the same
    /// event a move raises, which is why it sits on the same port.
    /// </summary>
    [Fact]
    public void Domain_knowledge_panel_rereads_when_the_folder_content_is_announced_replaced()
    {
        using var workspace = DevbookWorkspace.Create();
        using var context = workspace.CreateBunitContext();
        var component = context.Render<DomainView>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias)
            .Add(parameter => parameter.SelectedPath, "context-map.md"));

        component.WaitForAssertion(() => Assert.Contains("Context Map: Alpha", component.Markup, StringComparison.Ordinal));

        workspace.RewriteContextMap(workspace.RepositoryPath, "Pulled");
        workspace.Folders.NotifyContentChanged();

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Context Map: Pulled", component.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Context Map: Alpha", component.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>The panels read a chapter in the background, so a rewrite can meet a reader
    /// that still holds the file; it waits for that reader rather than failing the test.</summary>
    [Fact]
    public async Task A_rewrite_waits_for_a_reader_that_briefly_holds_the_file()
    {
        using var workspace = DevbookWorkspace.Create();
        var path = Path.Combine(workspace.RepositoryPath, ".domain", "context-map.md");
        Task rewrite;

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            rewrite = Task.Run(() => workspace.RewriteContextMap(workspace.RepositoryPath, "Pulled"), TestContext.Current.CancellationToken);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            Assert.False(rewrite.IsCompleted);
        }

        await rewrite;
        Assert.Contains("Context Map: Pulled", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    /// Torn down through <c>DisposeAsync</c>, which is not a style choice. The
    /// instructions panel's subtree contains <see cref="DevbookChapterEditor"/>,
    /// an <see cref="IAsyncDisposable"/>, and bUnit's synchronous <c>Dispose</c>
    /// does not reliably finish that path — the assertion below then reads a count
    /// taken before the components let go, and fails intermittently rather than
    /// honestly. The Blazor hosts tear the renderer down asynchronously too, so
    /// this is also the closer of the two to what production does.
    /// </summary>
    [Fact]
    public async Task Devbook_panels_detach_from_the_folder_source_when_disposed()
    {
        using var workspace = DevbookWorkspace.Create();
        var source = new CountingDevbookFolderSource(workspace.Folders);
        var context = workspace.CreateBunitContext(source);
        context.Render<DomainView>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias)
            .Add(parameter => parameter.SelectedPath, "context-map.md"));
        context.Render<DesignDevbookView>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));
        context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        // The Domain view's two listeners on the open page — the Context map page
        // and the view's own demo reading, each through the domain store — the other two
        // panels, and the two stores behind the first two: each keeps a per-file
        // parse cache and listens so a folder change empties it. The instructions
        // panel reads through discovery, which keeps none.
        Assert.Equal(6, source.SubscriberCount);

        // Disposing the container disposes the stores as well as the renderer,
        // so the stores' handlers have to go with it too.
        await context.DisposeAsync();

        Assert.Equal(0, source.SubscriberCount);
    }
}

/// <summary>
/// Two repository folders with distinguishable knowledge content and the
/// settings that decide which of them the source resolves against, so a test
/// can move the folder the way a user would: by changing the setting.
/// </summary>
internal sealed class DevbookWorkspace : IDisposable
{
    public const string Alias = "backlog";

    private readonly TemporaryDirectory _temp = new("backlog-devbook-refresh-tests");

    private DevbookWorkspace()
    {
        var root = _temp.Path;
        RepositoryPath = WriteRepository(Path.Combine(root, "alpha"), "Alpha");
        SecondRepositoryPath = WriteRepository(Path.Combine(root, "beta"), "Beta");

        RepositorySettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = RepositoryPath,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(RepositorySettings.SetRepositories([repository]).Value);

        WorkspaceSettings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        Folders = new DevbookFolderSource(RepositorySettings, WorkspaceSettings);

        Features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));
        // Several of these open an editor, which is behind its own switch and off
        // by default.
        Assert.Null(Features.SetEnabled(DevbookFeatures.Editing, true));
    }

    public string RepositoryPath { get; }

    public string SecondRepositoryPath { get; }

    public GitHubSettingsStore RepositorySettings { get; }

    public WorkspaceSettingsStore WorkspaceSettings { get; }

    public DevbookFolderSource Folders { get; }

    public static DevbookWorkspace Create() => new();

    /// <summary>Moves the configured devbook folders, which is what a user
    /// changing the clone directory in Settings does.</summary>
    public void PointRepositoryAt(string cloneDirectory) =>
        Assert.IsType<Ok>(RepositorySettings.SetCloneDirectory(Alias, cloneDirectory).Value);

    /// <summary>Replaces a chapter where it stands, which is what pulling the
    /// latest version into the clone does to it.</summary>
    public void RewriteContextMap(string repositoryPath, string name) =>
        WriteRepository(repositoryPath, name);

    /// <summary>Turns one devbook folder on or off for the repository, which is
    /// the Settings gesture that changes which sections the pane has without
    /// moving anything on disk.</summary>
    public void SetFolderEnabled(string key, bool enabled) =>
        Assert.IsType<Ok>(RepositorySettings.SetDevbookFolder(Alias, key, enabled, null).Value);

    /// <summary>The feature settings the pane's scope is gated on, so a test can
    /// take Devbook away and leave the pane with no panels of its
    /// own inside it.</summary>
    public AppFeatureSettingsStore Features { get; }

    public BunitContext CreateBunitContext(IDevbookFolderSource? folders = null)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(WorkspaceSettings);
        context.Services.AddSingleton(RepositorySettings);
        context.Services.AddSingleton(folders ?? Folders);
        context.Services.AddSingleton<IAppFeatureSettings>(Features);
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        context.Services.AddSingleton<DesignDevbookProvider>();
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new InstructionSourceDiscovery());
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
        return context;
    }

    public void Dispose() => _temp.Dispose();

    private static string WriteRepository(string path, string name)
    {
        var domain = Path.Combine(path, ".domain");
        Directory.CreateDirectory(domain);
        Write(Path.Combine(domain, "context-map.md"), $"""
# Context Map: {name}

```meta
status: draft
```

> The {name} context map.
""");

        // A chapter named after the folder it is in, so the Devbook menu built
        // from one repository is told apart from the menu built from the other by
        // the node labels alone — the context map is in both and would look the
        // same in a tree either way.
        Write(Path.Combine(domain, $"{name.ToLowerInvariant()}-notes.md"), $"""
# {name} Notes

```meta
status: draft
```

> The {name} notes.
""");

        // The instruction roots discovery walks. Nothing else in the fixture
        // writes them, and the Instructions panel reads no other folder.
        var instructions = Path.Combine(path, ".github");
        Directory.CreateDirectory(instructions);
        Write(Path.Combine(instructions, "copilot-instructions.md"), $"""
# Instructions: {name}

Repository-wide guidance for {name}.
""");

        var design = Path.Combine(path, ".design");
        Directory.CreateDirectory(design);
        Write(Path.Combine(design, "README.md"), $"""
# Design: {name}

```meta
status: approved
```

> The {name} design knowledge.
""");

        return path;
    }

    /// <summary>Writes the file, trying again for up to ten seconds while a reader holds it.</summary>
    /// <remarks>A panel also reads a chapter on the thread pool, for its remarks, and nothing it
    /// renders says that read has let go of the file.</remarks>
    private static void Write(string path, string text)
    {
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            try
            {
                File.WriteAllText(path, text);
                return;
            }
            catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(10))
            {
                Thread.Sleep(20);
            }
        }
    }
}

/// <summary>
/// A folder source that answers every question by delegating, and additionally
/// counts how many handlers are attached to <c>Changed</c> — the one thing a
/// leaked subscription can be observed by from outside the panel.
/// </summary>
// Differs from StubFolderSource: wraps another source and counts the Changed subscribers.
file sealed class CountingDevbookFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
{
    public event Action? Changed
    {
        add
        {
            inner.Changed += value;
            SubscriberCount++;
        }
        remove
        {
            inner.Changed -= value;
            SubscriberCount--;
        }
    }

    public int SubscriberCount { get; private set; }

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

    public void NotifyContentChanged() => inner.NotifyContentChanged();
}
