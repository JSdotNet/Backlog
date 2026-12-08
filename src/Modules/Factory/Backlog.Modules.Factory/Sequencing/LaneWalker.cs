using System.Text.Json.Nodes;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// What a run's gate conditions are read against: the facts of the run's worktree at the
/// moment the run moves.
/// </summary>
/// <param name="TargetBranch">The run's pinned target branch, or null when unknown.</param>
/// <param name="DefaultBranch">The repository's default branch, or null when unknown.</param>
/// <param name="ChangedPaths">The paths the change touched, or null when unknown.</param>
public sealed record GateFacts(string? TargetBranch, string? DefaultBranch, IReadOnlyCollection<string>? ChangedPaths);

/// <summary>A step a caller asked for that the run cannot take: the code names the rule.</summary>
public sealed class SequencerRefusal(string code, string message) : InvalidOperationException(message)
{
    /// <summary>The rule, such as <c>sequencer.wrong_step</c>.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Walks a run through its pinned configuration (devbook's engine contract, <b>The
/// Sequencer</b>): the shared start, the lane Scope's kind picks, each step's edge for the
/// outcome the runner reports, a step's <c>when</c>, the budgets that bound every loop, and the
/// gates a condition passes over. Pure: it reads and changes the <see cref="SequencerRun"/> it
/// is handed and nothing else, so the store and the clock stay its caller's.
/// </summary>
public static class LaneWalker
{
    /// <summary>The fields of a <c>phases</c> entry a phase step may carry, handed to the
    /// runner as the step's <c>fields</c>.</summary>
    private static readonly string[] StepFields = ["agent", "skill", "model", "effort", "mcp", "before", "after", "app", "targets", "withReview"];

    /// <summary>The gate keys handed to the runner with a gate.</summary>
    private static readonly string[] GateFields = ["purpose", "prompt", "show", "mode", "text", "timeout", "approvingReview"];

    /// <summary>The gate kinds that hold nothing — they inform and the run passes them.</summary>
    private const string Notification = "notification";

    /// <summary>Parses a pinned configuration.</summary>
    public static JsonObject Parse(string configuration) =>
        JsonNode.Parse(configuration) as JsonObject
            ?? throw new SequencerRefusal("sequencer.configuration", "The pinned configuration is not a JSON object.");

    /// <summary>
    /// The step the run stands at, as <c>next_step</c> answers it: <c>{ step, phase,
    /// stageIndex, budgetLeft, fields }</c>, <c>{ together: [implement, review] }</c>,
    /// <c>{ gate }</c>, or <c>{ done: true }</c>. <c>stageIndex</c> is left for the caller, who
    /// knows the run's stages.
    /// </summary>
    public static JsonObject Describe(SequencerRun run, JsonObject configuration)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(configuration);

        if (run.Done) return new JsonObject { ["done"] = true };

        if (run.Current is SequencerSteps.UpdateBase or SequencerSteps.Scope)
        {
            return StepAnswer(run.Current, "phase-" + run.Current, null, new JsonObject());
        }

        var step = Step(configuration, run, run.Current);

        if (Gate(step) is { } gate) return new JsonObject { ["gate"] = GateAnswer(run.Current, gate) };

        if (Together(configuration, run, run.Current, step) is { } reviewId)
        {
            return new JsonObject
            {
                ["together"] = new JsonArray(
                    StepAnswer(run.Current, Phase(step), BudgetLeft(run, run.Current, step), Fields(step)),
                    StepAnswer(reviewId, Phase(Step(configuration, run, reviewId)), BudgetLeft(run, reviewId, Step(configuration, run, reviewId)), Fields(Step(configuration, run, reviewId)))),
            };
        }

        return StepAnswer(run.Current, Phase(step), BudgetLeft(run, run.Current, step), Fields(step));
    }

