using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem.Scenarios;
using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Behaviour view's one graph (<c>.devbook/domain/devbook/features.md#behaviour-view</c>),
/// built from a context's features, requirements and scenarios files, the trace table on the
/// evidence ref and the journeys' runs: feature → requirement by <c>related</c>, case → part
/// by <c>Proved by:</c>, journey → feature by the journey's <c>related</c>, the feature →
/// journey link derived; each requirement's mark on the ladder no test · failed · unit only ·
/// linked · passed · proven; and where the proof was read from.
/// </summary>
public sealed class DomainBehaviourGraphTests
{
    private const string Features = """
        # Tasks

        ```meta
        type: features
        ```

        ## Capture

        ```meta
        type: feature
        ```

        Write a task down in one line, from anywhere. The box sits in the header.

        ### Quick capture

        ```meta
        type: sub-feature
        ```

        The box itself.

        ## Steps

        ```meta
        type: feature
        ```

        Break a task into steps.
        """;

    private const string Requirements = """
        # Tasks

        ```meta
        type: requirements
        ```

        ## Capture

        ```meta
        type: requirements
        related: [.devbook/domain/tasks/features.md#capture]
        ```

        ### Requirement: A captured task keeps its words

        ```meta
        type: requirement
        tests: [seam:dotnet:Tasks.CaptureSeamTests.Capturing_keeps_the_words]
        ```

        The system SHALL keep a captured task's words as written.

        #### Scenario: Capturing keeps the words

        Proved by: scenarios.md#write-it-down

        #### Scenario: An empty line is refused

        - **Given** the capture box is open
        - **When** the person presses Enter on an empty line
        - **Then** nothing is captured

        ### Requirement: A captured task lands in the inbox

        ```meta
        type: requirement
        tests: [unit:dotnet:Tasks.TaskTests.Lands_in_the_inbox]
        ```

        The system SHALL put a captured task in the inbox.

        ## Housekeeping

        ```meta
        type: requirements
        ```

        ### Requirement: An archived task stays searchable

        ```meta
        type: requirement
        ```

        The system SHALL keep an archived task searchable.
        """;

    private const string Scenarios = """
        # Scenarios

        ```meta
        type: scenarios
        ```

        ## Capture a task

        ```meta
        type: scenario
        related: [.devbook/domain/tasks/features.md#capture, .devbook/domain/tasks/features.md#steps]
        ```

        A person writes a task down and breaks it into steps. Then they close the app.

        ### Write it down

        - **Given** the capture box is open
        - **When** the person writes *Buy milk*
        - **Then** the inbox lists *Buy milk*

        ![The inbox with the task](shot:inbox-with-task)

        ### Break it up

        - **When** the person adds a step
        - **Then** the task shows one step
        """;

    private const string Keeps = "tasks/requirements.md#requirement-a-captured-task-keeps-its-words";
    private const string Lands = "tasks/requirements.md#requirement-a-captured-task-lands-in-the-inbox";
    private const string Archived = "tasks/requirements.md#requirement-an-archived-task-stays-searchable";
    private const string Capture = "tasks/features.md#capture";
    private const string Steps = "tasks/features.md#steps";
    private const string Journey = "tasks/scenarios.md#capture-a-task";

    private static readonly DateTimeOffset RanAt = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_requirement_under_a_group_whose_related_names_a_feature_hangs_under_that_feature()
    {
        var graph = Build();

        var capture = Assert.Single(graph.Features, feature => feature.Key == Capture);
        Assert.Equal([Keeps, Lands], capture.Requirements.Select(requirement => requirement.Key));
        Assert.Equal(Capture, Requirement(graph, Keeps).Feature);
        Assert.Equal("Write a task down in one line, from anywhere.", capture.Summary);
        Assert.Equal(1, capture.SubFeatures);
    }

    [Fact]
    public void A_requirement_naming_no_feature_lands_under_No_feature()
    {
        var graph = Build();

        Assert.Null(Requirement(graph, Archived).Feature);
        var groups = graph.ByFeature();
        Assert.Equal(["Capture", null], groups.Select(group => group.Feature?.Title));
        Assert.Equal([Archived], groups[^1].Requirements.Select(requirement => requirement.Key));
    }

