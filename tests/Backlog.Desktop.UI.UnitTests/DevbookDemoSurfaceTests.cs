using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;
using Backlog.SharedKernel.Devbook;

using Backlog.Tests;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A page's click demo in a window of its own (local ADR 0043 §4): the query names the
/// repository, the page and the demo, and the window shows that demo alone, filled, at
/// the place it was opened on — or an empty state, reading no file, for a demo the page
/// does not offer.
/// </summary>
public sealed class DevbookDemoSurfaceTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string FeaturesDemo = "<!doctype html><html><body>tasks features demo</body></html>";
    private const string DemoPath = ".domain/tasks/features.demo.html";

    private const string Context = """
        # Tasks

        ```meta
        type: context
        status: draft
        index: root
        ```

        The tasks context.
        """;

    private const string Features = """
        # Features

        ```meta
        type: features
        status: draft
        ```

        ## Capture

        ```meta
        type: feature
        status: draft
        demo: [.devbook/domain/tasks/features.demo.html#walkthrough/capture, .devbook/domain/tasks/features.demo.html#inbox]
        ```

        Write a task down.
        """;

    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task The_window_shows_the_named_demo_alone_filled_at_the_place_it_was_opened_on()
    {
        await using var harness = CreateHarness();

        var surface = harness.Render(Query(harness.RepositoryAlias, "tasks/features.md", DemoPath, "inbox"));

        surface.WaitForAssertion(() => Assert.Single(surface.FindAll("[data-testid='demo-view']")), Patience);
        Assert.Contains("demo-view--fill", surface.Find("[data-testid='demo-view']").ClassList);
        Assert.Equal(["walkthrough/capture", "inbox"], surface.FindAll("[data-testid='demo-view-place']").Select(place => place.TextContent.Trim()));
        Assert.Equal("true", surface.FindAll("[data-testid='demo-view-place']")[1].GetAttribute("aria-pressed"));
        Assert.Empty(surface.FindAll("[data-testid='demo-view-window']"));
        await Polling.WaitUntilAsync(() => Task.FromResult(Loaded(harness) is [FeaturesDemo]), () => "The demo was not handed to its frame once.");
    }

    [Fact]
    public async Task The_window_takes_the_demo_s_file_name_as_its_title()
    {
        await using var harness = CreateHarness();

        var surface = harness.Render(Query(harness.RepositoryAlias, "tasks/features.md", DemoPath, null));

        surface.WaitForAssertion(() => Assert.Equal(["features.demo.html"], harness.Windows.Titles), Patience);
    }

    [Fact]
    public async Task A_demo_the_page_does_not_offer_shows_the_empty_state_and_reads_only_the_page_s_demos()
    {
        await using var harness = CreateHarness();
        File.WriteAllText(Path.Combine(harness.Root, ".domain", "tasks", "secret.html"), "<p>not a demo</p>");

        var surface = harness.Render(Query(harness.RepositoryAlias, "tasks/features.md", ".domain/tasks/secret.html", null));

        surface.WaitForAssertion(() => Assert.Single(surface.FindAll("[data-testid='devbook-demo-surface-empty']")), Patience);
        Assert.Empty(surface.FindAll("[data-testid='demo-view']"));
        Assert.NotEmpty(harness.Reader.Read);
        Assert.All(harness.Reader.Read, path => Assert.EndsWith("features.demo.html", path, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(harness.Windows.Titles);
    }

    [Theory]
    [InlineData("JSdotNet/Missing", "tasks/features.md")]
    [InlineData(null, "missing/features.md")]
    public async Task An_unknown_repository_or_page_shows_the_empty_state_and_reads_no_file(string? scope, string page)
    {
        await using var harness = CreateHarness();

        var surface = harness.Render(Query(scope ?? harness.RepositoryAlias, page, DemoPath, null));

        surface.WaitForAssertion(() => Assert.Single(surface.FindAll("[data-testid='devbook-demo-surface-empty']")), Patience);
        Assert.Empty(harness.Reader.Read);
    }

    [Fact]
    public async Task A_query_without_a_demo_shows_the_empty_state()
    {
        await using var harness = CreateHarness();
        var query = Query(harness.RepositoryAlias, "tasks/features.md", DemoPath, null);
        query.Remove(DevbookDemoSurfaceQuery.Demo);

        var surface = harness.Render(query);

        surface.WaitForAssertion(() => Assert.Single(surface.FindAll("[data-testid='devbook-demo-surface-empty']")), Patience);
        Assert.Empty(harness.Reader.Read);
    }

    [Fact]
    public async Task A_change_to_the_devbook_folder_reads_the_demo_again()
    {
        await using var harness = CreateHarness();
        harness.Render(Query(harness.RepositoryAlias, "tasks/features.md", DemoPath, null));
        await Polling.WaitUntilAsync(() => Task.FromResult(Loaded(harness).Count == 1), () => "The demo was never loaded.");

        const string Saved = "<!doctype html><html><body>tasks features demo, saved</body></html>";
        File.WriteAllText(Path.Combine(harness.Root, ".domain", "tasks", "features.demo.html"), Saved);
        harness.Source.NotifyContentChanged();

        await Polling.WaitUntilAsync(() => Task.FromResult(Loaded(harness) is [.., var last] && Equals(last, Saved)), () => "The saved demo was never loaded.");
    }

    /// <summary>Every document handed to the frame, in order: the load runs after the
    /// render, so a wait on renders alone would miss it.</summary>
    private static List<object?> Loaded(Harness harness) =>
        [.. harness.Context.JSInterop.Invocations["backlogDemos.load"].Select(load => load.Arguments[2])];

    private static Dictionary<string, string> Query(string alias, string page, string demo, string? place) =>
        DevbookDemoSurfaceQuery.For(alias, page, demo, place);

    private Harness CreateHarness()
    {
        var temp = new TemporaryDirectory("backlog-devbook-demo-surface");
        _temps.Add(temp);
        var root = temp.Path;
        var tasks = Path.Combine(root, ".domain", "tasks");
        Directory.CreateDirectory(tasks);
        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts.\n");
        File.WriteAllText(Path.Combine(tasks, "context.md"), Context);
        File.WriteAllText(Path.Combine(tasks, "features.md"), Features);
        File.WriteAllText(Path.Combine(tasks, "features.demo.html"), FeaturesDemo);

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(repositories) with
        {
            CloneDirectory = root,
            DevbookFolders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" })]
        };
        Assert.IsType<Ok>(gitHub.SetRepositories([repository]).Value);

        var source = new DevbookFolderSource(gitHub, settings);
        var reader = new RecordingChapterFileReader();
        var windows = new RecordingDemoWindows();

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IDevbookFolderSource>(source);
        context.Services.AddSingleton(new DomainDevbookStore(source));
        context.Services.AddSingleton<DevbookChapterFileReader>(reader);
        context.Services.AddSingleton<IDevbookDemoWindows>(windows);

        return new Harness(context, repository.Alias, root, source, reader, windows);
    }

    public void Dispose()
    {
        foreach (var temp in _temps)
        {
            temp.Dispose();
        }
    }

    /// <summary>Every file the demos were read from, in order.</summary>
    private sealed class RecordingChapterFileReader : DevbookChapterFileReader
    {
        public List<string> Read { get; } = [];

        internal override Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
        {
            lock (Read) Read.Add(path);
            return base.ReadAllTextAsync(path, cancellationToken);
        }
    }

    /// <summary>The titles the window was given.</summary>
    private sealed class RecordingDemoWindows : IDevbookDemoWindows
    {
        public List<string> Titles { get; } = [];

        public bool CanOpen => true;

        public void Open(string repositoryAlias, string page, string demoPath, string? place)
        {
        }

        public void SetTitle(string title) => Titles.Add(title);
    }

    private sealed record Harness(
        BunitContext Context,
        string RepositoryAlias,
        string Root,
        DevbookFolderSource Source,
        RecordingChapterFileReader Reader,
        RecordingDemoWindows Windows) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookDemoSurface> Render(IReadOnlyDictionary<string, string> query) =>
            Context.Render<DevbookDemoSurface>(parameters => parameters.Add(surface => surface.Query, query));

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
