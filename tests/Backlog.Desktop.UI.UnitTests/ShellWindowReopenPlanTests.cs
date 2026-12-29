using System.Diagnostics.CodeAnalysis;

using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Calendar.UI;
using Backlog.Modules.Insights.UI.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which remembered windows reopen at start (local ADR 0098 §7): every one whose
/// surface the catalog still offers, in the order they were remembered, and none whose
/// surface it no longer offers — those are dropped, so they are not tried again.
/// </summary>
public sealed class ShellWindowReopenPlanTests
{
    private sealed class Component;

    [Fact]
    public void Nothing_remembered_opens_nothing_and_drops_nothing()
    {
        var plan = ShellWindowReopenPlan.For<RememberedShellWindow>([], new Catalog("devbook"));

        Assert.Empty(plan.Open);
        Assert.Empty(plan.Drop);
    }

    [Fact]
    public void Every_remembered_window_on_offer_reopens_in_the_order_remembered_with_its_query_and_bounds()
    {
        var bounds = new ShellWindowBounds(10, 20, 800, 600, Maximized: true);
        RememberedShellWindow[] remembered =
        [
            new("second-pinned-first", "roadmap", new Dictionary<string, string>(), null),
            new("then-this", "devbook", new Dictionary<string, string> { ["chapter"] = "a.md" }, bounds),
        ];

        var plan = ShellWindowReopenPlan.For(remembered, new Catalog("devbook", "roadmap"));

        Assert.Equal(["second-pinned-first", "then-this"], plan.Open.Select(open => open.Window.Key));
        Assert.Equal("a.md", plan.Open[1].Request.Value("chapter"));
        Assert.Equal(bounds, plan.Open[1].Window.Bounds);
        Assert.Empty(plan.Drop);
    }

    [Fact]
    public void A_window_whose_surface_is_no_longer_offered_is_dropped_and_the_rest_still_reopen()
    {
        RememberedShellWindow[] remembered =
        [
            new("flag-off", "sessions", new Dictionary<string, string>(), null),
            new("kept", "devbook", new Dictionary<string, string>(), null),
            new("module-gone", "proposals", new Dictionary<string, string>(), null),
        ];

        var plan = ShellWindowReopenPlan.For(remembered, new Catalog("devbook"));

        Assert.Equal(["kept"], plan.Open.Select(open => open.Window.Key));
        Assert.Equal(["flag-off", "module-gone"], plan.Drop);
    }