    [Fact]
    public void A_case_with_a_Proved_by_line_links_to_its_part_and_the_part_lists_it_under_Proves()
    {
        var graph = Build(run: Run("sig"));

        var proved = Assert.Single(Requirement(graph, Keeps).Cases, @case => @case.Title == "Capturing keeps the words");
        Assert.NotNull(proved.ProvedBy);
        Assert.Equal(Journey, proved.ProvedBy.Journey);
        Assert.Equal("write-it-down", proved.ProvedBy.Part);
        Assert.Equal("Capture a task", proved.ProvedBy.JourneyTitle);
        Assert.Equal(1, proved.ProvedBy.Number);
        Assert.Equal("inbox-with-task", proved.ProvedBy.Shot?.Label);
        Assert.Equal("seam · CaptureSeamTests.Capturing_keeps_the_words", proved.Test);

        var seamOnly = Assert.Single(Requirement(graph, Keeps).Cases, @case => @case.Title == "An empty line is refused");
        Assert.Null(seamOnly.ProvedBy);
        Assert.Equal(["Given", "When", "Then"], seamOnly.Steps.Select(step => step.Keyword));

        var part = Assert.Single(graph.Journeys).Parts[0];
        var proof = Assert.Single(part.Proves);
        Assert.Equal("Capturing keeps the words", proof.Case);
        Assert.Equal(Keeps, proof.Requirement);
        Assert.Equal("The system SHALL keep a captured task's words as written.", proof.Shall);
        Assert.Empty(graph.Journeys[0].Parts[1].Proves);
    }

    [Fact]
    public void A_journey_whose_related_names_two_features_is_back_linked_from_both()
    {
        var graph = Build();

        var journey = Assert.Single(graph.Journeys);
        Assert.Equal([Capture, Steps], journey.Features.Select(feature => feature.Key));
        Assert.Equal("A person writes a task down and breaks it into steps.", journey.Summary);
        Assert.All(graph.Features, feature => Assert.Equal([Journey], feature.Journeys.Select(link => link.Key)));
    }

    [Fact]
    public void The_counts_equal_the_root_switch_counts()
    {
        var graph = Build();

        Assert.Equal((2, 3, 1), (graph.FeatureCount, graph.RequirementCount, graph.JourneyCount));
    }

    [Fact]
    public void A_context_without_a_scenarios_file_has_no_journeys_and_every_case_is_seam_proved()
    {
        var graph = DomainBehaviourGraph.Build("Tasks", "tasks", [File("features.md", Features), File("requirements.md", Requirements)], null, null);

        Assert.Equal(0, graph.JourneyCount);
        Assert.All(graph.Requirements.SelectMany(requirement => requirement.Cases), @case => Assert.Null(@case.ProvedBy));
    }

