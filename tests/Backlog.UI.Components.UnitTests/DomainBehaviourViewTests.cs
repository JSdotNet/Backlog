namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The Behaviour view as a reader sees it (<c>.devbook/domain/devbook/features.md#behaviour-view</c>):
/// a root switch of three with their counts, every node folded closed with its first
/// line, the Requirements root's proof chips, a case a part walks showing Proved by and
/// the part's shot, a context with no journeys, the source line, and no word meter.
/// </summary>
public sealed class DomainBehaviourViewTests
{
    private static readonly DateTimeOffset RanAt = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    internal static DomainBehaviour Graph(DomainBehaviourSource source = DomainBehaviourSource.Evidence, bool journeys = true, bool stale = false, string? diagram = null, string? runSignature = "a1b2c3")
    {
        const string capture = "tasks/features.md#capture";
        const string journeyKey = "tasks/scenarios.md#capture-a-task";
        // No source is no run: every shot is still to take, and the marks stop at linked.
        var none = source == DomainBehaviourSource.None;
        var runState = none ? DomainBehaviourRunState.NeverRun : stale ? DomainBehaviourRunState.Stale : DomainBehaviourRunState.Passed;
        var shot = new DomainBehaviourShot("inbox-with-task", "The inbox with the task", journeys && !none ? "C:/runs/inbox-with-task.png" : null, journeyKey, stale) { RanAt = none ? null : RanAt };
        var proof = new DomainBehaviourCaseProof(journeyKey, "Capture a task", "write-it-down", "Write it down", 1, runState, shot);

        var keeps = new DomainBehaviourRequirement(
            "tasks/requirements.md#requirement-a-captured-task-keeps-its-words",
            "A captured task keeps its words",
            "The system SHALL keep a captured task's words as written.",
            new DomainBehaviourMark(none ? DomainBehaviourRung.Linked : stale ? DomainBehaviourRung.Passed : DomainBehaviourRung.Proven, "seam"),
            capture,
            [
                new DomainBehaviourCase("Capturing keeps the words", "scenario-capturing-keeps-the-words", [], "seam · CaptureSeamTests.Capturing_keeps_the_words", none ? DomainBehaviourRung.Linked : DomainBehaviourRung.Proven, journeys ? proof : null),
                new DomainBehaviourCase("An empty line is refused", "scenario-an-empty-line-is-refused",
                    [new DomainScenarioStep("Given", ["the capture box is open"]), new DomainScenarioStep("When", ["the person presses Enter on an empty line"]), new DomainScenarioStep("Then", ["nothing is captured"])],
                    null, none ? DomainBehaviourRung.Linked : DomainBehaviourRung.Passed, null)
            ]);
        var lands = new DomainBehaviourRequirement(
            "tasks/requirements.md#requirement-a-captured-task-lands-in-the-inbox",
            "A captured task lands in the inbox",
            "The system SHALL put a captured task in the inbox.",
            new DomainBehaviourMark(DomainBehaviourRung.UnitOnly, "unit"),
            capture,
            [],
            "wrong level: linked at the unit level only");
        var archived = new DomainBehaviourRequirement(
            "tasks/requirements.md#requirement-an-archived-task-stays-searchable",
            "An archived task stays searchable",
            "The system SHALL keep an archived task searchable.",
            new DomainBehaviourMark(DomainBehaviourRung.NoTest, null),
            null,
            []);

        var journey = new DomainBehaviourJourney(
            journeyKey,
            "Capture a task",
            "A person writes a task down and breaks it into steps.",
            new DomainBehaviourRun(runState, none ? null : RanAt, none ? 0 : 1, 1),
            [shot],
            [new DomainBehaviourLink(capture, "Capture")],
            [new DomainBehaviourPart(1, "Write it down", "write-it-down", [new DomainBehaviourStep("When", "the person writes Buy milk")], shot,
                runState,
                [new DomainBehaviourProof("Capturing keeps the words", keeps.Key, keeps.Shall, keeps.Mark)])])
        {
            Signature = "d4e5f6",
            RunSignature = none ? null : stale ? runSignature : "d4e5f6"
        };

        var feature = new DomainBehaviourFeature(capture, "Capture", "Write a task down in one line.", "Write a task down in one line.\nThe box sits in the header.", 1, [keeps, lands],
            journeys ? [new DomainBehaviourLink(journeyKey, "Capture a task")] : [])
        {
            Diagram = diagram
        };

        var line = source switch
        {
            DomainBehaviourSource.Evidence => "Proof from evidence/main · trace of 7c41e2a, run 3 Dec 2026 · testing level 2",
            DomainBehaviourSource.Committed => "Proof from the run committed beside scenarios.md (3 Dec 2026) · evidence/main holds no trace",
            _ => "No evidence yet · marks stop at linked, and no run has left a screenshot"
        };

        return new DomainBehaviour("Tasks", [new DomainBehaviourFeatureGroup(null, [feature])], [keeps, lands, archived], journeys ? [journey] : [], source, line);
    }

    private static IRenderedComponent<DomainBehaviourView> View(BunitContext context, DomainBehaviour graph, Action<ComponentParameterCollectionBuilder<DomainBehaviourView>>? more = null)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render<DomainBehaviourView>(parameters =>
        {
            parameters.Add(p => p.Graph, graph);
            more?.Invoke(parameters);
        });
    }

    [Fact]
    public void The_root_switch_offers_three_roots_with_their_counts_one_pressed()
    {
        using var context = new BunitContext();
        var view = View(context, Graph());

        var roots = view.FindAll("[data-testid='domain-behaviour-roots'] button");
        Assert.Equal(["Features 1", "Requirements 3", "Journeys 1"], roots.Select(root => string.Join(' ', root.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal(["true", "false", "false"], roots.Select(root => root.GetAttribute("aria-pressed")));

        view.Find("[data-testid='domain-behaviour-root-journeys']").Click();

        Assert.Equal("journeys", view.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
        Assert.Equal("true", view.Find("[data-testid='domain-behaviour-root-journeys']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Every_node_starts_folded_showing_its_first_line()
    {
        using var context = new BunitContext();
        var view = View(context, Graph());

        var feature = view.Find("[data-testid='domain-behaviour-feature']");
        Assert.Contains("Capture", feature.TextContent);
        Assert.Contains("Write a task down in one line.", feature.TextContent);
        Assert.Contains("1 unit only", view.Find("[data-testid='domain-behaviour-weakest']").TextContent);
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-feature-body']"));
        Assert.Equal("false", view.Find("[data-testid='domain-behaviour-feature-trigger']").GetAttribute("aria-expanded"));

        view.Find("[data-testid='domain-behaviour-feature-trigger']").Click();

        Assert.Equal(2, view.FindAll("[data-testid='domain-behaviour-requirement']").Count);
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-requirement-body']"));
        Assert.Contains("The box sits in the header.", view.Find("[data-testid='domain-behaviour-feature-body']").TextContent);
    }

    [Fact]
    public void An_unfolded_feature_s_line_drops_its_first_sentence_its_lead_opens_with()
    {
        using var context = new BunitContext();
        var view = View(context, Graph());

        view.Find("[data-testid='domain-behaviour-feature-trigger']").Click();

        var trigger = view.Find("[data-testid='domain-behaviour-feature-trigger']");
        Assert.Null(trigger.QuerySelector(".domain-behaviour__first"));
        Assert.DoesNotContain("Write a task down in one line.", trigger.TextContent, StringComparison.Ordinal);
        Assert.Contains("Capture", trigger.QuerySelector(".domain-behaviour__name")!.TextContent, StringComparison.Ordinal);
        Assert.Contains("2 R", trigger.QuerySelector("[data-testid='domain-behaviour-feature-counts']")!.TextContent, StringComparison.Ordinal);
        Assert.NotNull(trigger.QuerySelector("[data-testid='domain-behaviour-weakest']"));
        var lead = view.Find("[data-testid='domain-behaviour-feature-body'] .domain-behaviour__lead");
        Assert.Equal("Write a task down in one line.", lead.TextContent.Trim());

        trigger.Click();

        var folded = view.Find("[data-testid='domain-behaviour-feature-trigger']");
        Assert.Equal("Write a task down in one line.", folded.QuerySelector(".domain-behaviour__first")!.TextContent.Trim());
    }

    [Fact]
    public void An_unfolded_requirement_s_line_shows_its_title_and_its_body_the_sentence()
    {
        const string title = "An archived task stays searchable";
        const string sentence = "The system SHALL keep an archived task searchable.";
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Requirements));
        view.Find("[data-testid='domain-behaviour-chip-no-test']").Click();
        Assert.Equal(sentence, Line());

        view.Find("[data-testid='domain-behaviour-requirement-trigger']").Click();

        Assert.Equal(title, Line());
        Assert.NotNull(view.Find("[data-testid='domain-behaviour-requirement-trigger'] [data-testid='domain-behaviour-mark']"));
        // Outside the button, or pressing on its words would fold the row instead of selecting them.
        var said = Assert.Single(view.FindAll("[data-testid='domain-behaviour-requirement'] p"), paragraph => paragraph.TextContent.Trim() == sentence);
        Assert.Null(said.Closest("button"));

        view.Find("[data-testid='domain-behaviour-requirement-trigger']").Click();
        Assert.Equal(sentence, Line());

        string Line() => view.Find("[data-testid='domain-behaviour-requirement-trigger'] .domain-behaviour__text").TextContent.Trim();
    }

    [Fact]
    public void An_unfolded_requirement_with_no_sentence_says_its_title_once()
    {
        using var context = new BunitContext();
        var graph = Graph();
        var untold = graph.Requirements[^1] with { Shall = graph.Requirements[^1].Title };
        var view = View(context, graph with { Requirements = [untold] }, parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Requirements)
            .Add(p => p.Open, untold.Key));

        Assert.Contains(untold.Title, view.Find("[data-testid='domain-behaviour-requirement-trigger']").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(untold.Title, view.Find("[data-testid='domain-behaviour-requirement-body']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chip_shows_only_the_requirements_on_its_rung_and_the_faults_carry_their_tone()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Requirements));

        Assert.Equal(3, view.FindAll("[data-testid='domain-behaviour-requirement']").Count);
        Assert.Equal(["Capture", "No feature"], view.FindAll("[data-testid='domain-behaviour-caption']").Select(caption => caption.TextContent.Replace("F", string.Empty, StringComparison.Ordinal).Trim()));
        Assert.Contains("domain-behaviour__chip--warning", view.Find("[data-testid='domain-behaviour-chip-unit-only']").ClassName);
        Assert.Contains("domain-behaviour__chip--danger", view.Find("[data-testid='domain-behaviour-chip-no-test']").ClassName);

        view.Find("[data-testid='domain-behaviour-chip-no-test']").Click();

        var only = Assert.Single(view.FindAll("[data-testid='domain-behaviour-requirement']"));
        Assert.Equal("no-test", only.GetAttribute("data-rung"));
        Assert.Equal("true", view.Find("[data-testid='domain-behaviour-chip-no-test']").GetAttribute("aria-pressed"));
        Assert.Equal("false", view.Find("[data-testid='domain-behaviour-chip-all']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void A_case_a_part_walks_shows_Proved_by_and_the_part_s_shot_instead_of_its_steps()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Requirements)
            .Add(p => p.Open, "tasks/requirements.md#requirement-a-captured-task-keeps-its-words"));

        var cases = view.FindAll("[data-testid='domain-behaviour-case-trigger']");
        cases[0].Click();
        cases = view.FindAll("[data-testid='domain-behaviour-case-trigger']");
        cases[1].Click();

        var proved = view.Find("[data-testid='domain-behaviour-case'][data-proved='part']");
        Assert.Contains("Capture a task › 1. Write it down", proved.QuerySelector("[data-testid='domain-behaviour-proved-by']")!.TextContent);
        Assert.Equal("inbox-with-task", proved.QuerySelector("[data-testid='domain-behaviour-shot']")!.GetAttribute("data-label"));
        Assert.Null(proved.QuerySelector("[data-testid='domain-behaviour-steps']"));

        var seam = view.Find("[data-testid='domain-behaviour-case'][data-proved='seam']");
        Assert.Equal(3, seam.QuerySelectorAll("[data-testid='domain-behaviour-steps'] li").Length);
        Assert.Contains("proved at the seam only", seam.TextContent);

        view.Find("[data-testid='domain-behaviour-open-part']").Click();

        Assert.Equal("journeys", view.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
        Assert.NotNull(view.Find("[data-testid='domain-behaviour-part-body']"));
        var steps = view.FindAll("[data-testid='domain-behaviour-part-body'] [data-testid='domain-behaviour-steps'] li");
        Assert.NotEmpty(steps);
        Assert.All(steps, step => Assert.Matches(@"^\s*(Given|When|Then|And) \S", step.TextContent));
    }

    [Fact]
    public void A_part_in_another_context_s_journey_is_named_with_nothing_to_open()
    {
        using var context = new BunitContext();
        // The case's part is in a journey of another context: not on this graph's Journeys root.
        var view = View(context, Graph() with { Journeys = [] }, parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Requirements)
            .Add(p => p.Open, "tasks/requirements.md#requirement-a-captured-task-keeps-its-words"));

        view.FindAll("[data-testid='domain-behaviour-case-trigger']")[0].Click();

        Assert.Contains("Capture a task › 1. Write it down", view.Find("[data-testid='domain-behaviour-proved-by']").TextContent);
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-open-part']"));
    }

    [Fact]
    public void A_part_lists_the_cases_it_proves()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Journeys)
            .Add(p => p.Open, "tasks/scenarios.md#capture-a-task"));

        Assert.Contains("Capture", view.Find("[data-testid='domain-behaviour-walks']").TextContent);
        view.Find("[data-testid='domain-behaviour-part-trigger']").Click();

        var proof = view.Find("[data-testid='domain-behaviour-proof']");
        Assert.Contains("Capturing keeps the words", proof.TextContent);
        Assert.Contains("The system SHALL keep a captured task's words as written.", proof.TextContent);
        Assert.Equal("proven", view.Find("[data-testid='domain-behaviour-proof-mark']").GetAttribute("data-rung"));
    }

    [Fact]
    public void A_stale_journey_reads_stale_with_its_date_and_greys_its_shots()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(stale: true), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));

        Assert.Equal($"stale · ran {DomainBehaviourWords.Date(RanAt)}", view.Find("[data-testid='domain-behaviour-run']").TextContent.Trim());
        var frame = view.Find("[data-testid='domain-behaviour-filmstrip-shot']");
        Assert.Contains("domain-behaviour-shot--stale", frame.ClassName);
        Assert.Equal("stale", frame.GetAttribute("data-state"));
    }

    private const string Flow = "flowchart LR\n  Box --> Inbox";

    [Fact]
    public void An_unfolded_feature_draws_its_flow_diagram_after_its_lead()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(diagram: Flow));

        Assert.Empty(view.FindAll("[data-testid='diagram-view']"));

        view.Find("[data-testid='domain-behaviour-feature-trigger']").Click();

        var body = view.Find("[data-testid='domain-behaviour-feature-body']");
        var diagram = Assert.Single(body.QuerySelectorAll("[data-testid='diagram-view']"));
        // Named for the feature it is the flow of: a screen reader reads "Capture", not the language.
        Assert.Equal("Capture", diagram.GetAttribute("aria-label"));
        Assert.Equal("Capture", diagram.QuerySelector("[role='img']")!.GetAttribute("aria-label"));
        var order = body.Children.Select(child => child.GetAttribute("data-testid") ?? child.ClassName ?? string.Empty).ToList();
        var lastLead = order.FindLastIndex(entry => entry.Contains("domain-behaviour__opening", StringComparison.Ordinal));
        var drawn = order.IndexOf("diagram-view");
        Assert.Equal(lastLead + 1, drawn);
        Assert.True(drawn < order.FindIndex(entry => entry.Contains("domain-behaviour__crumb", StringComparison.Ordinal)));
        Assert.True(drawn < order.IndexOf("domain-behaviour-requirement"));

        using var without = new BunitContext();
        var plain = View(without, Graph());
        plain.Find("[data-testid='domain-behaviour-feature-trigger']").Click();
        Assert.Empty(plain.FindAll("[data-testid='diagram-view']"));
    }

    [Theory]
    [InlineData("a1b2c3", "The page has changed since this run: its signature is d4e5f6, the run proved a1b2c3.")]
    [InlineData(null, "This run predates page signatures, so it cannot prove the page as it reads now.")]
    public void An_unfolded_stale_journey_says_its_page_changed_since_its_run(string? runSignature, string why)
    {
        using var context = new BunitContext();
        var view = View(context, Graph(stale: true, runSignature: runSignature), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));

        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-stale-note']"));

        view.Find("[data-testid='domain-behaviour-journey-trigger']").Click();

        var note = view.Find("[data-testid='domain-behaviour-journey-body'] [data-testid='domain-behaviour-stale-note']");
        Assert.Equal("warning", note.GetAttribute("data-tone"));
        var text = string.Join(' ', note.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains(why, text, StringComparison.Ordinal);
        Assert.Contains("screenshots are from that run", text, StringComparison.Ordinal);
        Assert.Contains("the cases it proves read passed, not proven, until it runs again", text, StringComparison.Ordinal);
        Assert.Equal($"stale · ran {DomainBehaviourWords.Date(RanAt)}", view.Find("[data-testid='domain-behaviour-run']").TextContent.Trim());

        using var current = new BunitContext();
        var passed = View(current, Graph(), parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Journeys)
            .Add(p => p.Open, "tasks/scenarios.md#capture-a-task"));
        Assert.NotNull(passed.Find("[data-testid='domain-behaviour-journey-body']"));
        Assert.Empty(passed.FindAll("[data-testid='domain-behaviour-stale-note']"));
    }

    [Fact]
    public void A_context_with_no_journeys_says_so_and_offers_the_Requirements_root()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(journeys: false), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));

        var empty = view.Find("[data-testid='domain-behaviour-journeys-empty']");
        Assert.Equal("No journeys in Tasks yet", empty.QuerySelector(".empty-state__title")!.TextContent.Trim());

        view.Find("[data-testid='domain-behaviour-read-requirements']").Click();

        Assert.Equal("requirements", view.Find("[data-testid='domain-behaviour']").GetAttribute("data-root"));
    }

    [Theory]
    [InlineData(DomainBehaviourSource.Evidence, false)]
    [InlineData(DomainBehaviourSource.Committed, true)]
    public void The_source_line_says_where_the_proof_came_from_in_its_tone(DomainBehaviourSource source, bool warning)
    {
        using var context = new BunitContext();
        var view = View(context, Graph(source));

        var line = view.Find("[data-testid='domain-behaviour-source']");
        Assert.StartsWith("Proof from", line.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(warning, line.ClassName!.Contains("warning", StringComparison.Ordinal));
    }

    [Fact]
    public void A_shot_draws_the_picture_the_host_reads_and_a_shot_no_run_took_reads_not_run_yet()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Journeys)
            .Add(p => p.ShotImage, (shot, _) => Task.FromResult<string?>($"data:image/png;base64,{shot.Label}")));

        Assert.Equal("data:image/png;base64,inbox-with-task", view.Find("[data-testid='domain-behaviour-filmstrip-shot'] img").GetAttribute("src"));

        using var other = new BunitContext();
        var notRun = other.Render<DomainBehaviourFrame>(parameters => parameters.Add(p => p.Shot, new DomainBehaviourShot("x", "", null, "j", false)));
        Assert.Equal("not run yet", notRun.Find(".domain-behaviour-shot__placeholder").TextContent.Trim());
    }

    [Fact]
    public void A_committed_run_badges_its_shots()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(DomainBehaviourSource.Committed), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));

        var line = view.Find("[data-testid='domain-behaviour-source']");
        Assert.Equal("committed", line.GetAttribute("data-source"));
        Assert.Contains("warning", line.ClassName, StringComparison.Ordinal);
        Assert.Equal("committed run", view.Find("[data-testid='domain-behaviour-filmstrip-shot'] .domain-behaviour-shot__committed").TextContent.Trim());

        using var evidence = new BunitContext();
        var fromEvidence = View(evidence, Graph(), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));
        Assert.Empty(fromEvidence.FindAll(".domain-behaviour-shot__committed"));
    }

    [Fact]
    public void A_shot_the_evidence_ref_published_carries_no_committed_badge_on_a_committed_page()
    {
        using var context = new BunitContext();
        var frame = context.Render<DomainBehaviourFrame>(parameters => parameters
            .Add(p => p.Shot, new DomainBehaviourShot("x", "", "C:/runs/x.png", "j", false) { FromEvidence = true })
            .Add(p => p.Committed, true));

        Assert.Empty(frame.FindAll(".domain-behaviour-shot__committed"));
    }

    [Fact]
    public void With_no_source_the_shots_read_not_run_yet()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(DomainBehaviourSource.None), parameters => parameters
            .Add(p => p.Root, DomainBehaviourRoot.Journeys)
            .Add(p => p.Open, "tasks/scenarios.md#capture-a-task"));

        var line = view.Find("[data-testid='domain-behaviour-source']");
        Assert.Equal("none", line.GetAttribute("data-source"));
        Assert.DoesNotContain("warning", line.ClassName, StringComparison.Ordinal);
        Assert.Contains("marks stop at linked", line.TextContent, StringComparison.Ordinal);
        Assert.Equal("not run yet", view.Find("[data-testid='domain-behaviour-filmstrip-shot'] .domain-behaviour-shot__placeholder").TextContent.Trim());
        Assert.Empty(view.FindAll(".domain-behaviour-shot__committed"));

        view.Find("[data-testid='domain-behaviour-root-requirements']").Click();

        string[] beyondLinked = ["passed", "proven"];
        var marks = view.FindAll("[data-testid='domain-behaviour-requirement']").Select(requirement => requirement.GetAttribute("data-rung")).ToList();
        Assert.NotEmpty(marks);
        Assert.DoesNotContain(marks, rung => beyondLinked.Contains(rung));
    }

    [Fact]
    public void Unfold_one_level_opens_the_next_level_down_on_each_press()
    {
        using var context = new BunitContext();
        var view = View(context, Graph());

        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-fold-all']"));

        view.Find("[data-testid='domain-behaviour-unfold']").Click();

        Assert.NotNull(view.Find("[data-testid='domain-behaviour-feature-body']"));
        Assert.Equal(2, view.FindAll("[data-testid='domain-behaviour-requirement']").Count);
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-requirement-body']"));

        view.Find("[data-testid='domain-behaviour-unfold']").Click();

        Assert.Equal(2, view.FindAll("[data-testid='domain-behaviour-requirement-body']").Count);
        Assert.Equal(2, view.FindAll("[data-testid='domain-behaviour-case']").Count);
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-case-body']"));

        view.Find("[data-testid='domain-behaviour-unfold']").Click();

        Assert.Equal(2, view.FindAll("[data-testid='domain-behaviour-case-body']").Count);
        Assert.Empty(view.FindAll("[aria-expanded='false']"));
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-unfold']"));
    }

    [Theory]
    [InlineData(DomainBehaviourRoot.Requirements, "domain-behaviour-requirement-body", 3)]
    [InlineData(DomainBehaviourRoot.Journeys, "domain-behaviour-journey-body", 1)]
    public void Unfold_one_level_opens_the_top_level_of_any_root(DomainBehaviourRoot root, string body, int count)
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters.Add(p => p.Root, root));

        view.Find("[data-testid='domain-behaviour-unfold']").Click();

        Assert.Equal(count, view.FindAll($"[data-testid='{body}']").Count);
    }

    [Fact]
    public void Fold_all_folds_every_node_back_to_its_first_line()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters
            .Add(p => p.Open, "tasks/requirements.md#requirement-a-captured-task-keeps-its-words"));

        Assert.NotNull(view.Find("[data-testid='domain-behaviour-requirement-body']"));

        view.Find("[data-testid='domain-behaviour-fold-all']").Click();

        Assert.Empty(view.FindAll("[aria-expanded='true']"));
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-feature-body']"));
        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-fold-all']"));
        Assert.NotNull(view.Find("[data-testid='domain-behaviour-unfold']"));
    }

    [Fact]
    public void A_root_with_nothing_to_fold_draws_neither_control()
    {
        using var context = new BunitContext();
        var view = View(context, Graph(journeys: false), parameters => parameters.Add(p => p.Root, DomainBehaviourRoot.Journeys));

        Assert.Empty(view.FindAll("[data-testid='domain-behaviour-folds']"));
    }

    [Theory]
    [InlineData(DomainBehaviourRoot.Features)]
    [InlineData(DomainBehaviourRoot.Requirements)]
    [InlineData(DomainBehaviourRoot.Journeys)]
    public void No_word_count_is_drawn(DomainBehaviourRoot root)
    {
        using var context = new BunitContext();
        var view = View(context, Graph(), parameters => parameters.Add(p => p.Root, root));

        // Unfold every node, so a meter inside a fold cannot hide from the check.
        for (var unfolded = 0; unfolded < 20; unfolded++)
        {
            var closed = view.FindAll("[aria-expanded='false']").FirstOrDefault();
            if (closed is null) break;
            closed.Click();
        }

        var section = view.Find("[data-testid='domain-behaviour']");
        Assert.Equal(root.ToString().ToLowerInvariant(), section.GetAttribute("data-root"));
        Assert.Empty(view.FindAll("[data-testid*='meter'], [class*='meter']"));
        Assert.DoesNotContain("Folded:", section.TextContent, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\d[\d,]*\s+words?\b", section.TextContent);
    }
}