    /// <summary>
    /// Records <paramref name="outcome"/> for <paramref name="stepId"/> and takes its edge: after
    /// Scope, into the lane that claims <paramref name="kind"/>; a step whose <c>when</c> does
    /// not hold its <c>skipped</c> edge; a spent budget to the next gate; a gate whose condition
    /// does not match past it, recorded in <see cref="SequencerRun.Skipped"/>. Answers the gates
    /// this move passed over.
    /// </summary>
    /// <exception cref="SequencerRefusal">The step is not where the run stands, the outcome is
    /// not one the block reports or the gate holds, or no lane claims the kind.</exception>
    public static IReadOnlyList<SkippedGate> Complete(
        SequencerRun run,
        JsonObject configuration,
        string stepId,
        string outcome,
        string? kind,
        GateFacts facts,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(facts);

        if (run.Done) throw new SequencerRefusal("sequencer.done", "The run has passed its last step.");

        var skipped = new List<SkippedGate>();

        // Any block may end blocked: it stops the run on that stage and is never an edge. The
        // time is kept, as the failure the repository's failures in a row count; any later
        // outcome means the run moved on.
        if (outcome == SequencerSteps.Blocked)
        {
            run.BlockedAt = now;
            return skipped;
        }

        run.BlockedAt = null;

        if (stepId == SequencerSteps.UpdateBase || stepId == SequencerSteps.Scope)
        {
            RequireCurrent(run, stepId);
            CompleteSharedStart(run, configuration, stepId, outcome, kind, facts, now, skipped);
            return skipped;
        }

        // Under together, Implement's outcome comes first and stands the run at Review, so
        // every step is reported where the run stands.
        RequireCurrent(run, stepId);
        var step = Step(configuration, run, stepId);

        if (Gate(step) is { } gate)
        {
            var held = run.Decisions.TryGetValue(stepId, out var decision) ? decision.Decision : null;
            if (!string.Equals(held, outcome, StringComparison.Ordinal))
            {
                throw new SequencerRefusal(
                    "sequencer.gate_not_answered",
                    held is null
                        ? $"The gate '{stepId}' holds no answer yet: wait for it with wait_gate, or record the person's answer with decide_gate."
                        : $"The gate '{stepId}' was answered '{held}', not '{outcome}'.");
            }

            MoveTo(run, configuration, Edge(step, stepId, outcome), facts, now, skipped);
            return skipped;
        }

        var phase = BasePhase(Phase(step));
        RequireOutcome(phase, outcome);

        run.Passes[stepId] = run.Passes.GetValueOrDefault(stepId) + 1;
        run.PhaseOutcomes[phase] = outcome;

        // Implement's outcome under together: Review reads the finished slice next, so the run
        // stands at Review until its outcome arrives, unless Implement went back to Scope.
        if (Together(configuration, run, stepId, step) is { } reviewId && outcome != "revise-scope")
        {
            run.Current = reviewId;
            return skipped;
        }

        var target = Edge(step, stepId, outcome);

        // A new slice starts Review's rounds again: its budget is per slice.
        if (outcome == "next-slice") run.Passes.Remove(stepId);

        if (target is not null
            && target != SequencerSteps.Scope
            && Budget(step) is { } budget
            && run.Passes.GetValueOrDefault(stepId) >= budget
            && run.Passes.ContainsKey(target)
            && NextGate(configuration, run, stepId) is { } gateId)
        {
            target = gateId;
        }

        MoveTo(run, configuration, target, facts, now, skipped);
        return skipped;
    }

    /// <summary>The lane object the run follows.</summary>
    public static JsonObject Lane(JsonObject configuration, string lane) =>
        configuration["lanes"]?[lane] as JsonObject
            ?? throw new SequencerRefusal("sequencer.configuration", $"The pinned configuration has no lane '{lane}'.");

    /// <summary>The lane's flow, <c>flow-code</c> or <c>flow-spec</c>, or null before Scope.</summary>
    public static string? Flow(JsonObject configuration, SequencerRun run) =>
        run.Lane is null ? null : Lane(configuration, run.Lane)["flow"]?.GetValue<string>();