    [Fact]
    public void A_window_remembered_as_the_devbook_on_the_brain_reopens_as_the_brain_at_its_own_bounds()
    {
        var bounds = new ShellWindowBounds(10, 20, 800, 600, Maximized: false);
        RememberedShellWindow[] remembered =
        [
            new("brain", "devbook", new Dictionary<string, string> { ["scope"] = "brain", ["chapter"] = "work/plan.md" }, bounds),
            new("repository", "devbook", new Dictionary<string, string> { ["scope"] = "JSdotNet/Backlog" }, null),
        ];

        var plan = ShellWindowReopenPlan.For(remembered, DevbookAndBrainCatalog.With(factoryOn: false));

        Assert.Equal(["brain", "devbook"], plan.Open.Select(open => open.Request.SurfaceId));
        Assert.Equal(new Dictionary<string, string> { ["chapter"] = "work/plan.md" }, plan.Open[0].Request.Query);
        Assert.Equal(("brain", bounds), (plan.Open[0].Window.Key, plan.Open[0].Window.Bounds));
        Assert.Empty(plan.Drop);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Remembered_on_the_Brain(bool lobesAtlas)
    {
        using var services = new ServiceCollection().AddAtlasSurface().BuildServiceProvider();
        var catalog = new SurfaceCatalog(services.GetServices<ShellSurface>(), new StubFeatureSettings(lobesAtlas));
        RememberedShellWindow[] remembered = [new("atlas", "atlas", new Dictionary<string, string> { ["scope"] = "brain" }, null)];

        var plan = ShellWindowReopenPlan.For(remembered, catalog);

        var request = Assert.Single(plan.Open).Request;
        Assert.Equal(("atlas", "brain"), (request.SurfaceId, request.Value("scope")));
        Assert.True(catalog.TryGet(request.SurfaceId, out var atlas));
        Assert.Contains("scope", atlas.QueryKeys ?? []);
        Assert.Empty(plan.Drop);
    }

    [Fact]
    public void Of_two_remembered_brain_windows_the_first_reopens_and_the_second_is_dropped()
    {
        RememberedShellWindow[] remembered =
        [
            new("first", "devbook", new Dictionary<string, string> { ["scope"] = "brain" }, null),
            new("one-devbook", "devbook", new Dictionary<string, string>(), null),
            new("second", "brain", new Dictionary<string, string>(), null),
            new("another-devbook", "devbook", new Dictionary<string, string>(), null),
        ];

        var plan = ShellWindowReopenPlan.For(remembered, DevbookAndBrainCatalog.With(factoryOn: false));

        Assert.Equal(["first", "one-devbook", "another-devbook"], plan.Open.Select(open => open.Window.Key));
        Assert.Equal(["second"], plan.Drop);
    }

    /// <summary>An earlier build opened as many windows on these as asked for.</summary>
    [Theory]
    [InlineData("calendar")]
    [InlineData("insights")]
    public void Of_two_remembered_windows_on_a_one_window_surface_the_first_reopens_and_the_second_is_dropped(string surface)
    {
        using var services = new ServiceCollection().AddCalendarSurface().AddInsightsSurface().BuildServiceProvider();
        var catalog = new SurfaceCatalog(services.GetServices<ShellSurface>(), new StubFeatureSettings(true));
        RememberedShellWindow[] remembered =
        [
            new("first", surface, new Dictionary<string, string> { ["scope"] = "docs,backlog" }, null),
            new("second", surface, new Dictionary<string, string>(), null),
        ];

        var plan = ShellWindowReopenPlan.For(remembered, catalog);

        var reopened = Assert.Single(plan.Open);
        Assert.Equal(("first", "docs,backlog"), (reopened.Window.Key, reopened.Request.Value("scope")));
        Assert.Equal(["second"], plan.Drop);
    }

    /// <summary>local ADR 0098 §7</summary>
    [Fact]
    public void A_window_remembered_as_factory_reopens_on_the_tab()
    {
        var bounds = new ShellWindowBounds(10, 20, 800, 600, Maximized: false);
        RememberedShellWindow[] remembered = [new("w1", "factory", new Dictionary<string, string> { ["scope"] = "docs" }, bounds)];

        var plan = ShellWindowReopenPlan.For(remembered, DevbookAndBrainCatalog.With(factoryOn: true));

        var window = Assert.Single(plan.Open);
        Assert.Equal(("w1", bounds), (window.Window.Key, window.Window.Bounds));
        Assert.Equal("devbook", window.Request.SurfaceId);
        Assert.Equal(new Dictionary<string, string> { ["scope"] = "docs", ["tab"] = "factory" }, window.Request.Query);
        Assert.Empty(plan.Drop);
    }

    [Fact]
    public void A_window_remembered_as_factory_is_dropped_while_its_flag_is_off()
    {
        RememberedShellWindow[] remembered = [new("w1", "factory", new Dictionary<string, string>(), null)];

        var plan = ShellWindowReopenPlan.For(remembered, DevbookAndBrainCatalog.With(factoryOn: false));

        Assert.Empty(plan.Open);
        Assert.Equal(["w1"], plan.Drop);
    }

    private sealed class Catalog(params string[] offered) : ISurfaceCatalog
    {
        public IReadOnlyList<ShellSurface> Surfaces =>
            [.. offered.Select((id, index) => new ShellSurface(id, id, ShellSurfaceGroup.Takeover, index, typeof(Component)))];

        public bool TryGet(string surfaceId, [NotNullWhen(true)] out ShellSurface? surface)
        {
            surface = Surfaces.FirstOrDefault(candidate => string.Equals(candidate.Id, surfaceId, StringComparison.Ordinal));
            return surface is not null;
        }
    }
}
