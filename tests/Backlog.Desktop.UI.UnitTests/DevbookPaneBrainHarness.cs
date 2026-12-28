using System.Diagnostics;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Devbook.FileSystem.Instructions;
using Backlog.Modules.Devbook.Storage;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A Devbook pane composed the way the application hosts compose it, with a real
/// <see cref="BrainFolderSource"/> over a Brain folder this harness builds on disk,
/// beside a real repository devbook — so a test can put the pane on the Brain, on the
/// repository, or on either side of the switch, and read what it drew.
/// <para>
/// Every repository-side service reads its folders through
/// <see cref="RepositoryFolders"/>, which counts what it is asked. On the Brain the
/// pane must ask it nothing: no branch picker, no version check, no scenario load.
/// </para>
/// </summary>
internal sealed class DevbookPaneBrainHarness : IAsyncDisposable
{
    private DevbookPaneBrainHarness(
        TemporaryDirectory temp,
        BunitContext context,
        TestBrainSettings settings,
        BrainFolderSource brain,
        RecordingRepositoryFolders repositoryFolders,
        string repositoryAlias)
    {
        _temp = temp;
        Context = context;
        Settings = settings;
        Brain = brain;
        RepositoryFolders = repositoryFolders;
        RepositoryAlias = repositoryAlias;
    }

    private readonly TemporaryDirectory _temp;

    public string Root => _temp.Path;

    public BunitContext Context { get; }

    public TestBrainSettings Settings { get; }

    public BrainFolderSource Brain { get; }

    /// <summary>Show hidden, held in memory: off until a test or a press turns it on.</summary>
    public BrainShowHidden ShowHidden { get; } = new(store: null);

    /// <summary>The life lens, held in memory: All until a test or a press moves it.
    /// No <see cref="IBrainLives"/> is composed, so a note's life is its folders'.</summary>
    public BrainLifeLensChoice LifeLens { get; } = new(store: null);

    public RecordingRepositoryFolders RepositoryFolders { get; }

    public string RepositoryAlias { get; }

    /// <summary>The branch catalog the overview lists through, so a test can see
    /// that the Brain asked it nothing.</summary>
    public StubBranchCatalog Catalog { get; private set; } = new();

    /// <summary>The folder the Brain setting points at by default, created empty.</summary>
    public string BrainFolder => Path.Combine(Root, "Brain");

    /// <summary>
    /// A pane host. <paramref name="brainFolder"/> is the Brain setting: the
    /// harness's own folder by default, null for none set, or any path a test
    /// wants — one that does not exist, or one that is not a path at all.
    /// <paramref name="noteWriter"/> false composes no <see cref="IBrainNoteWriter"/>,
    /// as a host without Capture does. <paramref name="branchOverview"/> composes
    /// the branch overview the pane loads on opening a repository: on for a test
    /// asking whether the Brain starts that load, and off otherwise, because a
    /// load landing re-renders the pane under a test pressing tabs on the
    /// repository side, and a press between that render and its find goes to a
    /// handler the render replaced.
    /// </summary>
    public static DevbookPaneBrainHarness Create(string? brainFolder = DefaultFolder, bool noteWriter = true, bool branchOverview = false)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-brain-tests");
        var root = temp.Path;
        var clone = Path.Combine(root, "clone");
        WriteFile(clone, ".github/instructions/already-here.instructions.md", "---\napplyTo: \"**\"\n---\n\n# Already here\n");
        WriteFile(clone, ".arc42/01-introduction-and-goals.md", "# Introduction\n");