    /// <summary>The gate a step holds — its kind and its fields — or null for a phase or a
    /// check. <c>"personal-validation"</c> reads as <c>{ kind: "personal-validation" }</c>, with
    /// the step's own <c>appliesWhen</c>.</summary>
    public static JsonObject? Gate(JsonObject step)
    {
        ArgumentNullException.ThrowIfNull(step);

        return step["gate"] switch
        {
            JsonValue value when value.TryGetValue<string>(out var kind) => new JsonObject
            {
                ["kind"] = kind,
                ["appliesWhen"] = step["appliesWhen"]?.DeepClone(),
            },
            JsonObject gate => (JsonObject)gate.DeepClone(),
            _ => null,
        };
    }

    /// <summary>The gate's kind as the engine names it — <c>notification</c> with its mode
    /// reads <c>notification inform</c> or <c>notification ask</c>.</summary>
    public static string GateKind(JsonObject gate)
    {
        ArgumentNullException.ThrowIfNull(gate);

        var kind = gate["kind"]?.GetValue<string>() ?? string.Empty;
        return kind == Notification ? $"{kind} {gate["mode"]?.GetValue<string>()}" : kind;
    }

    private static void CompleteSharedStart(
        SequencerRun run,
        JsonObject configuration,
        string stepId,
        string outcome,
        string? kind,
        GateFacts facts,
        DateTimeOffset now,
        List<SkippedGate> skipped)
    {
        if (stepId == SequencerSteps.UpdateBase)
        {
            RequireOutcome("phase-update-base", outcome);
            run.PhaseOutcomes["phase-update-base"] = outcome;
            run.Current = SequencerSteps.Scope;
            return;
        }

        RequireOutcome("phase-scope", outcome);
        run.PhaseOutcomes["phase-scope"] = outcome;

        if (string.IsNullOrWhiteSpace(kind))
        {
            throw new SequencerRefusal(
                "sequencer.kind_unknown",
                "Scope's kind picks the lane: pass the kind Scope derived — a flow-code kind such as feature or defect, or a flow-spec folder.");
        }

        var lanes = configuration["lanes"] as JsonObject
            ?? throw new SequencerRefusal("sequencer.configuration", "The pinned configuration has no lanes.");

        var claimed = lanes
            .Where(lane => lane.Value?["kinds"] is JsonArray kinds
                && kinds.Any(claim => claim is JsonValue value && value.TryGetValue<string>(out var text) && text == kind))
            .Select(lane => lane.Key)
            .FirstOrDefault()
            ?? throw new SequencerRefusal("sequencer.kind_unclaimed", $"No lane of the pinned configuration claims the kind '{kind}'.");

        run.Kind = kind;
        run.Lane = claimed;

        var first = Lane(configuration, claimed)["first"]?.GetValue<string>()
            ?? throw new SequencerRefusal("sequencer.configuration", $"The lane '{claimed}' names no first step.");

        MoveTo(run, configuration, first, facts, now, skipped);
    }

