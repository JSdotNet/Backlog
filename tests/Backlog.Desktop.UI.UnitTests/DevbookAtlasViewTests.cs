using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Rendering the Brain's atlas view over a mode that answers a small map: what the pane
/// draws around the canvas, which bUnit does not run.
/// </summary>
public sealed class DevbookAtlasViewTests : IDisposable
{
    private const string Option = "[data-testid='graph-atlas-index-option']";

    private readonly BunitContext _context = new();
    private readonly StubMode _mode = new();

    public DevbookAtlasViewTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IDevbookFolderSource>(_mode.Folders);
        _context.Services.AddSingleton<DevbookAtlasService>();
    }

    [Fact]
    public void The_atlas_lists_every_note_of_the_Brain()
    {
        var component = Render();

        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll(Option).Count));
        Assert.Equal("Brain", component.Find(".devbook-atlas__heading h3").TextContent.Trim());
    }

    /// <summary>A rebuilt index is announced off the renderer's thread, and the reload it
    /// starts can fail. An unguarded handler would end the test run on its thread-pool
    /// throw; the last good read stays on screen instead.</summary>
    [Fact]
    public async Task A_Brain_that_cannot_be_read_after_a_change_leaves_the_last_atlas_on_screen()
    {
        var component = Render();
        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll(Option).Count));

        _mode.Fails = true;
        _mode.Folders.NotifyContentChanged();
        await component.InvokeAsync(() => { });

        Assert.Equal(2, _mode.Reads);
        Assert.Equal(3, component.FindAll(Option).Count);
    }

    /// <summary>Selecting a note opens the sheet on it, with the group as the eyebrow and the
    /// path as the line that tells two same-named notes apart; opening it from there hands the
    /// pane its path.</summary>
    [Fact]
    public void Selecting_a_note_opens_the_sheet_on_it_and_opens_it_from_there()
    {
        var opened = new List<string>();
        var component = Render(opened);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(Option)));
        Assert.Equal("false", component.Find("[data-testid='devbook-atlas-sheet']").GetAttribute("data-open"));

        component.Find($"{Option}[data-node-id='work/standup.md']").Click();

        var sheet = component.Find("[data-testid='devbook-atlas-sheet']");
        Assert.Equal("true", sheet.GetAttribute("data-open"));
        Assert.Equal("Work", sheet.QuerySelector(".detail-sheet__kicker")!.TextContent.Trim());
        Assert.Contains("work/standup.md", sheet.QuerySelector(".detail-sheet__lede")!.TextContent, StringComparison.Ordinal);

        component.Find("[data-testid='devbook-atlas-open-note']").Click();
        Assert.Equal(["work/standup.md"], opened);
    }

    [Fact]
    public void An_atlas_that_cannot_be_drawn_says_why()
    {
        _mode.Graph = DevbookAtlasGraph.Unavailable("The index has not been built yet.");

        var component = Render();

        component.WaitForAssertion(() => Assert.Contains("has not been built yet", component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll(Option));
    }

    private IRenderedComponent<DevbookAtlasView> Render(List<string>? opened = null) =>
        _context.Render<DevbookAtlasView>(parameters => parameters
            .Add(view => view.Mode, _mode)
            .Add(view => view.OnNavigateToNote, (string path) => opened?.Add(path)));

    public void Dispose() => _context.Dispose();

    /// <summary>A mode with an atlas and nothing else the view asks for.</summary>
    private sealed class StubMode : IDevbookPaneMode
    {
        public StubSource Folders { get; } = new();

        public bool Fails { get; set; }

        public int Reads { get; private set; }

        public DevbookAtlasGraph Graph { get; set; } = DevbookAtlasReader.Read(
            [
                new("projects/plan.md", "Plan", "projects", "file", string.Empty, "projects/plan.md", false),
                new("projects/plan.md#goals", "Goals", "projects", "chapter", string.Empty, "projects/plan.md", false),
                new("work/standup.md", "Standup", "work", "file", string.Empty, "work/standup.md", false)
            ],
            [new("contains", "projects/plan.md", "projects/plan.md#goals"), new("related", "projects/plan.md", "work/standup.md")]);

        public Task<DevbookAtlasGraph> ReadAtlasAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Fails ? Task.FromException<DevbookAtlasGraph>(new IOException("The Brain is gone.")) : Task.FromResult(Graph);
        }

        public IDevbookPersonalSource Source => Folders;
        public bool? IsSetUp => true;
        public bool ShowsHidden => false;
        public event Action? ShowsHiddenChanged { add { } remove { } }
        public RenderFragment? MenuHeadingTrailing => null;
        public RenderFragment? StripAction(DevbookPaneModeContext context) => null;
        public RenderFragment RenderTab(DevbookPaneModeTab tab) => _ => { };
        public RenderFragment RenderStatus(DevbookPaneModeStatus status, string? message) => _ => { };
        public DevbookRepositoryChapter? RepositoryChapterFor(string raw) => null;
    }

    private sealed class StubSource : IDevbookPersonalSource
    {
        private Action? _changed;

        // Announced once per change to the first listener: the view listens here and on the
        // repositories' source, which this stands for too.
        public event Action? Changed
        {
            add => _changed ??= value;
            remove => _changed = null;
        }

        public void NotifyContentChanged() => _changed?.Invoke();

        public string FolderKey => "brain";
        public string? Root => "brain";
        public bool RootPresent() => true;
        public IReadOnlyList<DevbookTab> Tabs() => [];
        public IReadOnlyList<DevbookTab> HiddenTabs() => [];
        public IReadOnlyList<DevbookConflictPair> ConflictPairs() => [];
        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => [];
        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => DevbookFolderLocation.Unavailable(key, "Not used here.");
    }
}
