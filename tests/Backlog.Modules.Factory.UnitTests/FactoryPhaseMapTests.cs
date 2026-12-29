using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.UI;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// What a run uses for a step, resolved from the step in <c>.devbook/factory.json</c>, then the
/// phase map of <c>.devbook/config.json</c>, then delivery's default — each field on its own, in
/// the lane's own flow only.
/// </summary>
public sealed class FactoryPhaseMapTests
{
    private const string Session = "in the run's session";

    /// <summary>The default lanes with <paramref name="fields"/> merged into one step.</summary>
    private static FactoryMap Lanes(string lane = "bug", string step = "implement", string fields = "{}")
    {
        var root = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        Merge(root["lanes"]![lane]!["steps"]![step]!.AsObject(), fields);
        return FactoryMap.TryParse(root.ToJsonString())!;
    }

    private static void Merge(JsonObject into, string fields)
    {
        foreach (var (key, value) in JsonNode.Parse(fields)!.AsObject()) into[key] = value?.DeepClone();
    }

    private static FactoryPhaseMap Phases(string flowCode = "{}", string flowSpec = "{}", string areas = "{}") =>
        FactoryPhaseMap.Read($$"""{ "phases": { "flow-code": {{flowCode}}, "flow-spec": {{flowSpec}} }, "areas": {{areas}} }""");

    private static FactoryStepRun Run(FactoryPhaseMap phases, FactoryMap map, string lane = "bug", string step = "implement") =>
        phases.StepRun(map.Lane(lane)!, map.Lane(lane)!.Step(step)!);

    private static FactoryPhaseMap NoConfig => FactoryPhaseMap.Read(null);

    // ---- the four cases ----------------------------------------------------------------

    [Fact]
    public void A_step_set_in_factory_json_uses_its_own_values()
    {
        var run = Run(
            Phases("""{ "phase-implement": { "agent": "a:map", "model": "haiku", "effort": "low" } }"""),
            Lanes(fields: """{ "agent": "a:step", "model": "opus", "effort": "high" }"""));

        Assert.Equal("a:step from factory.json, model opus from factory.json, effort high from factory.json", run.Detail);
        Assert.Equal("from factory.json", run.SourceText);
    }