        var brainRoot = Path.Combine(root, "Brain");
        Directory.CreateDirectory(brainRoot);

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        // Search on as well, so its absence on the Brain is the pane's choice and
        // not the flag's.
        _ = featureSettings.SetEnabled(DevbookFeatures.Search, true);

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = clone,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHubSettings.SetRepositories([repository]).Value);

        var settings = new TestBrainSettings(ReferenceEquals(brainFolder, DefaultFolder) ? brainRoot : brainFolder);
        var brain = new BrainFolderSource(() => settings.BrainFolder);
        var repositoryFolders = new RecordingRepositoryFolders(new DevbookFolderSource(gitHubSettings, store));

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(store);
        var harness = new DevbookPaneBrainHarness(temp, context, settings, brain, repositoryFolders, repository.Alias);
        context.Services.AddSingleton<IBrainShowHidden>(harness.ShowHidden);
        context.Services.AddSingleton<IBrainLifeLensChoice>(harness.LifeLens);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton<IDevbookFolderSource>(repositoryFolders);
        context.Services.AddSingleton<IBrainFolderSource>(brain);
        context.Services.AddSingleton<IDevbookPersonalSource>(brain);
        context.Services.AddSingleton<IBrainSettings>(settings);
        if (noteWriter) context.Services.AddSingleton<IBrainNoteWriter>(new BrainNoteWriter(brain));
        context.Services.AddSingleton<IBrainBookShelf>(new BrainBookShelf(brain));
        context.Services.AddBrainPane();
        var git = new ScriptedGitRepositoryService();
        context.Services.AddSingleton<ILocalGitRepositoryService>(git);
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        var catalog = new StubBranchCatalog { Branches = { "main" } };
        context.Services.AddSingleton<IGitHubBranchCatalog>(catalog);
        if (branchOverview)
        {
            context.Services.AddSingleton<IGitHubBranchComparison>(new ScriptedBranchComparisons());
            context.Services.AddSingleton<DevbookBranchComparisons>();
            context.Services.AddSingleton<DevbookBranchOverview>();
        }
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<PendingEdits>();
        context.Services.AddSingleton(new DevbookScenarioStore(repositoryFolders));
        context.Services.AddSingleton<Arc42DevbookStore>();

        // The whole-devbook readings: the search of either side, and the Brain's atlas.
        context.Services.AddSingleton<DevbookAtlasService>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());
        context.Services.AddSingleton<IDevbookSearch>(sp => new DevbookFullTextSearch(sp.GetRequiredService<IDevbookFolderSource>()));

        harness.Catalog = catalog;
        return harness;
    }

    /// <summary>Stands for "the harness's own Brain folder" in <see cref="Create"/>,
    /// so that null can mean no folder set.</summary>
    private const string DefaultFolder = "<harness>";

    /// <summary>Writes a file into the Brain folder.</summary>
    public string WriteNote(string relativePath, string content) => WriteFile(BrainFolder, relativePath, content);

    /// <summary>The pane on the Brain, which reaches it as the empty alias.</summary>
    public IRenderedComponent<DevbookPane> RenderBrain() => Render(string.Empty);

    public IRenderedComponent<DevbookPane> Render(string? repositoryAlias) =>
        Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, repositoryAlias));

    /// <summary>The section tabs, by their labels, in strip order.</summary>
    public static IReadOnlyList<string> Tabs(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll(".devbook-stack__nav-item").Select(tab => tab.TextContent.Trim())];

    /// <summary>Presses the section tab labelled <paramref name="label"/>. The tab is
    /// found and pressed in one turn of the renderer, and the press is awaited. The
    /// pane is still landing its Brain reads, and a render between a find and a
    /// separate press would leave the click on a stale handler, per
    /// <c>tests/Shared/RaceSafeTestHelpers.cs</c>.</summary>
    public static void PressTab(IRenderedComponent<DevbookPane> component, string label) =>
        component.InvokeAsync(() => component.FindAll(".devbook-stack__nav-item")
                .Single(tab => tab.TextContent.Trim() == label)
                .ClickAsync(new MouseEventArgs()))
            .GetAwaiter().GetResult();

    /// <summary>
    /// Deletes the Brain folder from under the pane — a drive unmounted, the
    /// folder renamed — retrying while something still holds a file in it.
    /// </summary>
    public void DeleteBrainFolder() => WhileHeld(() => Directory.Delete(BrainFolder, recursive: true));

    private static string WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WhileHeld(() => File.WriteAllText(path, content));
        return path;
    }

    /// <summary>
    /// Runs a change to the Brain folder on disk, again for a few seconds while
    /// another handle holds the file. The pane reads the Brain off the renderer's
    /// thread — <c>CONVENTIONS.md</c> for its areas, the open note for its body —
    /// and on Windows a file being read with <see cref="FileShare.Read"/> can be
    /// neither replaced nor deleted, so a test that changes a file the pane is
    /// still reading met "being used by another process". A virus scanner or the
    /// search indexer opening a file just written does the same. The change the
    /// test makes is the same; only its timing gives way.
    /// <para>
    /// Synchronous, because the harness's writers are and so are their many callers. The
    /// wait between tries is on the running test's cancellation token, so a cancelled run
    /// stops at once rather than sitting out the patience. It blocks its thread only while
    /// a file is held, which is the rare case.
    /// </para>
    /// </summary>
    private static void WhileHeld(Action change)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            try
            {
                change();
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && elapsed.Elapsed < HeldPatience)
            {
                if (cancellationToken.WaitHandle.WaitOne(HeldRetryInterval)) cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private static readonly TimeSpan HeldPatience = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan HeldRetryInterval = TimeSpan.FromMilliseconds(25);

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        _temp.Dispose();
    }
}