    /// <summary>Stands the run at <paramref name="stepId"/>, or past it: a step whose
    /// <c>when</c> does not hold takes its <c>skipped</c> edge, a gate whose condition does not
    /// match takes its passing edge and is recorded, an <c>inform</c> holds nothing.</summary>
    private static void MoveTo(SequencerRun run, JsonObject configuration, string? stepId, GateFacts facts, DateTimeOffset now, List<SkippedGate> skipped)
    {
        run.GateReachedAt = null;

        // Each move ends at a step that runs, a gate that holds, Scope, or the end; the bound
        // only guards a configuration whose skipped edges cycle, which the checker refuses.
        for (var hops = 0; hops < 256; hops++)
        {
            if (stepId is null)
            {
                run.Done = true;
                run.DoneAt = now;
                run.Current = string.Empty;
                return;
            }

            if (stepId == SequencerSteps.Scope)
            {
                run.Current = SequencerSteps.Scope;
                run.Lane = null;
                run.Kind = null;
                run.Passes.Clear();

                // The abandoned lane's outcomes are no merge check of the next one.
                foreach (var phase in run.PhaseOutcomes.Keys.Where(key => key != "phase-update-base").ToList()) run.PhaseOutcomes.Remove(phase);
                return;
            }

            var step = Step(configuration, run, stepId);

            if (step["when"]?["kinds"] is JsonArray kinds
                && !kinds.Any(claim => claim is JsonValue value && value.TryGetValue<string>(out var text) && text == run.Kind))
            {
                stepId = Edge(step, stepId, "skipped");
                continue;
            }

            if (Gate(step) is { } gate)
            {
                var kind = GateKind(gate);

                if (kind == SequencerSteps.NotificationInform)
                {
                    run.Informed.Add(stepId);
                    stepId = PassingEdge(step, stepId, "sent");
                    continue;
                }

                var (applies, condition, reason) = GateConditions.Evaluate(
                    gate["appliesWhen"] as JsonObject, facts.TargetBranch, facts.DefaultBranch, facts.ChangedPaths);

                if (!applies)
                {
                    var passed = new SkippedGate(stepId, kind, condition!, reason!);
                    run.Skipped.Add(passed);
                    skipped.Add(passed);
                    stepId = PassingEdge(step, stepId, IsFactGate(kind) ? SequencerSteps.Cleared : SequencerSteps.Approve);
                    continue;
                }

                run.Current = stepId;
                run.Decisions.Remove(stepId);
                run.GateQuestions.Remove(stepId);
                run.ResumeDue = false;
                run.ResumeQueuedAt = null;
                run.ResumeNote = null;
                run.GateReachedAt = now;
                return;
            }

            run.Current = stepId;
            return;
        }

        throw new SequencerRefusal("sequencer.configuration", "The pinned configuration's edges never reach a step that runs.");
    }

    /// <summary>The nearest gate along <paramref name="from"/>'s edges, through steps the run
    /// has already passed but never back through Scope: where a spent budget sends the run, with
    /// the open items.</summary>
    private static string? NextGate(JsonObject configuration, SequencerRun run, string from)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { from };
        var queue = new Queue<string>([from]);

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            var step = Step(configuration, run, id);