    [Fact]
    public void A_requirement_s_mark_is_its_trace_row_s_rung_with_its_highest_level()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "passed", "PROVEN"), Row(Lands, ["unit"], "passed", null)), run: Run("sig"));

        Assert.Equal(new DomainBehaviourMark(DomainBehaviourRung.Proven, "seam"), Requirement(graph, Keeps).Mark);
        Assert.Equal(new DomainBehaviourMark(DomainBehaviourRung.NoTest, null), Requirement(graph, Archived).Mark);
    }

    [Fact]
    public void A_requirement_linked_only_at_the_unit_level_reads_unit_only_whatever_its_result()
    {
        var graph = Build(trace: Trace(Row(Lands, ["unit"], "passed", null)));

        Assert.Equal(new DomainBehaviourMark(DomainBehaviourRung.UnitOnly, "unit"), Requirement(graph, Lands).Mark);
    }

    [Fact]
    public void A_test_that_ran_and_did_not_pass_reads_failed()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "failed", null)));

        Assert.Equal(DomainBehaviourRung.Failed, Requirement(graph, Keeps).Mark.Rung);
    }

    [Fact]
    public void Without_a_trace_every_mark_stops_at_linked()
    {
        var graph = Build(run: Run("sig"));

        Assert.Equal(DomainBehaviourRung.Linked, Requirement(graph, Keeps).Mark.Rung);
        Assert.Equal(DomainBehaviourRung.UnitOnly, Requirement(graph, Lands).Mark.Rung);
        Assert.Equal(DomainBehaviourRung.NoTest, Requirement(graph, Archived).Mark.Rung);
    }

    [Fact]
    public void A_feature_shows_its_weakest_rung_with_how_many_stand_on_it()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "passed", "PROVEN"), Row(Lands, ["unit"], "passed", null)));

        var capture = Assert.Single(graph.Features, feature => feature.Key == Capture);
        Assert.Equal(DomainBehaviourRung.UnitOnly, capture.Weakest);
        Assert.Equal("1 unit only", capture.WeakestLabel);
        Assert.Null(Assert.Single(graph.Features, feature => feature.Key == Steps).WeakestLabel);
    }

    [Fact]
    public void A_feature_whose_requirements_are_all_proven_says_how_many_of_how_many()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "passed", "PROVEN"), Row(Lands, ["seam"], "passed", "PROVEN")));

        Assert.Equal("2/2 proven", Assert.Single(graph.Features, feature => feature.Key == Capture).WeakestLabel);
    }

    [Fact]
    public void The_rung_counts_partition_the_requirements()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "failed", null), Row(Lands, ["seam"], "passed", null)));

        DomainBehaviourRung?[] rungs = [.. Enum.GetValues<DomainBehaviourRung>().Cast<DomainBehaviourRung?>()];
        Assert.Equal(graph.Count(null), rungs.Sum(graph.Count));
        Assert.Equal((1, 1, 1), (graph.Count(DomainBehaviourRung.Failed), graph.Count(DomainBehaviourRung.Passed), graph.Count(DomainBehaviourRung.NoTest)));
    }

    [Fact]
    public void A_stale_journey_drops_the_cases_its_parts_prove_and_their_requirement_from_proven_to_passed()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "passed", "PROVEN")), run: Run("an-older-signature"));

        var journey = Assert.Single(graph.Journeys);
        Assert.Equal(DomainBehaviourRunState.Stale, journey.Run.State);
        Assert.Equal($"stale · ran {DomainBehaviourWords.Date(RanAt)}", journey.Run.Label);
        Assert.All(journey.Shots, shot => Assert.True(shot.Stale));
        var proved = Assert.Single(Requirement(graph, Keeps).Cases, @case => @case.ProvedBy is not null);
        Assert.Equal(DomainBehaviourRung.Passed, proved.Result);
        Assert.Equal(DomainBehaviourRung.Passed, Requirement(graph, Keeps).Mark.Rung);
    }

    [Fact]
    public void A_current_run_reads_its_state_date_and_passed_parts()
    {
        var graph = Build(trace: Trace(Row(Keeps, ["seam"], "passed", "PROVEN")), run: Run("sig"));

        var journey = Assert.Single(graph.Journeys);
        Assert.Equal($"passed · {DomainBehaviourWords.Date(RanAt)} · 2/2", journey.Run.Label);
        Assert.Equal(["inbox-with-task"], journey.Shots.Select(shot => shot.Label));
        Assert.NotNull(journey.Shots[0].Image);
        Assert.Equal(DomainBehaviourRung.Proven, Requirement(graph, Keeps).Mark.Rung);
    }

    [Fact]
    public void A_trace_table_makes_the_evidence_the_source()
    {
        var graph = Build(trace: Trace(), run: Run("sig"));

        Assert.Equal(DomainBehaviourSource.Evidence, graph.Source);
        Assert.Equal($"Proof from evidence/main · trace of 7c41e2a, run {DomainBehaviourWords.LongDate(RanAt)} · testing level 2", graph.SourceLine);
    }

    [Theory]
    [InlineData("evidence/release", "· evidence/release holds no trace")]
    [InlineData(null, "· the evidence source is turned off")]
    public void Without_a_trace_the_source_line_follows_the_configured_evidence_ref(string? evidenceRef, string says)
    {
        var graph = Build(run: Run("sig"), evidenceRef: evidenceRef);

        Assert.Equal(DomainBehaviourSource.Committed, graph.Source);
        Assert.EndsWith(says, graph.SourceLine, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("evidence/release", "No evidence yet · marks stop at linked, and no run has left a screenshot")]
    [InlineData(null, "The evidence source is turned off · marks stop at linked, and no run has left a screenshot")]
    public void Without_a_trace_or_a_run_the_source_line_says_when_the_source_is_off(string? evidenceRef, string says)
    {
        var graph = Build(evidenceRef: evidenceRef);

        Assert.Equal(DomainBehaviourSource.None, graph.Source);
        Assert.Equal(says, graph.SourceLine);
    }

    [Fact]
    public void Without_a_trace_a_committed_run_is_the_source()
    {
        var graph = Build(run: Run("sig"));

        Assert.Equal(DomainBehaviourSource.Committed, graph.Source);
        Assert.Equal($"Proof from the run committed beside scenarios.md ({DomainBehaviourWords.LongDate(RanAt)}) · evidence/main holds no trace", graph.SourceLine);
        Assert.All(graph.Journeys.SelectMany(journey => journey.Shots), shot => Assert.False(shot.FromEvidence));
    }

    [Fact]
    public void Without_a_trace_runs_published_on_the_evidence_ref_keep_the_evidence_the_source()
    {
        var evidence = new DevbookEvidence("repo", "evidence/main", "9f8e7d6c5b4a", Path.GetTempPath(), []);

        var graph = Build(run: Run("sig"), evidence: evidence);

        Assert.Equal(DomainBehaviourSource.Evidence, graph.Source);
        Assert.Equal($"Proof from evidence/main · runs of 9f8e7d6, run {DomainBehaviourWords.LongDate(RanAt)} · no readable trace", graph.SourceLine);
        Assert.DoesNotContain("committed", graph.SourceLine, StringComparison.Ordinal);
        Assert.All(graph.Journeys.SelectMany(journey => journey.Shots), shot => Assert.True(shot.FromEvidence));
    }

    [Fact]
    public void Without_a_trace_or_a_run_there_is_no_source()
    {
        var graph = Build();

        Assert.Equal(DomainBehaviourSource.None, graph.Source);
        Assert.All(graph.Journeys.SelectMany(journey => journey.Shots), shot => Assert.Null(shot.Image));
    }

    private const string FeaturesWithDiagrams = """
        # Tasks

        ```meta
        type: features
        ```

        ## Capture

        ```meta
        type: feature
        ```

        Write a task down in one line, from anywhere. The box sits in the header.

        ```text
        not a diagram
        ```

        ```mermaid
        flowchart LR
          Box --> Inbox
        ```

        ```mermaid
        flowchart LR
          Second --> Diagram
        ```

        ### Quick capture

        ```meta
        type: sub-feature
        ```

        The box itself.

        ## Steps

        ```meta
        type: feature
        ```

        Break a task into steps.

        ### Splitting

        ```mermaid
        flowchart LR
          Under --> Sub
        ```
        """;

    [Fact]
    public void A_feature_s_diagram_is_its_first_mermaid_block_before_its_first_sub_heading()
    {
        var graph = Build(features: FeaturesWithDiagrams);

        var capture = Assert.Single(graph.Features, feature => feature.Key == Capture);
        Assert.Equal("flowchart LR\n  Box --> Inbox", capture.Diagram);
        Assert.Equal("Write a task down in one line, from anywhere. The box sits in the header.", capture.Lead);
        Assert.Null(Assert.Single(graph.Features, feature => feature.Key == Steps).Diagram);
        Assert.All(Build().Features, feature => Assert.Null(feature.Diagram));
    }

    [Fact]
    public void A_stale_journey_carries_the_page_s_signature_and_the_one_its_run_proved()
    {
        var stale = Assert.Single(Build(run: Run("an-older-signature")).Journeys);
        Assert.Equal(("sig", "an-older-signature"), (stale.Signature, stale.RunSignature));

        var predates = Assert.Single(Build(run: Run(null)).Journeys);
        Assert.Equal(DomainBehaviourRunState.Stale, predates.Run.State);
        Assert.Equal(("sig", (string?)null), (predates.Signature, predates.RunSignature));
    }

    private static DomainBehaviourRequirement Requirement(DomainBehaviour graph, string key) =>
        Assert.Single(graph.Requirements, requirement => requirement.Key == key);

    private static DomainBehaviour Build(DevbookTraceTable? trace = null, ScenarioRun? run = null, DevbookEvidence? evidence = null, string features = Features, string? evidenceRef = DevbookEvidence.DefaultRef)
    {
        var file = ScenarioPageParser.ParseFile(Scenarios, ".devbook/domain/tasks/scenarios.md");
        var journey = Assert.Single(file.Scenarios);
        var scenario = new DevbookScenario(
            journey,
            "tasks/scenarios.md",
            "sig",
            run,
            ScenarioEvidence.StateOf(journey, "sig", run),
            Path.Combine(Path.GetTempPath(), "behaviour-graph-tests", "scenarios", "capture-a-task"))
        {
            Evidence = evidence
        };

        return DomainBehaviourGraph.Build(
            "Tasks",
            "tasks",
            [File("features.md", features), File("requirements.md", Requirements), File("scenarios.md", Scenarios)],
            trace,
            new DevbookScenarioCatalog([scenario]),
            evidenceRef: evidenceRef);
    }

    private static DomainChapterFile File(string name, string markdown) =>
        DomainUnits.Parse(markdown, $".devbook/domain/tasks/{name}");

    private static ScenarioRun Run(string? signature) => new(
        3,
        signature,
        RanAt,
        null,
        [
            new ScenarioRunPart("Write it down", "write-it-down", ScenarioOutcome.Passed, 1200, null),
            new ScenarioRunPart("Break it up", "break-it-up", ScenarioOutcome.Passed, 800, null)
        ],
        new Dictionary<string, ScenarioRunShot>
        {
            ["inbox-with-task"] = new("inbox-with-task", "inbox-with-task.png", "write-it-down", RanAt)
        });

    private static DevbookTraceTable Trace(params DevbookTraceRow[] rows) =>
        new("main", "7c41e2a0b1c2d3e4", RanAt, 2, rows) { EvidenceRef = "evidence/main" };

    private static DevbookTraceRow Row(string key, IReadOnlyList<string> linked, string? result, string? proof) =>
        new($".devbook/domain/{key}", "requirement", ["seam", "integration", "e2e"], linked, result, proof, []);
}
