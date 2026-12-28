using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Extensions;
using Backlog.Modules.Factory.Services;
using Backlog.Modules.Factory.UI;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// How the Factory page words what a run uses for a step: on the card, to a screen reader, in the
/// panel, in the Grid, and in the header when the clone is behind or the phase map cannot be read.
/// </summary>
public sealed class FactoryStepRunSurfaceTests : IDisposable
{
    private const string Repository = "JSdotnet/lets-bbq";
    private const string Coding = """{ "phases": { "flow-code": { "phase-implement": { "agent": "csharp-coding:coding", "model": "opus", "effort": "high" } } } }""";

    private readonly BunitContext _context = new();
    private readonly InMemoryFactoryLocalStore _store = new();
    private readonly FakeConfigurationFiles _files = new();

    public FactoryStepRunSurfaceTests()
    {
        _context.Services.AddFactoryUseCases();
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFactoryConfigurations>(new FactoryConfigurations(_store, _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero))));
        _context.Services.AddSingleton(new FactorySurfaceWiring { Author = () => "Tester" });
    }

    public void Dispose() => _context.Dispose();

    private static string Testid(string id) => $"[data-testid='{id}']";

    /// <summary>The default lanes with <paramref name="fields"/> merged into the bug lane's step.</summary>
    private static string Lanes(string step = "implement", string fields = "{}")
    {
        var root = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        foreach (var (key, value) in JsonNode.Parse(fields)!.AsObject()) root["lanes"]!["bug"]!["steps"]![step]![key] = value?.DeepClone();
        return root.ToJsonString();
    }

    private IRenderedComponent<FactorySurface> RenderTab()
    {
        var cut = _context.Render<FactorySurface>(parameters => parameters.Add(tab => tab.RepositoryAlias, Repository));
        cut.WaitForElement(Testid("factory-map"));
        return cut;
    }

    private IRenderedComponent<FactorySurface> RenderPicked(string step)
    {
        var cut = RenderTab();
        cut.WaitForElement(Testid($"factory-pick-bug-{step}")).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(Testid($"factory-pick-bug-{step}")).GetAttribute("aria-pressed")));
        return cut;
    }

    private static string Text(IRenderedComponent<FactorySurface> cut, string id) => cut.WaitForElement(Testid(id)).TextContent.Trim();

    /// <summary>The panel's readout, a field's label to its value as read.</summary>
    private static Dictionary<string, string> Readout(IRenderedComponent<FactorySurface> cut) =>
        cut.WaitForElement(Testid("factory-run")).QuerySelectorAll("dt")
            .ToDictionary(label => label.TextContent.Trim(), label => string.Join(' ', label.NextElementSibling!.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    // ---- the card --------------------------------------------------------------------

    [Fact]
    public void A_card_shows_the_phase_map_s_runner_model_and_effort_and_the_file()
    {
        _files.Commit(Repository, Lanes(), config: Coding);
        var cut = RenderTab();

        Assert.Equal("csharp-coding:coding", Text(cut, "factory-who-bug-implement"));
        Assert.Equal("opus · high", cut.Find($"{Testid("factory-step-bug-implement")} .factory-card__tune").TextContent.Trim());
        Assert.Equal("from config.json", Text(cut, "factory-from-bug-implement"));
        Assert.Contains(
            "csharp-coding:coding from config.json, model opus from config.json, effort high from config.json",
            cut.Find(Testid("factory-pick-bug-implement")).GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_repository_without_the_factory_file_still_shows_its_phase_map()
    {
        _files.Answer(Repository, new FactoryFileRead(FactoryConfigurationSource.None, null, "c0", "main", Coding));

        Assert.Equal("csharp-coding:coding", Text(RenderTab(), "factory-who-bug-implement"));
    }

    [Fact]
    public void A_step_in_the_session_says_so_and_shows_no_model()
    {
        _files.Commit(Repository, Lanes(fields: """{ "agent": null, "model": "opus" }"""));
        var cut = RenderTab();

        Assert.Equal("in the run's session", Text(cut, "factory-who-bug-implement"));
        Assert.Equal("from factory.json", Text(cut, "factory-from-bug-implement"));
        Assert.Empty(cut.FindAll($"{Testid("factory-step-bug-implement")} .factory-card__tune"));
        Assert.Empty(cut.FindAll($"{Testid("factory-step-bug-implement")} .bot-icon"));
    }

    [Fact]
    public void A_phase_delivery_runs_in_the_session_says_so_and_names_no_file()
    {
        var cut = RenderTab();

        Assert.Equal("in the run's session", Text(cut, "factory-who-bug-summary"));
        Assert.Empty(cut.FindAll(Testid("factory-from-bug-summary")));
    }

    [Fact]
    public void A_skill_in_the_phase_map_draws_the_skill_card()
    {
        _files.Commit(Repository, Lanes(), config: """{ "phases": { "flow-code": { "phase-spec-check": { "skill": "devbook:verify-change" } } } }""");
        var cut = RenderTab();

        Assert.Equal("/devbook:verify-change", Text(cut, "factory-who-bug-spec-check"));
        Assert.Contains("factory-card--skill", cut.Find(Testid("factory-step-bug-spec-check")).ClassList);
        Assert.NotEmpty(cut.FindAll($"{Testid("factory-step-bug-spec-check")} .puzzle-icon"));
    }

    [Fact]
    public void A_start_card_whose_flows_differ_reads_by_flow_with_each_in_its_title()
    {
        _files.Commit(Repository, Lanes(), config: """{ "phases": { "flow-code": { "phase-scope": { "agent": "a:architect" } } } }""");
        var cut = RenderTab();

        var who = cut.WaitForElement(Testid("factory-who-start-scope"));
        Assert.Equal("by flow", who.TextContent.Trim());
        Assert.Equal("flow-code: a:architect from config.json; flow-spec: default agent", who.GetAttribute("title"));
        Assert.Equal("in the run's session", Text(cut, "factory-who-start-update-base"));
    }

    // ---- the panel --------------------------------------------------------------------

    [Fact]
    public void The_panel_lists_what_a_run_uses_with_the_file_per_field()
    {
        _files.Commit(Repository, Lanes(fields: """{ "model": "haiku" }"""), config: """{ "phases": { "flow-code": { "phase-implement": { "agent": "csharp-coding:coding" } } } }""");
        var cut = RenderPicked("implement");

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Runs"] = "csharp-coding:coding from config.json",
                ["Model"] = "haiku from factory.json",
                ["Effort"] = "session",
            },
            Readout(cut));
        Assert.Contains("Your own overlay still wins for model and effort.", cut.Find(Testid("factory-step-panel")).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_panel_lists_each_area_that_differs()
    {
        _files.Commit(Repository, Lanes(), config: """{ "phases": { "flow-code": { "phase-implement:frontend": { "agent": "r:front" } } } }""");
        var cut = RenderPicked("implement");

        Assert.Equal("by area", Text(cut, "factory-who-bug-implement"));
        var readout = Readout(cut);
        Assert.Equal("r:front from config.json", readout["Runs, frontend"]);
        Assert.Equal("default agent", readout["Runs, backend"]);
    }

    [Fact]
    public void Inherited_values_are_placeholders_and_opening_the_step_saves_nothing()
    {
        _files.Commit(Repository, Lanes(), config: Coding);
        var cut = RenderPicked("implement");

        var agent = cut.WaitForElement($"{Testid("factory-field-agent")} input");
        var model = cut.WaitForElement($"{Testid("factory-field-model")} input");
        Assert.Equal(("csharp-coding:coding", "opus"), (agent.GetAttribute("placeholder"), model.GetAttribute("placeholder")));
        Assert.Equal((string.Empty, string.Empty), (agent.GetAttribute("value") ?? string.Empty, model.GetAttribute("value") ?? string.Empty));
        Assert.Equal("high from config.json", cut.Find($"{Testid("factory-field-effort")} option").TextContent.Trim());

        agent.TriggerEvent("onfocusout", new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        Assert.Null(_store.Read(Repository)!.Draft);
    }

    [Fact]
    public void An_edit_writes_only_the_field_edited_and_keeps_the_inherited_ones_shown()
    {
        _files.Commit(Repository, Lanes(), config: Coding);
        var cut = RenderPicked("implement");

        cut.WaitForElement($"{Testid("factory-field-effort")} select").Change("low");

        cut.WaitForAssertion(() => Assert.NotNull(_store.Read(Repository)!.Draft));
        var step = JsonNode.Parse(_store.Read(Repository)!.Draft!.Configuration)!["lanes"]!["bug"]!["steps"]!["implement"]!.AsObject();
        Assert.Equal("low", (string?)step["effort"]);
        Assert.False(step.ContainsKey("agent"));
        Assert.False(step.ContainsKey("model"));
        cut.WaitForAssertion(() => Assert.Contains("Draft on this device", Text(cut, "factory-source"), StringComparison.Ordinal));
        Assert.Equal("csharp-coding:coding", Text(cut, "factory-who-bug-implement"));
        Assert.Equal("from both files", Text(cut, "factory-from-bug-implement"));
    }

    [Theory]
    [InlineData("implement", "delivery's default")]
    [InlineData("review", "delivery's default")]
    [InlineData("verify", "session")]
    public void An_unset_model_and_effort_read_as_what_the_run_takes(string step, string words)
    {
        var cut = RenderPicked(step);

        Assert.Equal(words, cut.WaitForElement($"{Testid("factory-field-model")} input").GetAttribute("placeholder"));
        Assert.Equal(words, cut.Find($"{Testid("factory-field-effort")} option").TextContent.Trim());
    }

    // ---- a step that continues the one before --------------------------------------------

    [Fact]
    public void A_continued_step_with_other_settings_is_not_called_the_same_session()
    {
        _files.Commit(Repository, Lanes("verify", """{ "withPrevious": "continue" }"""), config: """{ "phases": { "flow-code": { "phase-verify": { "agent": "qa:qa" } } } }""");
        var cut = RenderPicked("verify");

        Assert.Equal("qa:qa", Text(cut, "factory-who-bug-verify"));
        Assert.DoesNotContain("same session", cut.Find(Testid("factory-step-bug-verify")).TextContent, StringComparison.Ordinal);
        var panel = cut.Find(Testid("factory-step-panel")).TextContent;
        Assert.Contains("runs on its own settings", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("runs in the same session", panel, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "phases": {} }""", true)]
    [InlineData("""{ "phases": { "flow-code": { "phase-scope": { "agent": "a:architect" } }, "flow-spec": { "phase-scope": { "agent": "a:architect" } } } }""", false)]
    public void Scope_is_noted_in_update_base_s_session_only_while_it_shares_it(string config, bool noted)
    {
        var root = JsonNode.Parse(Lanes())!;
        root["start"] = JsonNode.Parse("""["update-base", { "step": "scope", "withPrevious": "continue" }]""");
        _files.Commit(Repository, root.ToJsonString(), config: config);
        var cut = RenderTab();

        Assert.Equal(noted, cut.WaitForElement(Testid("factory-start-scope")).TextContent.Contains("same session", StringComparison.Ordinal));
    }

    // ---- the Grid --------------------------------------------------------------------

    [Fact]
    public void An_empty_Grid_cell_shows_the_inherited_value()
    {
        _files.Commit(Repository, Lanes(), config: Coding);
        var cut = RenderTab();
        cut.WaitForElement(Testid("factory-view-grid")).Click();
        cut.WaitForElement(Testid("factory-grid-lane-bug")).Click();

        Assert.Equal("csharp-coding:coding", cut.WaitForElement($"{Testid("factory-cell-agent-bug-implement")} input").GetAttribute("placeholder"));
        Assert.Equal("opus", cut.Find($"{Testid("factory-cell-model-bug-implement")} input").GetAttribute("placeholder"));
        Assert.Equal("high from config.json", cut.Find($"{Testid("factory-cell-effort-bug-implement")} option").TextContent.Trim());
        Assert.Equal("in the run's session", cut.Find($"{Testid("factory-cell-agent-bug-summary")} input").GetAttribute("placeholder"));
    }

    // ---- the header ------------------------------------------------------------------

    [Theory]
    [InlineData(3, "3 commits behind main, as last fetched")]
    [InlineData(1, "1 commit behind main, as last fetched")]
    public void The_header_says_how_far_the_clone_is_behind(int commits, string text)
    {
        _files.Answer(Repository, new FactoryFileRead(FactoryConfigurationSource.Clone, Lanes(), "c1", "feature/x", Behind: new FactoryCloneDistance(commits, "main")));

        Assert.Equal(text, Text(RenderTab(), "factory-behind"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_header_says_nothing_of_a_clone_that_is_level_or_whose_distance_is_not_known(bool known)
    {
        _files.Answer(Repository, new FactoryFileRead(FactoryConfigurationSource.Clone, Lanes(), "c1", "main", Behind: known ? new FactoryCloneDistance(0, "main") : null));

        Assert.Empty(RenderTab().FindAll(Testid("factory-behind")));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("not json", false)]
    public void A_phase_map_that_cannot_be_read_is_said_and_no_step_reads_as_a_default(string? config, bool unreadable)
    {
        _files.Answer(Repository, new FactoryFileRead(FactoryConfigurationSource.Clone, Lanes(), "c1", "main", config, unreadable));
        var cut = RenderPicked("implement");

        Assert.Equal(".devbook/config.json could not be read", Text(cut, "factory-config-unreadable"));
        Assert.Equal("not known", Text(cut, "factory-who-bug-implement"));
        Assert.Equal("not known", cut.WaitForElement($"{Testid("factory-field-model")} input").GetAttribute("placeholder"));
        Assert.Equal("not known", Text(cut, "factory-who-start-scope"));
    }

    [Fact]
    public void An_absent_phase_map_is_no_error()
    {
        Assert.Empty(RenderTab().FindAll(Testid("factory-config-unreadable")));
    }
}