            foreach (var target in Targets(step))
            {
                if (target == SequencerSteps.Scope || !seen.Add(target)) continue;

                if (Gate(Step(configuration, run, target)) is { } gate && GateKind(gate) != "notification inform") return target;

                queue.Enqueue(target);
            }
        }

        return null;
    }

    private static IEnumerable<string> Targets(JsonObject step) => step["next"] switch
    {
        JsonValue value when value.TryGetValue<string>(out var single) => [single],
        JsonObject edges => edges
            .Select(edge => edge.Value is JsonValue target && target.TryGetValue<string>(out var text) ? text : null)
            .Where(text => text is not null)
            .Select(text => text!),
        _ => [],
    };

    /// <summary>The edge <paramref name="outcome"/> takes: the one target of a string
    /// <c>next</c>, the outcome's key of an object, or null at the end.</summary>
    private static string? Edge(JsonObject step, string stepId, string outcome)
    {
        switch (step["next"])
        {
            case null:
                return null;
            case JsonValue value when value.TryGetValue<string>(out var single):
                return single;
            case JsonObject edges when edges.TryGetPropertyValue(outcome, out var target):
                return target is JsonValue text && text.TryGetValue<string>(out var id) ? id : null;
            default:
                throw new SequencerRefusal("sequencer.no_edge", $"The step '{stepId}' has no edge for '{outcome}'.");
        }
    }

    /// <summary>The edge a gate the run passes over takes: <paramref name="outcome"/>'s, or the
    /// one target a string <c>next</c> names.</summary>
    private static string? PassingEdge(JsonObject step, string stepId, string outcome) => Edge(step, stepId, outcome);

    private static bool IsFactGate(string kind) => FactGates.Is(kind);

    private static string? Together(JsonObject configuration, SequencerRun run, string stepId, JsonObject step)
    {
        if (BasePhase(Phase(step)) != "phase-implement"
            || step["withReview"]?.GetValue<string>() != "together"
            || step["next"] is not JsonObject edges
            || edges["built"] is not JsonValue review
            || !review.TryGetValue<string>(out var reviewId))
        {
            return null;
        }

        return BasePhase(Phase(Step(configuration, run, reviewId))) == "phase-review" ? reviewId : null;
    }

    private static JsonObject Step(JsonObject configuration, SequencerRun run, string stepId)
    {
        if (run.Lane is null)
        {
            throw new SequencerRefusal("sequencer.no_lane", "The run has no lane yet: Scope picks it from the kind.");
        }

        return Lane(configuration, run.Lane)["steps"]?[stepId] as JsonObject
            ?? throw new SequencerRefusal("sequencer.unknown_step", $"The lane '{run.Lane}' has no step '{stepId}'.");
    }

    private static string Phase(JsonObject step) =>
        step["phase"]?.GetValue<string>()
        ?? (step["check"]?.GetValue<string>() is { } check ? check : string.Empty);

    /// <summary>A phase id without its qualifier: <c>phase-review:security</c> reads
    /// <c>phase-review</c>.</summary>
    private static string BasePhase(string phase) =>
        phase.IndexOf(':', StringComparison.Ordinal) is var colon and > 0 ? phase[..colon] : phase;

    private static int? Budget(JsonObject step) =>
        step["budget"] is JsonValue value && value.TryGetValue<int>(out var budget) ? budget : null;

    private static int? BudgetLeft(SequencerRun run, string stepId, JsonObject step) =>
        Budget(step) is { } budget ? Math.Max(0, budget - run.Passes.GetValueOrDefault(stepId)) : null;

    private static JsonObject Fields(JsonObject step)
    {
        var fields = new JsonObject();
        foreach (var name in StepFields)
        {
            if (step[name] is { } value) fields[name] = value.DeepClone();
        }

        return fields;
    }

    private static JsonObject StepAnswer(string stepId, string phase, int? budgetLeft, JsonObject fields) => new()
    {
        ["step"] = stepId,
        ["phase"] = phase,
        ["stageIndex"] = null,
        ["budgetLeft"] = budgetLeft,
        ["fields"] = fields,
    };

    private static JsonObject GateAnswer(string stepId, JsonObject gate)
    {
        var answer = new JsonObject { ["step"] = stepId, ["kind"] = gate["kind"]?.DeepClone() };
        foreach (var name in GateFields)
        {
            if (gate[name] is { } value) answer[name] = value.DeepClone();
        }

        return answer;
    }

    private static void RequireCurrent(SequencerRun run, string stepId)
    {
        if (!string.Equals(run.Current, stepId, StringComparison.Ordinal))
        {
            throw new SequencerRefusal(
                "sequencer.wrong_step",
                $"The run stands at '{run.Current}', not '{stepId}': call next_step for the step to run.");
        }
    }

    private static void RequireOutcome(string phase, string outcome)
    {
        if (!SequencerBlocks.Outcomes.TryGetValue(phase, out var outcomes) || !outcomes.Contains(outcome, StringComparer.Ordinal))
        {
            throw new SequencerRefusal(
                "sequencer.unknown_outcome",
                $"'{outcome}' is not an outcome {phase} reports. It reports {string.Join(", ", outcomes ?? [])}.");
        }
    }
}

/// <summary>Delivery's blocks and the closed outcome set each reports (devbook's engine
/// contract, <b>Blocks</b>), read from the checker's own table so the two never drift.</summary>
public static class SequencerBlocks
{
    /// <summary>Every block's outcomes, by its phase id or <c>ready</c>.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Outcomes { get; } =
        Checking.FactoryBlocks.Blocks
            .Where(block => block.Key != Checking.FactoryBlocks.PersonalValidation)
            .ToDictionary(block => block.Key, block => block.Value.Outcomes, StringComparer.Ordinal);
}
