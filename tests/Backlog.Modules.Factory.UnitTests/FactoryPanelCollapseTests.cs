using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;
using Backlog.SharedKernel;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory map's settings panel collapses to a rail so the map has the pane's full width
/// (local ADR 0094 §23): the collapse and the rail that reopens it, every selection the person
/// makes opening it again, the Autonomy button opening it as well, and the choice remembered
/// through the host's <see cref="IFactoryViewPreferences"/> — held in the tab when the host
/// keeps none.
/// </summary>
public sealed class FactoryPanelCollapseTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";
    private const string Panel = "[data-testid='factory-panel']";
    private const string Main = "main.factory-pane__main";
    private const string Collapse = "[data-testid='factory-panel-collapse']";
    private const string Expand = "[data-testid='factory-panel-expand']";

    private readonly BunitContext _context = new();
    private readonly FakeViewPreferences _preferences = new();

    public FactoryPanelCollapseTests()
    {
        _context.Services.AddFactoryUseCases();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var autonomy = new FactoryAutonomy(new InMemoryAutonomyStore(), new FakeFacts(), new FakeConsent(), time);
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(new InMemoryFactoryLocalStore(), new FakeConfigurationFiles(), time));
        _context.Services.AddSingleton<IFactoryAutonomy>(autonomy);
        _context.Services.AddSingleton<IAutonomyLevelChanges>(autonomy);
        _context.Services.AddSingleton(new FactorySurfaceWiring { RepositoryAlias = () => Repository, Author = () => "Tester" });
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<FactorySurface> RenderTab(bool withPreferences = true)
    {
        if (withPreferences) _context.Services.AddSingleton<IFactoryViewPreferences>(_preferences);
        var cut = _context.Render<FactorySurface>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        return cut;
    }

    private static void AssertCollapsed(IRenderedComponent<FactorySurface> cut)
    {
        cut.WaitForAssertion(() => Assert.True(cut.Find(Panel).HasAttribute("hidden")));
        Assert.Contains("factory-pane__main--full", cut.Find(Main).ClassList);
        Assert.Contains("factory-pane__body--panel-collapsed", cut.Find(".factory-pane__body").ClassList);
        var rail = cut.Find(Expand);
        Assert.Equal("false", rail.GetAttribute("aria-expanded"));
        Assert.Equal("factory-panel", rail.GetAttribute("aria-controls"));
        Assert.Equal("Show settings panel", rail.GetAttribute("aria-label"));
    }

    private static void AssertExpanded(IRenderedComponent<FactorySurface> cut)
    {
        cut.WaitForAssertion(() => Assert.False(cut.Find(Panel).HasAttribute("hidden")));
        Assert.DoesNotContain("factory-pane__main--full", cut.Find(Main).ClassList);
        Assert.DoesNotContain("factory-pane__body--panel-collapsed", cut.Find(".factory-pane__body").ClassList);
        Assert.Empty(cut.FindAll(Expand));
    }

    private static void CollapsePanel(IRenderedComponent<FactorySurface> cut)
    {
        cut.WaitForElement(Collapse).Click();
        AssertCollapsed(cut);
    }

    [Fact]
    public void The_panel_is_expanded_by_default_with_its_collapse_button()
    {
        var cut = RenderTab();

        AssertExpanded(cut);
        var collapse = cut.Find(Collapse);
        Assert.Equal("Hide settings panel", collapse.TextContent.Trim());
        Assert.Equal("true", collapse.GetAttribute("aria-expanded"));
        Assert.Equal("factory-panel", collapse.GetAttribute("aria-controls"));
        Assert.Empty(_preferences.Set);
    }

    [Fact]
    public void Collapsing_hides_the_panel_gives_the_map_the_width_and_is_remembered()
    {
        var cut = RenderTab();

        CollapsePanel(cut);

        Assert.Equal([true], _preferences.Set);
        // Hidden, not removed: the controls naming it still resolve.
        Assert.Single(cut.FindAll("#factory-panel"));
    }

    [Fact]
    public void The_rail_reopens_the_panel_and_remembers_it_open()
    {
        var cut = RenderTab();
        CollapsePanel(cut);

        cut.Find(Expand).Click();

        AssertExpanded(cut);
        Assert.Equal([true, false], _preferences.Set);
    }

    [Fact]
    public void Picking_a_step_on_the_map_reopens_the_panel_on_that_step()
    {
        var cut = RenderTab();
        CollapsePanel(cut);

        cut.WaitForElement("[data-testid='factory-pick-feature-review']").Click();

        AssertExpanded(cut);
        Assert.Contains("Review", cut.WaitForElement("[data-testid='factory-step-panel']").TextContent, StringComparison.Ordinal);
        Assert.False(_preferences.PanelCollapsed);
    }

    [Fact]
    public void The_autonomy_button_reopens_the_panel_and_reads_expanded_only_while_it_shows_autonomy()
    {
        var cut = RenderTab();
        cut.WaitForElement("[data-testid='factory-autonomy']").Click();
        cut.WaitForElement("[data-testid='factory-autonomy-panel']");
        Assert.Equal("true", cut.Find("[data-testid='factory-autonomy']").GetAttribute("aria-expanded"));

        CollapsePanel(cut);
        Assert.Equal("false", cut.Find("[data-testid='factory-autonomy']").GetAttribute("aria-expanded"));

        cut.Find("[data-testid='factory-autonomy']").Click();

        AssertExpanded(cut);
        cut.WaitForElement("[data-testid='factory-autonomy-panel']");
        Assert.Equal("true", cut.Find("[data-testid='factory-autonomy']").GetAttribute("aria-expanded"));
        Assert.False(_preferences.PanelCollapsed);
    }

    [Fact]
    public void A_remembered_collapse_renders_collapsed_and_the_first_selection_keeps_it_so()
    {
        _preferences.PanelCollapsed = true;

        var cut = RenderTab();

        AssertCollapsed(cut);
        // The tab still selected its first editable step, behind the rail.
        Assert.NotEmpty(cut.FindAll("[data-testid='factory-step-panel']"));
        Assert.Empty(_preferences.Set);
    }

    [Fact]
    public void Without_view_preferences_the_panel_is_expanded_and_collapses_in_the_tab()
    {
        var cut = RenderTab(withPreferences: false);

        AssertExpanded(cut);
        CollapsePanel(cut);
        cut.Find(Expand).Click();
        AssertExpanded(cut);
    }

    private sealed class FakeViewPreferences : IFactoryViewPreferences
    {
        public bool PanelCollapsed { get; set; }

        public List<bool> Set { get; } = [];

        public void SetPanelCollapsed(bool collapsed)
        {
            Set.Add(collapsed);
            PanelCollapsed = collapsed;
        }
    }

    private sealed class InMemoryAutonomyStore : IFactoryAutonomyStore
    {
        private readonly Dictionary<string, AutonomyRecord> _records = new(StringComparer.Ordinal);

        public AutonomyRecord? Read(string repositoryAlias) =>
            _records.GetValueOrDefault(FactoryConfigurationIds.AliasKey(repositoryAlias));

        public AutonomyRecord? Update(string repositoryAlias, Func<AutonomyRecord?, AutonomyRecord?> change)
        {
            var key = FactoryConfigurationIds.AliasKey(repositoryAlias);
            var held = _records.GetValueOrDefault(key);
            if (change(held) is not { } next) return held;

            _records[key] = next;
            return next;
        }

        public IReadOnlyList<AutonomyRecord> ListChangedSince(DateTimeOffset watermark) => [];
    }

    private sealed class FakeFacts : IAutonomyRepositoryFactsSource
    {
        public Task<AutonomyRepositoryFacts> ReadAsync(string repositoryAlias, CancellationToken cancellationToken = default) =>
            Task.FromResult(AutonomyRepositoryFacts.Unknown);
    }

    private sealed class FakeConsent : IUserConsent
    {
        public Task<UserConsentOutcome> VerifyAsync(string message, CancellationToken cancellationToken = default) =>
            Task.FromResult(UserConsentOutcome.Verified);

        public Task<UserConsentOutcome> VerifyEveryTimeAsync(string message, CancellationToken cancellationToken = default) =>
            Task.FromResult(UserConsentOutcome.Verified);
    }
}
