using Backlog.Modules.Factory.Extensions;
using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;
using Backlog.UI.Components.Buttons;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory map's keys, as <c>.devbook/design/interaction-guidelines.md#factory-map</c> states
/// them: the step cards are one tab stop, the arrows move the focus along a lane and across lanes,
/// Escape closes the panel and then clears the selection to the route, and Delete removes a
/// selected gate exactly as its Remove gate button does — with no confirmation, since that button
/// asks none. A key held with a modifier, and a key pressed in a field, are not the map's.
/// </summary>
public sealed class FactoryMapKeyboardTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";
    private const string Focus = "Blazor._internal.domWrapper.focus";
    private const string Panel = "[data-testid='factory-panel']";

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly FakeConfigurationFiles _files = new();

    public FactoryMapKeyboardTests()
    {
        _context.Services.AddFactoryUseCases();
        var configurations = new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero)));
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.JSInterop.SetupVoid(Focus, _ => true).SetVoidResult();
        _context.Services.AddSingleton<IFactoryConfigurations>(configurations);
        _context.Services.AddSingleton(new FactorySurfaceWiring { Author = () => "Tester" });
    }

    public void Dispose() => _context.Dispose();

    private static FactoryMap DefaultLanes => FactoryMap.TryParse(FactoryContractResources.DefaultLanes)!;

    /// <summary>The configuration this device keeps once an edit landed, or null.</summary>
    private string? Kept => _store.Read(Repository)?.Draft?.Configuration;

    private IRenderedComponent<FactorySurface> RenderTab()
    {
        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='factory-map']")));
        return cut;
    }

    private static string PickOf(string laneAndStep) => $"[data-testid='factory-pick-{laneAndStep}']";

    private static void Pick(IRenderedComponent<FactorySurface> cut, string laneAndStep)
    {
        cut.WaitForElement(PickOf(laneAndStep)).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(PickOf(laneAndStep)).GetAttribute("aria-pressed")));
    }

    private static void Press(IRenderedComponent<FactorySurface> cut, string laneAndStep, string key, bool ctrl = false) =>
        cut.WaitForElement(PickOf(laneAndStep)).KeyDown(new KeyboardEventArgs { Key = key, CtrlKey = ctrl });

    private IReadOnlyList<JSRuntimeInvocation> Focused => [.. _context.JSInterop.Invocations[Focus]];

    private static readonly System.Reflection.FieldInfo ButtonElement =
        typeof(AppButton).GetField("_element", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    /// <summary>The step card the last focus call went to, by its lane and step, read off the
    /// button's element reference as <c>DomainViewDemoTests</c> reads its option's.</summary>
    private string LastFocused(IRenderedComponent<FactorySurface> cut)
    {
        Assert.NotEmpty(Focused);
        var focused = Assert.IsType<ElementReference>(Focused[^1].Arguments[0]);
        var card = cut.FindComponents<AppButton>()
            .Select(found => found.Instance)
            .Single(button => button.TestId?.StartsWith("factory-pick-", StringComparison.Ordinal) == true
                              && ((ElementReference)ButtonElement.GetValue(button)!).Id == focused.Id);
        return card.TestId!["factory-pick-".Length..];
    }

    /// <summary>Switches the map to the orientation a row names; Horizontal is the default.</summary>
    private static void Orient(IRenderedComponent<FactorySurface> cut, string orientation)
    {
        if (orientation == "horizontal") return;
        cut.Find($"[data-testid='factory-orientation-{orientation}']").Click();
        cut.WaitForAssertion(() => Assert.Equal(orientation, cut.Find("[data-testid='factory-map']").GetAttribute("data-orientation")));
    }

    // Along a lane the way it runs; across to the same slot in the next lane, else that lane's
    // nearest step, the earlier on a tie (Structure and Reproduce share the first slot; Spec's Check
    // review takes Review's slot and it skips Build & test).
    [Theory]
    [InlineData("horizontal", "feature-implement", "ArrowRight", "feature-review")]
    [InlineData("horizontal", "feature-review", "ArrowLeft", "feature-implement")]
    [InlineData("horizontal", "feature-implement", "ArrowDown", "bug-implement")]
    [InlineData("horizontal", "bug-review", "ArrowUp", "feature-review")]
    [InlineData("horizontal", "feature-summary", "ArrowDown", "bug-summary")]
    [InlineData("horizontal", "feature-structure", "ArrowDown", "bug-reproduce")]
    [InlineData("horizontal", "bug-review", "ArrowDown", "spec-check-review")]
    [InlineData("horizontal", "bug-build-test", "ArrowDown", "spec-check-review")]
    [InlineData("horizontal", "spec-drafting", "ArrowUp", "bug-implement")]
    [InlineData("vertical", "feature-implement", "ArrowDown", "feature-review")]
    [InlineData("vertical", "feature-review", "ArrowUp", "feature-implement")]
    [InlineData("vertical", "feature-implement", "ArrowRight", "bug-implement")]
    [InlineData("vertical", "bug-review", "ArrowLeft", "feature-review")]
    [InlineData("vertical", "feature-structure", "ArrowRight", "bug-reproduce")]
    [InlineData("vertical", "bug-ready", "ArrowRight", "spec-ready")]
    public void An_arrow_moves_the_focus_to_the_card_the_table_names_and_leaves_the_selection(string orientation, string from, string key, string to)
    {
        var cut = RenderTab();
        Orient(cut, orientation);

        Press(cut, from, key);

        cut.WaitForAssertion(() => Assert.Equal(to, LastFocused(cut)));
        // Focus is not selection: the tab's first selection still holds.
        Assert.Equal("true", cut.Find(PickOf("feature-implement")).GetAttribute("aria-pressed"));
        if (to != "feature-implement") Assert.Equal("false", cut.Find(PickOf(to)).GetAttribute("aria-pressed"));
    }

    [Theory]
    [InlineData("horizontal", "feature-structure", "ArrowLeft")]
    [InlineData("horizontal", "feature-summary", "ArrowRight")]
    [InlineData("horizontal", "feature-review", "ArrowUp")]
    [InlineData("horizontal", "spec-check-review", "ArrowDown")]
    [InlineData("vertical", "feature-structure", "ArrowUp")]
    [InlineData("vertical", "feature-summary", "ArrowDown")]
    [InlineData("vertical", "feature-review", "ArrowLeft")]
    [InlineData("vertical", "spec-summary", "ArrowRight")]
    public void An_arrow_past_the_map_s_edge_moves_nothing(string orientation, string from, string key)
    {
        var cut = RenderTab();
        Orient(cut, orientation);

        Press(cut, from, key);

        Assert.Empty(Focused);
    }

    [Fact]
    public void A_pair_s_two_cards_are_two_stops_in_lane_order()
    {
        _files.Commit(Repository, DefaultLanes.SetWithPrevious("feature", "review", FactoryMap.Sliced));
        var cut = RenderTab();
        cut.WaitForElement("[data-testid='factory-pair-feature']");

        Press(cut, "feature-implement", "ArrowRight");
        cut.WaitForAssertion(() => Assert.Equal("feature-review", LastFocused(cut)));

        Press(cut, "feature-review", "ArrowRight");
        cut.WaitForAssertion(() => Assert.Equal("feature-build-test", LastFocused(cut)));
    }

    [Theory]
    [InlineData("ArrowRight")]
    [InlineData("ArrowDown")]
    public void An_arrow_held_with_ctrl_passes_through(string key)
    {
        var cut = RenderTab();

        Press(cut, "feature-implement", key, ctrl: true);

        Assert.Empty(Focused);
    }

    [Fact]
    public void The_step_cards_are_one_tab_stop_on_the_selected_card()
    {
        var cut = RenderTab();

        var stops = cut.FindAll(".factory-lanes .factory-card__pick").Where(button => button.GetAttribute("tabindex") == "0").ToList();
        Assert.Equal("factory-pick-feature-implement", Assert.Single(stops).GetAttribute("data-testid"));
        Assert.Equal("-1", cut.Find(PickOf("bug-review")).GetAttribute("tabindex"));

        Pick(cut, "bug-review");

        cut.WaitForAssertion(() => Assert.Equal("0", cut.Find(PickOf("bug-review")).GetAttribute("tabindex")));
        Assert.Equal("-1", cut.Find(PickOf("feature-implement")).GetAttribute("tabindex"));
    }

    [Fact]
    public void With_no_card_selected_the_first_card_is_the_tab_stop()
    {
        var cut = RenderTab();

        cut.Find("[data-testid='factory-route']").Click();

        cut.WaitForAssertion(() => Assert.Equal("0", cut.Find(PickOf("feature-structure")).GetAttribute("tabindex")));
        Assert.Single(cut.FindAll(".factory-lanes .factory-card__pick"), button => button.GetAttribute("tabindex") == "0");
    }

    [Fact]
    public void Escape_closes_the_open_panel_then_clears_the_selection_to_the_route()
    {
        var cut = RenderTab();
        Pick(cut, "bug-review");

        Press(cut, "bug-review", "Escape");

        cut.WaitForAssertion(() => Assert.True(cut.Find(Panel).HasAttribute("hidden")));
        Assert.Equal("true", cut.Find(PickOf("bug-review")).GetAttribute("aria-pressed"));

        Press(cut, "bug-review", "Escape");

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid='factory-route']").GetAttribute("aria-pressed")));
        Assert.Equal("false", cut.Find(PickOf("bug-review")).GetAttribute("aria-pressed"));
        // Clearing the selection does not open the panel again.
        Assert.True(cut.Find(Panel).HasAttribute("hidden"));
    }

    [Fact]
    public void While_discard_draft_asks_escape_is_the_question_s_and_not_the_map_s()
    {
        var (drafted, _) = DefaultLanes.AddLane();
        _store.Update(Repository, _ => new FactoryLocalState(Repository,
            new FactoryConfigurationDraft(drafted, FactoryChecker.Check(drafted), "Tester", DateTimeOffset.UnixEpoch),
            null, null, null));
        var cut = RenderTab();
        cut.WaitForElement("[data-testid='factory-discard-draft']").Click();
        cut.WaitForElement("[data-testid='factory-discard-draft-confirm']");

        Press(cut, "feature-implement", "Escape");

        Assert.False(cut.Find(Panel).HasAttribute("hidden"));
        Assert.Equal("true", cut.Find(PickOf("feature-implement")).GetAttribute("aria-pressed"));
        Assert.NotNull(cut.Find("[data-testid='factory-discard-draft-confirm']"));
    }

    [Fact]
    public void No_map_key_handler_sits_on_a_panel_field_or_around_it()
    {
        var cut = RenderTab();
        Pick(cut, "feature-review");

        // The map's keys are the cards' alone, so a field in the panel keeps its own keys,
        // Escape included: neither the field nor anything around it inside the tab listens.
        var field = cut.WaitForElement("[data-testid='factory-field-limit'] input");
        for (var element = field; element is not null; element = element.ParentElement)
        {
            Assert.False(element.HasAttribute("blazor:onkeydown"), $"{element.TagName}.{element.ClassName} listens for keys");
        }
    }

    // ---- the shell ------------------------------------------------------------------

    /// <summary>The tab inside a host that closes on Escape, as the shell's takeover
    /// <c>main</c> does (<c>Home.razor</c>, <c>OnSurfaceKeyDown</c>).</summary>
    /// <remarks>Keys are pressed on the host's markup: a key pressed on a child component's
    /// own markup ends at the component and never bubbles to the host's handler.</remarks>
    private IRenderedComponent<IComponent> RenderInsideTheShell(Action closed)
    {
        var host = _context.Render(builder =>
        {
            builder.OpenElement(0, "main");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, args =>
            {
                if (args.Key == "Escape") closed();
            }));
            builder.OpenComponent<FactorySurface>(2);
            builder.AddComponentParameter(3, nameof(FactorySurface.RepositoryAlias), Repository);
            builder.CloseComponent();
            builder.CloseElement();
        });
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("[data-testid='factory-map']")));
        return host;
    }

    [Fact]
    public async Task An_escape_the_map_takes_never_reaches_the_shell_and_the_next_one_closes_the_tab()
    {
        var closed = 0;
        var host = RenderInsideTheShell(() => closed++);
        host.Find(PickOf("bug-review")).Click();
        host.WaitForAssertion(() => Assert.Equal("true", host.Find(PickOf("bug-review")).GetAttribute("aria-pressed")));

        // The first Escape collapses the panel, the second clears the selection to the route.
        await host.Find(PickOf("bug-review")).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        host.WaitForAssertion(() => Assert.True(host.Find(Panel).HasAttribute("hidden")));
        Assert.Equal(0, closed);

        await host.Find(PickOf("bug-review")).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        host.WaitForAssertion(() => Assert.Equal("true", host.Find("[data-testid='factory-route']").GetAttribute("aria-pressed")));
        Assert.Equal(0, closed);

        // With nothing left to clear, Escape is the shell's: every way back works.
        await host.Find(PickOf("bug-review")).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal(1, closed);
    }

    /// <summary>.devbook/design/interaction-guidelines.md#map-keys</summary>
    [Theory]
    [InlineData("bug-review", "[data-testid='factory-field-agent'] input")]
    [InlineData("bug-review", "[data-testid='factory-field-model'] input")]
    [InlineData("bug-review", "[data-testid='factory-field-effort'] select")]
    [InlineData("bug-review", "[data-testid='factory-field-limit'] input")]
    [InlineData(null, "[data-testid^='factory-route-'] select")]
    public async Task Escape_in_a_panel_field_reaches_neither_the_shell_nor_the_map(string? card, string field)
    {
        var closed = 0;
        var host = RenderInsideTheShell(() => closed++);
        host.Find(card is null ? "[data-testid='factory-route']" : PickOf(card)).Click();
        host.WaitForElement(field);

        // bUnit throws for a key nothing on its way listened to: stopped before the shell.
        var unheard = await Record.ExceptionAsync(() => host.Find(field).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" }));

        Assert.True(unheard is null or MissingEventHandlerException, unheard?.ToString());
        Assert.Equal(0, closed);
        Assert.False(host.Find(Panel).HasAttribute("hidden"));
        Assert.Equal("true", host.Find(card is null ? "[data-testid='factory-route']" : PickOf(card)).GetAttribute("aria-pressed"));
    }

    [Theory]
    [InlineData("[data-testid='factory-pick-bug-review']")]
    [InlineData("[data-testid='factory-route']")]
    [InlineData("[data-testid^='factory-lane-name-']")]
    public void Every_field_of_a_panel_stops_its_keys(string opens)
    {
        var cut = RenderTab();
        cut.WaitForElement(opens).Click();

        cut.WaitForAssertion(() =>
        {
            var fields = cut.Find(Panel).QuerySelectorAll("input, select, textarea");
            Assert.NotEmpty(fields);
            Assert.All(fields, field => Assert.True(StopsKeys(field), field.OuterHtml));
        });

        static bool StopsKeys(AngleSharp.Dom.IElement? element) =>
            element is not null && (element.HasAttribute("blazor:onkeydown:stoppropagation") || StopsKeys(element.ParentElement));
    }

    [Fact]
    public async Task Escape_on_an_open_suggestion_list_closes_the_list_alone()
    {
        var closed = 0;
        var host = RenderInsideTheShell(() => closed++);
        host.Find(PickOf("bug-review")).Click();
        host.WaitForElement("[data-testid='factory-field-effort']");
        host.Find("[data-testid='factory-field-model'] input").Click();
        host.WaitForElement("[data-testid='factory-field-model'] [role='listbox']");

        await host.Find("[data-testid='factory-field-model'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(host.FindAll("[data-testid='factory-field-model'] [role='listbox']"));
        Assert.Equal(0, closed);
    }

    /// <summary>.devbook/design/interaction-guidelines.md#combobox</summary>
    [Theory]
    [InlineData("agent")]
    [InlineData("model")]
    public async Task Escape_twice_in_a_suggestion_field_edits_nothing(string name)
    {
        var field = $"[data-testid='factory-field-{name}'] input";
        var cut = RenderTab();
        Pick(cut, "bug-review");
        cut.WaitForElement(field).Input("kept-value");
        await cut.Find(field).ChangeAsync(new ChangeEventArgs { Value = "kept-value" });
        cut.WaitForAssertion(() => Assert.Contains("kept-value", Kept, StringComparison.Ordinal));
        var kept = Kept;

        cut.Find(field).Click();
        cut.WaitForElement($"[data-testid='factory-field-{name}'] [role='listbox']");
        await cut.Find(field).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        await cut.Find(field).KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        await cut.Find(field).FocusOutAsync(new FocusEventArgs());

        Assert.Equal("kept-value", cut.Find(field).GetAttribute("value"));
        Assert.Equal(kept, Kept);
    }

    [Fact]
    public async Task Escape_on_a_panel_button_is_the_shell_s()
    {
        var closed = 0;
        var host = RenderInsideTheShell(() => closed++);

        await host.Find("[data-testid='factory-panel-collapse']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(1, closed);
        Assert.False(host.Find(Panel).HasAttribute("hidden"));
    }

    // ---- discoverable keys ----------------------------------------------------------

    [Fact]
    public void A_card_names_its_keys_and_a_selected_gate_s_card_names_delete_too()
    {
        var (seed, gate) = DefaultLanes.InsertGate("feature", "review", "approval");
        _files.Commit(Repository, seed);
        var cut = RenderTab();

        // interaction-guidelines.md#map-keys: shortcuts are discoverable — announced, and in the tooltip.
        var phase = cut.Find(PickOf("feature-implement"));
        Assert.Equal("ArrowLeft ArrowRight ArrowUp ArrowDown Escape", phase.GetAttribute("aria-keyshortcuts"));
        Assert.Contains("Escape", phase.GetAttribute("title"), StringComparison.Ordinal);
        Assert.DoesNotContain("Delete", phase.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Equal("ArrowLeft ArrowRight ArrowUp ArrowDown Escape", cut.Find(PickOf($"feature-{gate}")).GetAttribute("aria-keyshortcuts"));

        Pick(cut, $"feature-{gate}");

        var selected = cut.Find(PickOf($"feature-{gate}"));
        Assert.Equal("ArrowLeft ArrowRight ArrowUp ArrowDown Escape Delete", selected.GetAttribute("aria-keyshortcuts"));
        Assert.Contains("Delete", selected.GetAttribute("title"), StringComparison.Ordinal);
        Assert.Contains("Delete", cut.Find("[data-testid='factory-remove-step']").GetAttribute("title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("button")]
    [InlineData("delete")]
    public void Delete_on_a_selected_gate_saves_what_its_remove_gate_button_saves(string how)
    {
        var (seed, gate) = DefaultLanes.InsertGate("feature", "review", "approval");
        _files.Commit(Repository, seed);
        var expected = FactoryMap.TryParse(seed)!.RemoveStep("feature", gate);
        var cut = RenderTab();
        Pick(cut, $"feature-{gate}");

        if (how == "delete") Press(cut, $"feature-{gate}", "Delete");
        else cut.WaitForElement("[data-testid='factory-remove-step']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(Kept));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(Kept!)));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll($"[data-testid='factory-step-feature-{gate}']")));
    }

    [Fact]
    public void Delete_leaves_the_focus_on_the_card_before_the_removed_gate()
    {
        var (seed, gate) = DefaultLanes.InsertGate("feature", "review", "approval");
        _files.Commit(Repository, seed);
        var cut = RenderTab();
        Pick(cut, $"feature-{gate}");

        Press(cut, $"feature-{gate}", "Delete");

        cut.WaitForAssertion(() => Assert.Equal("feature-review", LastFocused(cut)));
    }

    [Theory]
    [InlineData("feature-verify")]
    [InlineData("feature-implement")]
    [InlineData("feature-personal-validation")]
    public void Delete_on_a_phase_or_on_personal_validation_does_nothing(string laneAndStep)
    {
        var cut = RenderTab();
        Pick(cut, laneAndStep);

        Press(cut, laneAndStep, "Delete");

        Assert.Null(Kept);
        Assert.NotNull(cut.Find($"[data-testid='factory-step-{laneAndStep}']"));
    }

    [Fact]
    public void Delete_on_a_gate_that_is_not_selected_does_nothing()
    {
        var (seed, gate) = DefaultLanes.InsertGate("feature", "review", "approval");
        _files.Commit(Repository, seed);
        var cut = RenderTab();

        Press(cut, $"feature-{gate}", "Delete");

        Assert.Null(Kept);
        Assert.NotNull(cut.Find($"[data-testid='factory-step-feature-{gate}']"));
    }
}
