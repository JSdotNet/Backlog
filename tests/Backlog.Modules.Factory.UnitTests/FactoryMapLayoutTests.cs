using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// How the Factory map draws its lanes, as <c>.devbook/design/interaction-guidelines.md#factory-map</c>
/// states it: Horizontal or Vertical beside Map and Grid, both remembered on the device; every
/// lane on the same slots, a role a lane skips a dashed slot; step cards naming the agent or
/// skill with its model and effort; the ready check a checkpoint pill; loops as brackets.
/// </summary>
public sealed class FactoryMapLayoutTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";
    private const string Map = "[data-testid='factory-map']";

    private readonly BunitContext _context = new();
    private readonly FakeConfigurationFiles _files = new();

    public FactoryMapLayoutTests()
    {
        var configurations = new FactoryConfigurations(new InMemoryFactoryLocalStore(), _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)));
        _context.Services.AddFactoryUseCases();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(configurations);
        _context.Services.AddSingleton(new FactorySurfaceWiring { Author = () => "Tester" });
    }

    public void Dispose() => _context.Dispose();

    private static FactoryMap DefaultLanes => FactoryMap.TryParse(FactoryContractResources.DefaultLanes)!;

    private IRenderedComponent<FactorySurface> RenderTab(FakeViewPreferences? preferences = null, bool map = true)
    {
        if (preferences is not null) _context.Services.AddSingleton<IFactoryViewPreferences>(preferences);
        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(map ? Map : "[data-testid='factory-grid']")));
        return cut;
    }

    private static string Testid(string id) => $"[data-testid='{id}']";

    private static string? Pressed(IRenderedComponent<FactorySurface> cut, string id) => cut.Find(Testid(id)).GetAttribute("aria-pressed");

    /// <summary>A switch button's state: the group is a radio group, so its buttons are radios.</summary>
    private static string? Checked(IRenderedComponent<FactorySurface> cut, string id) => cut.Find(Testid(id)).GetAttribute("aria-checked");

    // ---- the switch ------------------------------------------------------------------

    [Fact]
    public void The_map_opens_horizontal_and_vertical_redraws_it_top_to_bottom()
    {
        var cut = RenderTab();

        Assert.Equal("horizontal", cut.Find(Map).GetAttribute("data-orientation"));
        Assert.Equal("true", Checked(cut, "factory-orientation-horizontal"));
        Assert.Equal("false", Checked(cut, "factory-orientation-vertical"));

        cut.Find(Testid("factory-orientation-vertical")).Click();

        cut.WaitForAssertion(() => Assert.Equal("vertical", cut.Find(Map).GetAttribute("data-orientation")));
        Assert.Contains("factory-map--vertical", cut.Find(Map).ClassList);
        Assert.Equal("true", Checked(cut, "factory-orientation-vertical"));
    }

    [Fact]
    public void The_orientation_switch_shows_only_in_the_map_view()
    {
        var cut = RenderTab();

        cut.Find(Testid("factory-view-grid")).Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(Testid("factory-orientation"))));
        cut.Find(Testid("factory-view-map")).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(Testid("factory-orientation"))));
    }

    /// <summary>The header's switches carry the tab's own class, which takes the 44 px press
    /// strip, so the tab never restyles the library's toggle class.</summary>
    [Theory]
    [InlineData("factory-view-map")]
    [InlineData("factory-view-grid")]
    [InlineData("factory-orientation-horizontal")]
    [InlineData("factory-orientation-vertical")]
    public void A_header_switch_wears_the_tab_s_toggle_class(string id)
    {
        var cut = RenderTab();

        Assert.Contains("factory-pane__toggle", cut.Find(Testid(id)).ClassList);
    }

    [Fact]
    public void The_tab_opens_on_the_view_and_orientation_the_device_remembers()
    {
        var preferences = new FakeViewPreferences { View = FactoryView.Grid, Orientation = FactoryMapOrientation.Vertical };
        var cut = RenderTab(preferences, map: false);

        Assert.Empty(cut.FindAll(Map));
        cut.Find(Testid("factory-view-map")).Click();

        cut.WaitForAssertion(() => Assert.Equal("vertical", cut.Find(Map).GetAttribute("data-orientation")));
        Assert.Equal(FactoryView.Map, preferences.View);
    }

    [Fact]
    public void A_pressed_orientation_is_handed_to_the_device_s_preferences()
    {
        var preferences = new FakeViewPreferences();
        var cut = RenderTab(preferences);

        cut.Find(Testid("factory-orientation-vertical")).Click();
        cut.WaitForAssertion(() => Assert.Equal(FactoryMapOrientation.Vertical, preferences.Orientation));

        cut.Find(Testid("factory-orientation-horizontal")).Click();
        cut.WaitForAssertion(() => Assert.Equal(FactoryMapOrientation.Horizontal, preferences.Orientation));
    }

    // ---- branches --------------------------------------------------------------------

    /// <summary>The pill keeps a fixed width so the lanes' slots line up, so a long route
    /// label is cut off on screen and read in full from its title.</summary>
    [Fact]
    public void A_branch_pill_names_its_whole_route_label_in_its_title()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["kinds"] = new JsonArray("defect", "housekeeping");
        _files.Commit(Repository, configuration.ToJsonString());
        var cut = RenderTab();

        var pill = cut.WaitForElement(Testid("factory-branch-bug"));
        Assert.Equal("defect, housekeeping", pill.TextContent.Trim());
        Assert.Equal("defect, housekeeping", pill.GetAttribute("title"));
        // The label inside cuts the text off, so the pill itself can keep its 44 px hit strip.
        Assert.Equal("defect, housekeeping", pill.QuerySelector(".factory-branch__label")?.TextContent);
        Assert.Equal("other kinds", cut.Find(Testid("factory-branch-feature")).GetAttribute("title"));
    }

    // ---- slots -----------------------------------------------------------------------

    /// <summary>The slot a step's cell sits in, as its placement says it.</summary>
    private static string SlotOf(IRenderedComponent<FactorySurface> cut, string laneAndStep) =>
        cut.Find(Testid($"factory-step-{laneAndStep}")).Closest("li")!.GetAttribute("style")!.Split(';')[0];

    [Theory]
    [InlineData("horizontal")]
    [InlineData("vertical")]
    public void Every_lane_puts_a_role_in_the_same_slot(string orientation)
    {
        var cut = RenderTab();
        if (orientation == "vertical") cut.Find(Testid("factory-orientation-vertical")).Click();

        cut.WaitForAssertion(() => Assert.Equal(orientation, cut.Find(Map).GetAttribute("data-orientation")));
        Assert.Equal(SlotOf(cut, "feature-review"), SlotOf(cut, "bug-review"));
        // Check review takes Review's slot, Drafting Implement's.
        Assert.Equal(SlotOf(cut, "feature-review"), SlotOf(cut, "spec-check-review"));
        Assert.Equal(SlotOf(cut, "bug-implement"), SlotOf(cut, "spec-drafting"));
        Assert.Equal(SlotOf(cut, "feature-summary"), SlotOf(cut, "spec-summary"));
    }

    [Theory]
    [InlineData("spec", "structure", "Structure")]
    [InlineData("spec", "build-test", "Build & test")]
    [InlineData("spec", "verify", "Verify")]
    public void A_role_a_lane_skips_is_a_dashed_slot_named_for_it_and_no_card(string lane, string role, string name)
    {
        var cut = RenderTab();

        var slot = cut.Find(Testid($"factory-slot-{lane}-{role}"));

        Assert.Contains("factory-slot--absent", slot.ClassList);
        Assert.Equal(name, slot.TextContent.Trim());
        Assert.EndsWith($" has no {name} step", slot.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Empty(slot.QuerySelectorAll("button, [tabindex]"));
        Assert.Empty(cut.FindAll(Testid($"factory-pick-{lane}-{role}")));
    }

    [Fact]
    public void No_card_or_dashed_slot_reads_Plan_for_a_file_with_the_earlier_name()
    {
        _files.Commit(Repository, FactoryContracts.EarlierLanes);
        var cut = RenderTab();

        var names = cut.FindAll(".factory-card__name, .factory-slot__name").Select(name => name.TextContent.Trim()).ToList();
        Assert.Contains("Structure", names);
        Assert.DoesNotContain("Plan", names);
        // Its Bug lane has no first step, so the dashed slot is named for what the lane skips.
        Assert.Equal("Reproduce", cut.Find(Testid("factory-slot-bug-structure")).TextContent.Trim());
    }

    [Fact]
    public void A_file_that_mixes_the_block_names_is_still_drawn_with_its_problem()
    {
        _files.Commit(Repository, FactoryContractResources.DefaultLanes.Replace(
            "\"phase\": \"phase-structure\"", "\"phase\": \"phase-plan\"", StringComparison.Ordinal));

        var cut = RenderTab();

        Assert.Equal("Structure", cut.Find($"{Testid("factory-step-feature-structure")} .factory-card__name").TextContent.Trim());
        Assert.Equal("Reproduce", cut.Find($"{Testid("factory-step-bug-reproduce")} .factory-card__name").TextContent.Trim());
        Assert.Contains("use phase-structure", cut.WaitForElement(Testid("factory-problems")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_role_every_lane_has_draws_no_dashed_slot()
    {
        var cut = RenderTab();

        Assert.Empty(cut.FindAll("[data-testid^='factory-slot-feature-']"));
        Assert.Empty(cut.FindAll("[data-testid='factory-slot-bug-implement']"));
    }

    // ---- cards -----------------------------------------------------------------------

    [Fact]
    public void A_phase_card_with_nothing_set_reads_default_agent_in_italics_and_shows_no_model_tag()
    {
        var cut = RenderTab();

        var who = cut.Find(Testid("factory-who-feature-review"));
        Assert.Equal("default agent", who.TextContent.Trim());
        Assert.Contains("factory-card__unset", who.ClassList);
        Assert.Empty(cut.FindAll($"{Testid("factory-step-feature-review")} .factory-card__tune"));
        Assert.NotEmpty(cut.FindAll($"{Testid("factory-step-feature-review")} .bot-icon"));
    }

    [Theory]
    [InlineData("model", "opus", "opus")]
    [InlineData("effort", "high", "high")]
    public void A_phase_card_with_only_its_model_or_only_its_effort_set_tags_just_that_one(string field, string value, string tag)
    {
        _files.Commit(Repository, DefaultLanes.SetStepValue("bug", "implement", field, value));
        var cut = RenderTab();

        var tune = cut.WaitForElement($"{Testid("factory-step-bug-implement")} .factory-card__tune");
        Assert.Equal(tag, tune.TextContent.Trim());
    }

    [Fact]
    public void A_phase_card_names_its_agent_in_full_in_the_tooltip_and_its_model_and_effort()
    {
        var map = DefaultLanes;
        var withAgent = FactoryMap.TryParse(map.SetStepValue("bug", "implement", "agent", "csharp-coding:coding"))!;
        var withModel = FactoryMap.TryParse(withAgent.SetStepValue("bug", "implement", "model", "opus"))!;
        _files.Commit(Repository, withModel.SetStepValue("bug", "implement", "effort", "high"));
        var cut = RenderTab();

        var who = cut.WaitForElement(Testid("factory-who-bug-implement"));
        Assert.Equal("csharp-coding:coding", who.TextContent.Trim());
        Assert.Equal("csharp-coding:coding", who.GetAttribute("title"));
        Assert.DoesNotContain("factory-card__unset", who.ClassList);
        var tune = cut.Find($"{Testid("factory-step-bug-implement")} .factory-card__tune");
        Assert.Equal("opus · high", tune.TextContent.Trim());
    }

    [Fact]
    public void A_skill_step_reads_as_its_slash_command_on_a_dashed_card_with_the_sparkles_glyph()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["implement"]!["skill"] = "csharp-coding:tdd";
        _files.Commit(Repository, configuration.ToJsonString());
        var cut = RenderTab();

        var card = cut.WaitForElement(Testid("factory-step-bug-implement"));
        Assert.Equal("/csharp-coding:tdd", cut.Find(Testid("factory-who-bug-implement")).TextContent.Trim());
        Assert.Contains("factory-card--skill", card.ClassList);
        Assert.NotEmpty(card.QuerySelectorAll(".puzzle-icon"));
        Assert.DoesNotContain("factory-card--skill", cut.Find(Testid("factory-step-feature-implement")).ClassList);
    }

    [Fact]
    public void The_ready_check_is_a_checkpoint_pill_with_its_round_limit_that_stays_selectable()
    {
        var cut = RenderTab();

        var check = cut.Find(Testid("factory-step-feature-ready"));
        Assert.Contains("factory-checkpoint", check.ClassList);
        Assert.DoesNotContain("factory-card", check.ClassList);
        Assert.Contains("↺ 2", check.TextContent, StringComparison.Ordinal);

        cut.Find(Testid("factory-pick-feature-ready")).Click();

        cut.WaitForAssertion(() => Assert.Equal("true", Pressed(cut, "factory-pick-feature-ready")));
    }

    [Fact]
    public void Personal_validation_is_the_amber_card_where_the_draft_opens()
    {
        var cut = RenderTab();

        var card = cut.Find(Testid("factory-step-feature-personal-validation"));
        Assert.Contains("factory-card--you", card.ClassList);
        Assert.Contains("draft opens here", card.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_that_runs_for_some_kinds_says_which_beside_its_name()
    {
        var cut = RenderTab();

        Assert.Equal("create only", cut.Find($"{Testid("factory-step-feature-structure")} .factory-card__note").TextContent.Trim());
    }

    // ---- loops -----------------------------------------------------------------------

    [Fact]
    public void Each_loop_is_a_bracket_on_its_own_track_and_the_step_that_goes_back_shows_its_rounds()
    {
        var cut = RenderTab();

        var review = cut.Find(Testid("factory-loop-feature-review"));
        var ready = cut.Find(Testid("factory-loop-feature-ready"));
        Assert.Contains("--factory-loop-depth: 0", review.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains("--factory-loop-depth: 1", ready.GetAttribute("style"), StringComparison.Ordinal);
        Assert.DoesNotContain("factory-loop--check", review.ClassList);
        Assert.Contains("factory-loop--check", ready.ClassList);
        Assert.Equal("true", review.ParentElement!.GetAttribute("aria-hidden"));

        var rounds = cut.Find($"{Testid("factory-step-feature-review")} .factory-card__rounds");
        Assert.Equal("↺ 3", rounds.TextContent.Trim());
        Assert.Equal("Goes back to Implement, 3 rounds", rounds.GetAttribute("title"));
        Assert.Contains("goes back to Implement, 3 rounds", cut.Find(Testid("factory-pick-feature-review")).GetAttribute("aria-label"), StringComparison.Ordinal);
        Assert.Single(cut.FindAll("[data-testid^='factory-loop-spec-']"));
    }

    // ---- the plus --------------------------------------------------------------------

    [Fact]
    public void The_plus_between_two_steps_stays_a_button_in_the_step_s_cell()
    {
        var cut = RenderTab();

        var plus = cut.Find(Testid("factory-add-feature-review"));

        Assert.Equal("BUTTON", plus.TagName);
        Assert.Same(cut.Find(Testid("factory-step-feature-review")).Closest("li"), plus.Closest("li"));
        Assert.Empty(cut.FindAll(Testid("factory-add-feature-summary")));
    }
}