    [Fact]
    public void A_step_set_only_in_the_phase_map_uses_the_map_s_values()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": "a:map", "model": "haiku", "effort": "low" } }"""), Lanes());

        Assert.Equal("a:map from config.json, model haiku from config.json, effort low from config.json", run.Detail);
        Assert.Equal(FactoryRunnerState.Agent, run.State);
        Assert.Equal("haiku · low", run.TuneText);
        Assert.Equal("from config.json", run.SourceText);
    }

    [Fact]
    public void An_agent_set_to_null_in_factory_json_runs_the_step_in_the_session()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": "a:map", "model": "haiku" } }"""), Lanes(fields: """{ "agent": null }"""));

        Assert.Equal(FactoryRunnerState.InSession, run.State);
        Assert.Equal(Session + " from factory.json", run.Detail);
        Assert.Equal(string.Empty, run.TuneText);
    }

    [Fact]
    public void An_agent_set_to_null_in_the_phase_map_runs_the_step_in_the_session()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": null } }"""), Lanes());

        Assert.Equal(FactoryRunnerState.InSession, run.State);
        Assert.Equal(Session + " from config.json", run.Detail);
    }

    [Theory]
    [InlineData("reproduce", "default agent", "delivery's default")]
    [InlineData("implement", "default agent", "delivery's default")]
    [InlineData("review", "default agent", "delivery's default")]
    [InlineData("verify", "default agent", "session")]
    [InlineData("report-back", "default agent", "session")]
    [InlineData("create-pr", Session, "session")]
    [InlineData("summary", Session, "session")]
    public void An_unset_step_uses_delivery_s_default_and_names_no_file(string step, string runner, string model)
    {
        var run = Run(NoConfig, Lanes(), step: step);

        Assert.Equal((runner, model, model), (run.RunnerText, run.ModelText, run.EffortText));
        Assert.Null(run.SourceText);
        Assert.False(run.RunnerIsSet);
    }

    [Fact]
    public void An_unset_Structure_runs_the_default_agent_on_the_session_s_model()
    {
        var run = Run(NoConfig, Lanes(), lane: "feature", step: "structure");

        Assert.Equal(("default agent", "session", "session"), (run.RunnerText, run.ModelText, run.EffortText));
    }

    // ---- each field on its own ---------------------------------------------------------

    [Fact]
    public void Each_field_comes_from_the_first_file_that_sets_it()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": "a:map", "model": "haiku" } }"""), Lanes(fields: """{ "model": "opus" }"""));

        Assert.Equal("a:map from config.json, model opus from factory.json", run.Detail);
        Assert.Equal("session", run.EffortText);
        Assert.Equal("from both files", run.SourceText);
    }

    [Fact]
    public void An_agent_in_factory_json_wins_over_null_in_the_phase_map()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": null } }"""), Lanes(fields: """{ "agent": "a:step" }"""));

        Assert.Equal("a:step", run.RunnerText);
        Assert.False(run.InSession);
    }

    [Fact]
    public void A_qualified_entry_wins_over_the_bare_one_field_by_field()
    {
        var run = Run(
            Phases("""{ "phase-verify": { "agent": "a:bare", "model": "haiku" }, "phase-verify:mobile": { "model": "opus" } }"""),
            Lanes(step: "verify", fields: """{ "phase": "phase-verify:mobile" }"""),
            step: "verify");

        Assert.Equal("a:bare from config.json, model opus from config.json", run.Detail);
    }

    [Fact]
    public void Inherit_stops_the_lookup_at_the_session()
    {
        var run = Run(
            Phases("""{ "phase-verify": { "model": "haiku", "effort": "high" }, "phase-verify:mobile": { "model": "inherit" } }"""),
            Lanes(step: "verify", fields: """{ "phase": "phase-verify:mobile" }"""),
            step: "verify");

        Assert.Equal("session", run.ModelText);
        Assert.Equal("default agent, model session from config.json, effort high from config.json", run.Detail);
    }

    [Fact]
    public void Inherit_on_Implement_gives_the_session_s_value_in_place_of_delivery_s()
    {
        var run = Run(NoConfig, Lanes(fields: """{ "model": "inherit" }"""));

        Assert.Equal(("session", "session"), (run.ModelText, run.EffortText));
    }

    [Fact]
    public void Another_flow_s_entry_is_never_used()
    {
        var run = Run(Phases(flowSpec: """{ "phase-implement": { "agent": "a:spec" } }"""), Lanes());

        Assert.Equal("default agent", run.RunnerText);
    }

    // ---- skills and phases that run in the session ---------------------------------------

    [Fact]
    public void A_skill_in_the_phase_map_is_named_when_no_agent_is()
    {
        var run = Run(Phases("""{ "phase-spec-check": { "skill": "devbook:verify-change" } }"""), Lanes(), step: "spec-check");

        Assert.Equal(FactoryRunnerState.Skill, run.State);
        Assert.Equal("/devbook:verify-change from config.json", run.Detail);
    }

    [Fact]
    public void An_agent_is_named_before_a_skill_whichever_file_sets_it()
    {
        var run = Run(Phases("""{ "phase-spec-check": { "agent": "qa:qa" } }"""), Lanes(step: "spec-check", fields: """{ "skill": "a:skill" }"""), step: "spec-check");

        Assert.Equal("qa:qa from config.json", run.Detail);
    }

    [Theory]
    [InlineData("""{ "mcp": ["backlog"] }""")]
    [InlineData("""{ "before": ["a:b"], "after": ["a:b"] }""")]
    [InlineData("""{ "app": null }""")]
    [InlineData("""{ "model": "inherit" }""")]
    public void A_phase_that_runs_in_the_session_stays_there_when_no_agent_model_or_effort_is_set(string entry)
    {
        var run = Run(Phases($$"""{ "phase-create-pr": {{entry}} }"""), Lanes(), step: "create-pr");

        Assert.Equal(FactoryRunnerState.InSession, run.State);
        Assert.Null(run.SourceText);
    }

    [Fact]
    public void A_skill_alone_leaves_a_session_phase_in_the_session()
    {
        var run = Run(Phases("""{ "phase-create-pr": { "skill": "a:pr" } }"""), Lanes(), step: "create-pr");

        Assert.Equal("/a:pr", run.RunnerText);
        Assert.True(run.InSession);
        Assert.Equal("/a:pr, " + Session, run.Lines()[0].Text);
    }

    [Fact]
    public void A_model_alone_gives_a_session_phase_an_agent_of_its_own()
    {
        var run = Run(Phases("""{ "phase-create-pr": { "model": "haiku" } }"""), Lanes(), step: "create-pr");

        Assert.Equal("default agent, model haiku from config.json", run.Detail);
    }

    [Fact]
    public void A_model_beside_a_null_agent_is_said_to_be_unused()
    {
        var run = Run(NoConfig, Lanes(fields: """{ "agent": null, "model": "opus" }"""));

        Assert.Equal(
            [
                new FactoryRunLine("Runs", null, Session, "from factory.json"),
                new FactoryRunLine("Model", null, "opus, not used", "from factory.json"),
                new FactoryRunLine("Effort", null, "session", null),
            ],
            run.Lines());
    }

    // ---- areas ---------------------------------------------------------------------------

    [Fact]
    public void Drafting_whose_areas_differ_reads_by_area_and_lists_each()
    {
        var run = Run(
            Phases(flowSpec: """
                {
                  "phase-drafting": { "model": "opus" },
                  "phase-drafting:architecture": { "agent": "a:architect" },
                  "phase-drafting:domain": { "agent": "d:domain" }
                }
                """),
            Lanes(), "spec", "drafting");

        Assert.Equal("by area", run.RunnerText);
        Assert.Null(run.State);
        Assert.Equal("opus", run.TuneText);
        var runners = run.Lines().Where(line => line.Field == "Runs").ToList();
        Assert.Equal(5, runners.Count);
        Assert.Contains(runners, line => line is { For: "architecture" or "arc42", Text: "a:architect", From: "from config.json" });
        Assert.Contains(runners, line => line is { For: "domain", Text: "d:domain" });
        Assert.Contains(runners, line => line is { For: "ai", Text: "default agent", From: null });
        Assert.Single(run.Lines(), line => line.Field == "Model");
    }

    [Theory]
    [InlineData("arc42", "architecture")]
    [InlineData("architecture", "arc42")]
    public void The_architecture_area_is_matched_under_either_folder_name(string kind, string qualifier)
    {
        var root = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        root["lanes"]!["spec"]!["kinds"] = new JsonArray(kind);

        var run = Run(Phases(flowSpec: $$"""{ "phase-drafting:{{qualifier}}": { "agent": "a:architect" } }"""), FactoryMap.TryParse(root.ToJsonString())!, "spec", "drafting");

        Assert.Equal("a:architect", run.RunnerText);
    }

    [Fact]
    public void A_drafting_step_for_one_area_uses_that_area_s_entry_alone()
    {
        var run = Run(
            Phases(flowSpec: """{ "phase-drafting:design": { "agent": "u:ux" }, "phase-drafting:domain": { "agent": "d:domain" } }"""),
            Lanes("spec", "drafting", """{ "phase": "phase-drafting:design" }"""), "spec", "drafting");

        Assert.Equal("u:ux", run.RunnerText);
    }

    [Theory]
    [InlineData("{}", "frontend")]
    [InlineData("""{ "web": ["src/web/**"], "api": ["src/api/**"] }""", "web")]
    public void Implement_s_areas_are_the_repository_s_else_frontend_and_backend(string areas, string area)
    {
        var run = Run(Phases($$"""{ "phase-implement": { "agent": "c:code" }, "phase-implement:{{area}}": { "agent": "r:front" } }""", areas: areas), Lanes());

        Assert.Equal("by area", run.RunnerText);
        Assert.Contains(run.Lines(), line => line is { For: { } name, Text: "r:front" } && name == area);
    }

    [Fact]
    public void Areas_that_agree_read_as_one()
    {
        var run = Run(Phases("""{ "phase-implement:frontend": { "agent": "c:code" }, "phase-implement:backend": { "agent": "c:code" } }"""), Lanes());

        Assert.Equal("c:code from config.json", run.Detail);
    }

    [Fact]
    public void A_model_that_differs_by_area_leaves_the_shared_agent_named()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": "c:code" }, "phase-implement:frontend": { "model": "opus" } }"""), Lanes());

        Assert.Equal("c:code", run.RunnerText);
        Assert.Equal("by area", run.TuneText);
    }

    // ---- the shared start ------------------------------------------------------------------

    [Fact]
    public void A_start_step_whose_flows_differ_reads_by_flow_with_each_in_the_detail()
    {
        var run = Phases("""{ "phase-scope": { "agent": "a:architect" } }""").StartRun(Lanes(), "scope");

        Assert.Equal("by flow", run.RunnerText);
        Assert.Equal("flow-code: a:architect from config.json; flow-spec: default agent", run.Detail);
    }

    [Fact]
    public void A_start_step_whose_flows_agree_reads_as_one()
    {
        const string scope = """{ "phase-scope": { "agent": "a:architect" } }""";

        Assert.Equal("a:architect from config.json", Phases(scope, scope).StartRun(Lanes(), "scope").Detail);
        Assert.Equal(Session, Phases(scope, scope).StartRun(Lanes(), "update-base").Detail);
    }

    [Fact]
    public void Flows_that_read_the_same_from_different_sources_show_that_text_and_list_each_source()
    {
        var run = Phases("""{ "phase-update-base": { "agent": null } }""").StartRun(Lanes(), "update-base");

        Assert.Equal((Session, FactoryRunnerState.InSession), (run.RunnerText, run.State));
        Assert.Equal($"flow-code: {Session} from config.json; flow-spec: {Session}", run.Detail);
    }

    [Fact]
    public void Areas_whose_model_reads_the_same_from_different_sources_show_that_text()
    {
        var run = Run(Phases("""{ "phase-implement": { "agent": "c:code" }, "phase-implement:frontend": { "model": "inherit" } }"""), Lanes());

        Assert.Equal(("session", "session"), (run.ModelText, run.TuneText));
    }

    [Fact]
    public void A_model_one_area_does_not_use_still_reads_by_area()
    {
        var run = Run(Phases("""{ "phase-implement": { "model": "opus" }, "phase-implement:frontend": { "agent": null } }"""), Lanes());

        Assert.Equal(("by area", "by area"), (run.RunnerText, run.ModelText));
    }

    private static FactoryMap ScopeContinuing()
    {
        var root = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        root["start"] = JsonNode.Parse("""["update-base", { "step": "scope", "withPrevious": "continue" }]""");
        return FactoryMap.TryParse(root.ToJsonString())!;
    }

    [Fact]
    public void Scope_continuing_update_base_with_its_own_agent_takes_its_own_turn()
    {
        const string scope = """{ "phase-scope": { "agent": "a:architect" } }""";

        var run = Phases(scope, scope).StartRun(ScopeContinuing(), "scope");

        Assert.Equal(FactorySharing.OwnTurn, run.Sharing);
        Assert.Equal("a:architect", run.RunnerText);
        Assert.Equal(FactorySharing.Shared, NoConfig.StartRun(ScopeContinuing(), "scope").Sharing);
    }

    // ---- a step that continues the one before -------------------------------------------------

    private static FactoryMap VerifyContinuing(string fields = "{}")
    {
        var root = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        var verify = root["lanes"]!["bug"]!["steps"]!["verify"]!.AsObject();
        verify["withPrevious"] = "continue";
        Merge(verify, fields);
        return FactoryMap.TryParse(root.ToJsonString())!;
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "agent": "qa:qa", "model": "opus" }""")]
    public void A_continued_step_that_sets_nothing_or_the_same_reads_as_the_step_before(string fields)
    {
        var run = Run(Phases("""{ "phase-build-test": { "agent": "qa:qa", "model": "opus" } }"""), VerifyContinuing(fields), step: "verify");

        Assert.Equal(FactorySharing.Shared, run.Sharing);
        Assert.Equal(("as the step before", "as before", "as before"), (run.RunnerText, run.ModelText, run.EffortText));
    }

    [Theory]
    [InlineData("""{ "agent": "other:agent" }""", "other:agent from config.json")]
    [InlineData("""{ "model": "haiku" }""", "default agent, model haiku from config.json")]
    [InlineData("""{ "agent": null }""", Session + " from config.json")]
    public void A_continued_step_with_other_settings_shows_its_own(string entry, string detail)
    {
        var run = Run(Phases($$"""{ "phase-build-test": { "agent": "qa:qa", "model": "opus" }, "phase-verify": {{entry}} }"""), VerifyContinuing(), step: "verify");

        Assert.Equal(FactorySharing.OwnTurn, run.Sharing);
        Assert.Equal(detail, run.Detail);
    }

    [Fact]
    public void A_chain_is_compared_with_what_its_first_step_runs_on()
    {
        var root = JsonNode.Parse(VerifyContinuing().ToJson())!;
        root["lanes"]!["bug"]!["steps"]!["spec-check"]!["withPrevious"] = "continue";
        var map = FactoryMap.TryParse(root.ToJsonString())!;

        var same = Run(Phases("""{ "phase-build-test": { "agent": "qa:qa" }, "phase-spec-check": { "agent": "qa:qa" } }"""), map, step: "spec-check");
        var other = Run(Phases("""{ "phase-verify": { "agent": "qa:qa" }, "phase-spec-check": { "agent": "a:other" } }"""), map, step: "spec-check");

        Assert.Equal(FactorySharing.Shared, same.Sharing);
        Assert.Equal(FactorySharing.OwnTurn, other.Sharing);
    }

    // ---- a phase map that cannot be read ----------------------------------------------------

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "phases": "none" }""")]
    [InlineData("""{ "phases": { "flow-code": "none" } }""")]
    [InlineData("""{ "phases": { "flow-code": { "phase-implement": "a:map" } } }""")]
    [InlineData("""{ "phases": { "flow-code": { "phase-implement": { "agent": "\ud800" } } } }""")]
    [InlineData("""{ "phases": { "flow-code": { "\ud800": {} } } }""")]
    public void Text_that_is_no_configuration_counts_as_unreadable(string text)
    {
        Assert.True(FactoryPhaseMap.Read(text).Unreadable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "id": "backlog" }""")]
    public void An_absent_file_or_phase_map_is_no_error_and_leaves_delivery_s_default(string? text)
    {
        var phases = FactoryPhaseMap.Read(text);

        Assert.False(phases.Unreadable);
        Assert.Equal("default agent", Run(phases, Lanes()).RunnerText);
    }

    [Fact]
    public void With_the_phase_map_unreadable_an_unset_value_is_not_known_and_a_set_one_still_shows()
    {
        var phases = FactoryPhaseMap.Read(null, unreadable: true);

        var run = Run(phases, Lanes(fields: """{ "model": "opus" }"""));
        Assert.Equal(("not known", "opus", "not known"), (run.RunnerText, run.ModelText, run.EffortText));
        Assert.Equal("not known", phases.StartRun(Lanes(), "update-base").RunnerText);
        Assert.Equal("not known", Run(phases, Lanes(), step: "summary").RunnerText);
        Assert.Equal(FactorySharing.NotKnown, Run(phases, VerifyContinuing(), step: "verify").Sharing);
        Assert.Equal(Session, Run(phases, Lanes(fields: """{ "agent": null }""")).RunnerText);
    }

    [Fact]
    public void The_effort_a_step_would_take_unset_is_the_phase_map_s()
    {
        var map = Lanes(fields: """{ "effort": "low" }""");

        Assert.Equal("high from config.json", Phases("""{ "phase-implement": { "effort": "high" } }""").EffortWhenUnset(map.Lane("bug")!, map.Lane("bug")!.Step("implement")!));
    }
}