/// <summary>The Brain setting, held in memory and announced the way the real store
/// announces it.</summary>
internal sealed class TestBrainSettings(string? folder) : IBrainSettings
{
    public string? BrainFolder { get; private set; } = folder;

    public string? TrySetBrainFolder(string? path)
    {
        BrainFolder = string.IsNullOrWhiteSpace(path) ? null : path;
        Changed?.Invoke();
        return null;
    }

    public event Action? Changed;
}

/// <summary>The repository devbook source, counting every question it is asked.</summary>
// Differs from StubFolderSource: wraps another source and counts every question, and can hold one key's listing.
internal sealed class RecordingRepositoryFolders(IDevbookFolderSource inner) : IDevbookFolderSource
{
    private int _calls;
    private int _listingsHeld;

    /// <summary>How many times anything asked for a folder.</summary>
    public int Calls => Volatile.Read(ref _calls);

    public void Reset() => Interlocked.Exchange(ref _calls, 0);

    public event Action? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias)
    {
        Interlocked.Increment(ref _calls);
        return inner.Folders(repositoryAlias);
    }

    public IReadOnlyList<string> ReviewFolders(string? repositoryAlias) => inner.ReviewFolders(repositoryAlias);

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
    {
        Interlocked.Increment(ref _calls);
        return inner.Resolve(key, repositoryAlias);
    }

    /// <summary>What a listing of the alias it is given waits for; null for nothing.</summary>
    public Func<string?, Task>? BeforeListing { get; set; }

    /// <summary>What a read of the folder and alias it is given waits for; null for nothing.</summary>
    public Func<string, string?, Task>? BeforeContent { get; set; }

    public async Task<DevbookFolderLocation> PrepareContentAsync(
        string key,
        string? repositoryAlias = null,
        IReadOnlyCollection<string>? relativePaths = null,
        CancellationToken cancellationToken = default)
    {
        if (BeforeContent is { } before) await before(key, repositoryAlias);
        return Resolve(key, repositoryAlias);
    }

    /// <summary>When set, the listing of that key waits for the task; the pane's menu load is what
    /// lists a review folder, so holding one holds the menu alone.</summary>
    public (string Key, Task Release)? HeldListing { get; set; }

    /// <summary>How many listings have waited on <see cref="HeldListing"/>.</summary>
    public int ListingsHeld => Volatile.Read(ref _listingsHeld);

    public async Task<DevbookFolderLocation> PrepareListingAsync(string key, string? repositoryAlias = null, CancellationToken cancellationToken = default)
    {
        if (BeforeListing is { } before) await before(repositoryAlias);

        if (HeldListing is { } held && held.Key == key)
        {
            Interlocked.Increment(ref _listingsHeld);
            await held.Release.WaitAsync(cancellationToken);
        }

        return Resolve(key, repositoryAlias);
    }

    public void NotifyContentChanged() => inner.NotifyContentChanged();
}
