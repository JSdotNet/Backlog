using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A tab another context supplies to the Devbook pane (<see cref="DevbookSuppliedTab"/>), proved
/// with the one there is: the Factory's page (.devbook/domain/factory/features.md#in-the-devbook).
/// </summary>
public sealed class DevbookSuppliedTabTests
{
    private const string FactoryTab = "#tab-factory";
    private const string FactoryPage = "[data-testid='factory-pane']";
    private const string MenuColumn = ".devbook-stack__menu-column";
    private const string AtlasToggle = "[data-testid='devbook-atlas-toggle']";
    private const string SearchToggle = "[data-testid='devbook-search-toggle']";

    /// <summary>After every tab of the Devbook's own, Quality included.</summary>
    [Fact]
    public async Task Factory_is_the_last_tab_while_its_flag_is_on()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);

        var pane = harness.Render(harness.RepositoryAlias);

        pane.WaitForAssertion(() => Assert.Equal(
            ["Instructions", "Architecture", "Domain", "Technology", "Design", "AI", "Quality", "Factory"],
            DevbookPaneBrainHarness.Tabs(pane)));
        Assert.NotEmpty(pane.FindAll($"{FactoryTab} [data-testid='devbook-tab-icon-factory'].factory-icon"));
    }

    [Fact]
    public async Task Switching_the_flag_off_removes_the_tab()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);
        var pane = harness.Render(harness.RepositoryAlias).OpenSection("factory");
        pane.WaitForElement(FactoryPage);

        harness.Context.Services.SetFactory(false);

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll(FactoryTab));
            Assert.Empty(pane.FindAll(FactoryPage));
        });
        Assert.Equal("true", pane.Find("#tab-instructions").GetAttribute("aria-selected"));

        harness.Context.Services.SetFactory(true);

        pane.WaitForAssertion(() => Assert.Equal("Factory", DevbookPaneBrainHarness.Tabs(pane)[^1]));
    }

    [Fact]
    public async Task The_Brain_shows_no_supplied_tab()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plan.md", "# Plan\n");

        var pane = harness.RenderBrain();

        pane.WaitForAssertion(() => Assert.Contains("Work", DevbookPaneBrainHarness.Tabs(pane)));
        Assert.Empty(pane.FindAll(FactoryTab));
    }

    /// <summary>.devbook/domain/devbook/requirements.md#requirement-a-repository-with-nothing-to-browse-says-so</summary>
    [Fact]
    public async Task Only_a_supplied_tab()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);
        harness.Context.Services.LeaveNoDevbookFolder();

        var pane = harness.Render(harness.RepositoryAlias);

        pane.WaitForElement(FactoryPage);
        Assert.Equal(["Factory"], DevbookPaneBrainHarness.Tabs(pane));
        Assert.Equal("true", pane.Find(FactoryTab).GetAttribute("aria-selected"));
        Assert.Empty(pane.FindAll(".devbook-empty"));
        Assert.Empty(pane.FindAll(SearchToggle));
    }

    /// <summary>No chapter menu beside it and no atlas over it, however it is reached; the
    /// pane's own search stays offered.</summary>
    [Fact]
    public async Task A_supplied_tab_draws_whole()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);
        var pane = harness.Render(harness.RepositoryAlias).OpenSection("instructions");
        pane.WaitForElement(MenuColumn);
        await pane.ClickAsync(AtlasToggle);
        pane.WaitForAssertion(() => Assert.Equal("true", pane.Find(AtlasToggle).GetAttribute("aria-expanded")));

        pane.OpenSection("factory");

        pane.WaitForElement(FactoryPage);
        Assert.Empty(pane.FindAll(MenuColumn));
        Assert.Empty(pane.FindAll(AtlasToggle));
        Assert.NotEmpty(pane.FindAll(SearchToggle));
    }

    /// <summary>The switch turned off and on again while the reader opened the atlas on the tab
    /// the strip fell back to.</summary>
    [Fact]
    public async Task A_supplied_tab_that_comes_back_closes_the_atlas()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.SetFactory(true);
        var pane = harness.Render(harness.RepositoryAlias).OpenSection("domain");
        // A load that lands while the tab is away picks another one for good.
        pane.WaitForElement(".devbook-menu__item");
        pane.OpenSection("factory").WaitForElement(FactoryPage);
        harness.Context.Services.SetFactory(false);
        pane.WaitForElement(AtlasToggle);
        await pane.ClickAsync(AtlasToggle);
        pane.WaitForAssertion(() => Assert.Equal("true", pane.Find(AtlasToggle).GetAttribute("aria-expanded")));

        harness.Context.Services.SetFactory(true);

        pane.WaitForAssertion(() => Assert.Equal("true", pane.Find(FactoryTab).GetAttribute("aria-selected")));
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll(FactoryPage)));
        Assert.Empty(pane.FindAll(AtlasToggle));
    }

    /// <summary>Opened on a <c>scope</c> in a window scoped to another repository.</summary>
    [Fact]
    public async Task The_page_follows_the_panes_repository()
    {
        await using var harness = CreateHarness();
        harness.Context.Services.AddDevbookSurface();
        harness.Context.Services.AddScoped<ISurfaceNavigator, SurfaceNavigator>();
        harness.Context.Services.AddSingleton<IDevbookWindowScope>(new FixedWindowScope(harness.RepositoryAlias));
        harness.Context.Services.SetFactory(true);
        var other = AddRepository(harness, "JSdotNet/lets-bbq");

        var surface = harness.Context.Render<DevbookSurface>(parameters => parameters.Add(shown => shown.Query, Scoped("JSdotNet/lets-bbq")));
        await OpenFactoryAsync(surface);
        surface.WaitForAssertion(() => Assert.Equal(other, ShownRepository(surface)));

        surface.Render(parameters => parameters.Add(shown => shown.Query, Scoped("JSdotNet/Backlog")));

        surface.WaitForAssertion(() => Assert.Equal(harness.RepositoryAlias, ShownRepository(surface)));
    }

    private static Dictionary<string, string> Scoped(string scope) => new() { [DevbookSurfaceQuery.Scope] = scope };

    private static string ShownRepository(IRenderedComponent<DevbookSurface> surface) =>
        surface.Find("[data-testid='factory-repository']").TextContent;

    private static async Task OpenFactoryAsync(IRenderedComponent<DevbookSurface> surface)
    {
        surface.WaitForElement(FactoryTab);
        await surface.ClickAsync(FactoryTab);
    }

    private static string AddRepository(DevbookPaneBrainHarness harness, string fullName)
    {
        var settings = harness.Context.Services.GetRequiredService<GitHubSettingsStore>();
        var (parsed, errors) = GitHubSettings.ParseText(fullName);
        Assert.Empty(errors);
        var added = Assert.Single(parsed);
        Assert.IsType<Ok>(settings.SetRepositories([.. settings.Current.Repositories, added]).Value);
        return added.Alias;
    }

    /// <summary>The pane over a repository with every folder, the Factory's page supplied.</summary>
    private static DevbookPaneBrainHarness CreateHarness()
    {
        var harness = DevbookPaneBrainHarness.Create();
        _ = harness.Context.Services.AddFactoryPage();
        return harness;
    }
}
