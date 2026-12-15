using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;

using Bunit;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory tab's screens (local ADR 0081 §2) over the real configuration use case and an
/// in-memory store: the map of the window's repository seeded on first open, the plus that adds
/// a gate, Implement and Review drawn together, the panel's fields, the Grid's cells, New lane
/// and the validity chip with its problems — and every edit saved without a Save button, a
/// valid one as the next version and an invalid one as a draft beside the live version.
/// </summary>
public sealed class FactorySurfaceTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryConfigurationStore _store = new();
    private readonly FactoryConfigurations _configurations;
    private readonly FactorySurfaceWiring _wiring = new() { RepositoryAlias = () => Repository, Author = () => "Tester" };

    public FactorySurfaceTests()
    {
        _configurations = new FactoryConfigurations(_store, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)));
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(_configurations);
        _context.Services.AddSingleton(_wiring);
    }

    public void Dispose() => _context.Dispose();

    private IRenderedComponent<FactorySurface> RenderTab()
    {
        var cut = _context.Render<FactorySurface>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        return cut;
    }

    private static void Pick(IRenderedComponent<FactorySurface> cut, string laneAndStep)
    {
        var selector = $"[data-testid='factory-pick-{laneAndStep}']";
        cut.WaitForElement(selector).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(selector).GetAttribute("aria-pressed")));
    }

    // A click's render can land after Click() returns while the load's continuation is still
    // on the dispatcher, so every element is waited for rather than found.
    private int Versions => _store.Read(Repository)?.Versions.Count ?? 0;

    private FactoryMap Live => FactoryMap.TryParse(_store.Read(Repository)!.Live.Configuration)!;

    [Fact]
    public void With_no_repository_selected_the_tab_asks_for_one()
    {
        _wiring.RepositoryAlias = () => null;

        var cut = _context.Render<FactorySurface>();

        Assert.NotNull(cut.WaitForElement("[data-testid='factory-no-repository']"));
        Assert.Null(_store.Read(Repository));
    }

    [Fact]
    public void While_the_record_is_opening_the_tab_shows_loading_and_never_unreadable()
    {
        var opening = new OpeningConfigurations(_configurations);
        _context.Services.AddSingleton<IFactoryConfigurations>(opening);

        var cut = _context.Render<FactorySurface>();

        Assert.True(opening.WaitUntilEntered());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));

        opening.Release();

        cut.WaitForElement("[data-testid='factory-map']");
        Assert.Empty(cut.FindAll("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));
    }

    [Fact]
    public void A_loaded_record_whose_text_is_no_configuration_is_unreadable_only_once_open_returns()
    {
        _configurations.Open(Repository, "Tester");
        _store.Update(Repository, held => held! with
        {
            Versions = [.. held.Versions, held.Live with { Number = held.Live.Number + 1, Configuration = "this is not a factory configuration" }],
        });
        var opening = new OpeningConfigurations(_configurations);
        _context.Services.AddSingleton<IFactoryConfigurations>(opening);

        var cut = _context.Render<FactorySurface>();

        Assert.True(opening.WaitUntilEntered());
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-loading']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-unreadable']"));

        opening.Release();

        cut.WaitForElement("[data-testid='factory-unreadable']");
        Assert.Empty(cut.FindAll("[data-testid='factory-loading']"));
    }

    [Fact]
    public void The_first_open_seeds_the_default_lanes_and_draws_them_valid()
    {
        var cut = RenderTab();

        Assert.Equal(1, Versions);
        Assert.Equal("Valid", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim());
        Assert.Contains("v1 live", cut.WaitForElement("[data-testid='factory-version']").TextContent, StringComparison.Ordinal);
        Assert.Equal(Repository, cut.WaitForElement("[data-testid='factory-repository']").TextContent);
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-route']"));
        Assert.Equal("other kinds", cut.WaitForElement("[data-testid='factory-branch-feature']").TextContent);
        Assert.Equal("defect", cut.WaitForElement("[data-testid='factory-branch-bug']").TextContent);
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-step-feature-review']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-problems']"));
    }

    [Fact]
    public void The_plus_after_a_step_adds_the_gate_picked_and_saves_the_next_version()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-add-feature-review']").Click();
        Assert.Contains("after Review", cut.WaitForElement("[data-testid='factory-add-panel']").TextContent, StringComparison.Ordinal);

        cut.WaitForElement("[data-testid='factory-gate-approval']").Click();
        cut.WaitForElement("[data-testid='factory-insert-gate']").Click();

        cut.WaitForAssertion(() => Assert.Equal(2, Versions));
        var ids = Live.Lane("feature")!.Steps.Select(step => step.Id).ToList();
        Assert.Equal(ids.IndexOf("review") + 1, ids.IndexOf("approval"));
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-step-feature-approval']"));
        Assert.Contains("Approval", cut.WaitForElement("[data-testid='factory-step-panel']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pull_request_checks_gate_is_offered_only_after_Personal_Validation()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-add-feature-review']").Click();
        Assert.True(cut.WaitForElement("[data-testid='factory-gate-pr-checks']").HasAttribute("disabled"));

        cut.WaitForElement("[data-testid='factory-add-feature-personal-validation']").Click();
        cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid='factory-gate-pr-checks']").HasAttribute("disabled")));
    }

    [Fact]
    public void Implement_and_Review_at_the_same_time_are_drawn_in_one_box()
    {
        var cut = RenderTab();
        Assert.Empty(cut.FindAll("[data-testid='factory-pair-feature']"));

        Pick(cut, "feature-implement");
        cut.WaitForElement("[data-testid='factory-pair-together']").Click();

        // The map draws the edit at once and the store takes it off the render thread, so the
        // saved version is waited for on its own rather than read as soon as the box shows.
        cut.WaitForElement("[data-testid='factory-pair-feature']");
        cut.WaitForAssertion(() => Assert.Equal("together", Live.Lane("feature")!.Step("implement")!.WithReview));
        // No plus between the two: a gate there would split what works at once.
        Assert.Empty(cut.FindAll("[data-testid='factory-add-feature-implement']"));
    }

    [Fact]
    public void A_typed_agent_is_saved_when_the_field_is_left()
    {
        var cut = RenderTab();

        Pick(cut, "bug-implement");
        var agent = cut.WaitForElement("[data-testid='factory-field-agent'] input");
        agent.Input("csharp-coding:coding");
        agent.TriggerEvent("onfocusout", new FocusEventArgs());

        cut.WaitForAssertion(() => Assert.Equal("csharp-coding:coding", Live.Lane("bug")!.Step("implement")!.Agent));
        Assert.Contains("csharp-coding:coding", cut.WaitForElement("[data-testid='factory-step-bug-implement']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_limit_that_is_no_number_is_refused_beside_the_field_and_not_saved()
    {
        var cut = RenderTab();

        Pick(cut, "feature-review");
        var limit = cut.WaitForElement("[data-testid='factory-field-limit'] input");
        limit.Input("lots");
        limit.TriggerEvent("onfocusout", new FocusEventArgs());

        cut.WaitForAssertion(() => Assert.Contains("number of rounds", cut.WaitForElement("[data-testid='factory-field-limit']").TextContent, StringComparison.Ordinal));
        Assert.Equal(1, Versions);
    }

    [Fact]
    public void The_Grid_edits_a_step_in_its_cell()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        Assert.NotNull(cut.WaitForElement("[data-testid='factory-grid']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-map']"));

        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        cut.WaitForElement("[data-testid='factory-cell-effort-bug-implement'] select").Change("high");

        cut.WaitForAssertion(() => Assert.Equal("high", Live.Lane("bug")!.Step("implement")!.Effort));
        // A block that takes no agent offers no cell to type one in.
        Assert.True(cut.WaitForElement("[data-testid='factory-cell-agent-bug-personal-validation'] input").HasAttribute("disabled"));
    }

    [Fact]
    public void A_model_picked_from_the_panel_s_suggestions_is_saved_at_once()
    {
        var cut = RenderTab();

        Pick(cut, "bug-implement");
        cut.WaitForElement("[data-testid='factory-field-model'] input").Click();
        var options = cut.WaitForElements("[data-testid^='factory-field-model-option-']");
        Assert.Equal(FactoryMap.Models, options.Select(option => option.TextContent.Trim()));

        // No focusout: the pick alone saves, and the focus stays in the field.
        options.Single(option => option.TextContent.Trim() == "sonnet").Click();

        cut.WaitForAssertion(() => Assert.Equal("sonnet", Live.Lane("bug")!.Step("implement")!.Model));
    }

    [Fact]
    public void An_agent_picked_in_a_Grid_cell_is_saved_at_once()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        var cell = "factory-cell-agent-bug-implement";
        cut.WaitForElement($"[data-testid='{cell}'] input").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        var options = cut.WaitForElements($"[data-testid^='{cell}-option-']");
        Assert.Equal(FactoryMap.Agents, options.Select(option => option.TextContent.Trim()));

        options.Single(option => option.TextContent.Trim() == "csharp-coding:coding").Click();

        cut.WaitForAssertion(() => Assert.Equal("csharp-coding:coding", Live.Lane("bug")!.Step("implement")!.Agent));
        Assert.Equal("session", cut.WaitForElement("[data-testid='factory-cell-model-bug-implement'] input").GetAttribute("placeholder"));
    }

    [Fact]
    public void A_block_that_takes_no_agent_opens_no_suggestions()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-view-grid']").Click();
        cut.WaitForElement("[data-testid='factory-grid-lane-bug']").Click();
        cut.WaitForElement("[data-testid='factory-cell-agent-bug-personal-validation'] input").Click();

        Assert.Empty(cut.FindAll("[data-testid='factory-cell-agent-bug-personal-validation-list']"));
        Assert.False(cut.Find("[data-testid='factory-cell-agent-bug-personal-validation'] input").HasAttribute("placeholder"));
    }

    [Fact]
    public void A_new_lane_stays_a_draft_with_its_problem_listed_until_it_takes_a_kind()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-new-lane']").Click();

        cut.WaitForAssertion(() => Assert.Equal("1 problem", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim()));
        Assert.Contains("New lane takes no kind yet", cut.WaitForElement("[data-testid='factory-problems']").TextContent, StringComparison.Ordinal);
        cut.WaitForAssertion(() => Assert.NotNull(_store.Read(Repository)!.Draft));
        Assert.Equal(1, Versions);
        Assert.Contains("runs use v1", cut.WaitForElement("[data-testid='factory-version']").TextContent, StringComparison.Ordinal);

        // The lane panel is open on the new lane; taking refactor from Feature makes it valid.
        cut.WaitForElement("[data-testid='factory-kind-refactor'] input").Change(true);

        cut.WaitForAssertion(() => Assert.Equal("Valid", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.Null(_store.Read(Repository)!.Draft));
        Assert.Equal(2, Versions);
    }

    [Fact]
    public void Which_lane_routes_a_kind_to_another_lane()
    {
        var cut = RenderTab();

        cut.WaitForElement("[data-testid='factory-route']").Click();
        cut.WaitForElement("[data-testid='factory-route-config'] select").Change("bug");

        cut.WaitForAssertion(() => Assert.Contains("config", Live.Lane("bug")!.Kinds));
        Assert.DoesNotContain("config", Live.Lane("feature")!.Kinds);
    }

    [Fact]
    public void A_gate_limited_to_the_default_branch_wears_its_condition_on_the_map()
    {
        var cut = RenderTab();

        Pick(cut, "bug-personal-validation");
        cut.WaitForElement("[data-testid='factory-field-when'] select").Change("default");

        cut.WaitForAssertion(() => Assert.Equal(FactoryMap.DefaultBranch, Live.Lane("bug")!.Step("personal-validation")!.AppliesTarget));
        Assert.Contains("if target is the default branch", cut.WaitForElement("[data-testid='factory-step-bug-personal-validation']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_left_on_another_visit_opens_with_its_problems()
    {
        var seeded = _configurations.Open(Repository, "Tester");
        var map = FactoryMap.TryParse(seeded.Live.Configuration)!;
        _configurations.Save(Repository, map.SetBudget("bug", "review", null), "Tester");

        var cut = RenderTab();

        Assert.Equal("1 problem", cut.WaitForElement("[data-testid='factory-validity']").TextContent.Trim());
        Assert.Contains("Bug lane, Review goes back without a limit.", cut.WaitForElement("[data-testid='factory-problems']").TextContent, StringComparison.Ordinal);
    }

    /// <summary>The real use case, with <see cref="Open"/> held until the test releases it, so
    /// the tab can be looked at while the record is still being read.</summary>
    private sealed class OpeningConfigurations(IFactoryConfigurations inner) : IFactoryConfigurations
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool WaitUntilEntered() => _entered.Task.Wait(TimeSpan.FromSeconds(5));

        public void Release() => _release.TrySetResult();

        public FactoryConfigurationRecord? Get(string repositoryAlias) => inner.Get(repositoryAlias);

        public FactoryConfigurationRecord Open(string repositoryAlias, string by)
        {
            _entered.TrySetResult();
            _release.Task.Wait(TimeSpan.FromSeconds(10));
            return inner.Open(repositoryAlias, by);
        }

        public FactorySaveResult Save(string repositoryAlias, string configuration, string by) => inner.Save(repositoryAlias, configuration, by);

        public FactorySaveResult Revert(string repositoryAlias, int version, string by) => inner.Revert(repositoryAlias, version, by);
    }
}
