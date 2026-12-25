using Backlog.Desktop.UI.Devbook.Extensions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Devbook surface opened on <c>chapter=&lt;path&gt;</c> (local ADR 0098 §9), as a
/// popped-out window, a <c>backlog://</c> link or the <c>open_window</c> tool opens
/// it: <c>scope=&lt;owner/name&gt;</c> reads that repository's chapter,
/// <c>scope=brain</c> the Brain note at that path, and no <c>scope</c> whatever the
/// window is scoped to.
/// </summary>
public sealed class DevbookSurfaceQueryTests
{
    private const string BuildingBlocks = ".arc42/05-building-block-view.md";

    [Fact]
    public async Task A_scope_naming_a_repository_by_owner_and_name_opens_that_repositorys_chapter()
    {
        await using var harness = CreateHarness();

        var surface = Render(harness, new()
        {
            [DevbookSurfaceQuery.Chapter] = BuildingBlocks,
            [DevbookSurfaceQuery.Scope] = "JSdotNet/Backlog",
        });

        WaitForRepositoryChapter(surface);
        Assert.Empty(surface.FindAll("[data-testid='devbook-brain-badge']"));
    }

    [Fact]
    public async Task A_scope_naming_the_brain_opens_the_note_at_that_path_in_the_brain_folder()
    {
        await using var harness = CreateHarness();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/standup.md", "# Standup\n\nToday.\n");
        harness.WriteNote("work/plan.md", "# Plan\n\nThe plan's own words.\n");

        var surface = Render(harness, new()
        {
            [DevbookSurfaceQuery.Chapter] = "work/plan.md",
            [DevbookSurfaceQuery.Scope] = DevbookSurfaceQuery.Brain,
        });

        surface.WaitForAssertion(() =>
        {
            Assert.NotEmpty(surface.FindAll("[data-testid='devbook-brain-badge']"));
            Assert.Contains("The plan's own words.", surface.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_scope_naming_the_brain_with_no_folder_set_asks_for_one()
    {
        await using var harness = CreateHarness(brainFolder: null);

        var surface = Render(harness, new()
        {
            [DevbookSurfaceQuery.Chapter] = "work/plan.md",
            [DevbookSurfaceQuery.Scope] = DevbookSurfaceQuery.Brain,
        });

        surface.WaitForElement("[data-testid='devbook-brain-first-use']");
        Assert.NotEmpty(surface.FindAll("[data-testid='devbook-brain-set-up']"));
        Assert.Empty(surface.FindAll("[data-testid='brain-note']"));
    }

    [Fact]
    public async Task No_scope_reads_the_windows_repository_scope()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddSingleton<IDevbookWindowScope>(new FixedWindowScope(harness.RepositoryAlias));

        var surface = Render(harness, new() { [DevbookSurfaceQuery.Chapter] = BuildingBlocks });

        WaitForRepositoryChapter(surface);
        Assert.Empty(surface.FindAll("[data-testid='devbook-brain-badge']"));
    }

    [Fact]
    public async Task No_scope_in_a_window_scoped_to_the_brain_opens_the_brain_note()
    {
        await using var harness = CreateHarness();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", "# Plan\n\nThe plan's own words.\n");
        harness.Context.Services.AddSingleton<IDevbookWindowScope>(new FixedWindowScope(BrainScope.Value));

        var surface = Render(harness, new() { [DevbookSurfaceQuery.Chapter] = "work/plan.md" });

        surface.WaitForAssertion(() =>
            Assert.Contains("The plan's own words.", surface.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));
    }

    /// <summary>A host that composes no window scope leaves a scopeless Devbook on
    /// the Brain, as the port says.</summary>
    [Fact]
    public async Task No_scope_and_no_window_scope_reads_the_brain()
    {
        await using var harness = CreateHarness();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", "# Plan\n\nThe plan's own words.\n");

        var surface = Render(harness, new() { [DevbookSurfaceQuery.Chapter] = "work/plan.md" });

        surface.WaitForAssertion(() =>
            Assert.Contains("The plan's own words.", surface.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal));
        Assert.Empty(surface.FindAll("[data-testid='arc42-chapter-file']"));
    }

    private const string FactoryPage = "[data-testid='factory-pane']";

    [Fact]
    public async Task A_tab_request_is_followed_once()
    {
        await using var harness = CreateHarness();
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(true);
        var surface = Render(harness, Tab("first"));
        surface.WaitForElement(FactoryPage);

        // Another tab picked by hand, and the same press handed on by a render of the shell,
        // then by the Devbook mounted again.
        await surface.ClickAsync("#tab-arc42");
        surface.WaitForAssertion(() => Assert.Empty(surface.FindAll(FactoryPage)));
        surface.Render(parameters => parameters.Add(shown => shown.Query, Tab("first")));
        Assert.Equal("true", surface.Find("#tab-arc42").GetAttribute("aria-selected"));
        var again = Render(harness, Tab("first"));
        again.WaitForElement(".devbook-stack__nav-item");
        Assert.Empty(again.FindAll(FactoryPage));

        surface.Render(parameters => parameters.Add(shown => shown.Query, Tab("second")));
        surface.WaitForElement(FactoryPage);

        static Dictionary<string, string> Tab(string request) => new()
        {
            [DevbookSurfaceQuery.Tab] = "factory",
            [DevbookSurfaceQuery.Scope] = "JSdotNet/Backlog",
            [DevbookSurfaceQuery.Request] = request,
        };
    }

    [Fact]
    public async Task A_tab_asked_for_from_the_Brain_opens_and_leaves_the_Brains_own_tab()
    {
        const string home = "[data-testid='devbook-stack'] .devbook-stack__nav-item[aria-selected='true']";
        await using var harness = CreateHarness();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n- Home — `home`\n");
        harness.WriteNote("work/plan.md", "# Plan\n");
        harness.WriteNote("home/garden.md", "# Garden\n");
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(true);
        var surface = Render(harness, Scoped("JSdotNet/Backlog"));
        surface.WaitForElement(".devbook-menu__item");
        await surface.ClickAsync("#tab-arc42");
        Show(Scoped(DevbookSurfaceQuery.Brain));
        surface.WaitForAssertion(() => Assert.Contains("Home", BrainTabs()));
        surface.WaitForElement(".devbook-menu__item");
        await surface.InvokeAsync(() => surface.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Home").Click());
        surface.WaitForAssertion(() => Assert.Equal("Home", surface.Find(home).TextContent.Trim()));

        var asked = Scoped("JSdotNet/Backlog");
        asked[DevbookSurfaceQuery.Tab] = "factory";
        Show(asked);

        surface.WaitForElement(FactoryPage);
        surface.WaitForElement(".devbook-stack__nav-item[id='tab-factory'][aria-selected='true']");
        Show(Scoped(DevbookSurfaceQuery.Brain));
        surface.WaitForAssertion(() => Assert.Equal("Home", surface.Find(home).TextContent.Trim()));

        void Show(Dictionary<string, string> query) => surface.Render(parameters => parameters.Add(shown => shown.Query, query));

        IEnumerable<string> BrainTabs() => surface.FindAll(".devbook-stack__nav-item").Select(tab => tab.TextContent.Trim());

        static Dictionary<string, string> Scoped(string scope) => new() { [DevbookSurfaceQuery.Scope] = scope };
    }

    [Fact]
    public async Task A_chapter_asked_with_a_tab_wins()
    {
        await using var harness = CreateHarness();
        _ = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(true);

        var surface = Render(harness, new()
        {
            [DevbookSurfaceQuery.Chapter] = BuildingBlocks,
            [DevbookSurfaceQuery.Tab] = "factory",
            [DevbookSurfaceQuery.Scope] = "JSdotNet/Backlog",
        });

        WaitForRepositoryChapter(surface);
        Assert.Empty(surface.FindAll(FactoryPage));
    }

    private static DevbookPaneBrainHarness CreateHarness(string? brainFolder = "<harness>")
    {
        var harness = brainFolder is null
            ? DevbookPaneBrainHarness.Create(brainFolder: null)
            : DevbookPaneBrainHarness.Create();

        // A second arc42 chapter, so opening it is not the section's first chapter
        // landing on its own.
        var chapter = Path.Combine(harness.Root, "clone", BuildingBlocks.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllText(chapter, "# Building block view\n\nThe blocks of the system.\n");

        harness.Context.Services.AddDevbookSurface();
        harness.Context.Services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
        return harness;
    }

    private static IRenderedComponent<DevbookSurface> Render(DevbookPaneBrainHarness harness, Dictionary<string, string> query) =>
        harness.Context.Render<DevbookSurface>(parameters => parameters
            .Add(surface => surface.Query, (IReadOnlyDictionary<string, string>)query));

    private static void WaitForRepositoryChapter(IRenderedComponent<DevbookSurface> surface) =>
        surface.WaitForAssertion(() =>
        {
            Assert.Equal(BuildingBlocks, surface.Find("[data-testid='arc42-chapter-file'] .file-view__path").TextContent);
            Assert.Contains("The blocks of the system.", surface.Find("[data-testid='arc42-chapter-file'] .file-view__body").TextContent, StringComparison.Ordinal);
        });
}
