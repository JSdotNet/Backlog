using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// What a run's gate conditions are read against: the facts of the run's worktree at the
/// moment the run moves.
/// </summary>
/// <param name="TargetBranch">The run's pinned target branch, or null when unknown.</param>
/// <param name="DefaultBranch">The repository's default branch, or null when unknown.</param>
/// <param name="ChangedPaths">The paths the change touched, or null when unknown.</param>
public sealed record GateFacts(string? TargetBranch, string? DefaultBranch, IReadOnlyCollection<string>? ChangedPaths)
{
    /// <summary>The change's size, read only where Personal Validation may be passed by a small
    /// one; null when it was not read or is unknown, which holds the gate.</summary>
    public ChangeSize? Size { get; init; }
}

/// <summary>A step a caller asked for that the run cannot take: the code names the rule.</summary>
public sealed class SequencerRefusal(string code, string message) : InvalidOperationException(message)
{
    /// <summary>The rule, such as <c>sequencer.wrong_step</c>.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Walks a run through its pinned configuration, giving the answers devbook's local sequencer
/// (<c>plugins/delivery/tools/factory/sequencer.mjs</c>) gives over the same file, held to the
/// walk vectors under <c>tests/Fixtures/factory-walks/</c>. One difference is Backlog's own: an
/// <c>inform</c> whose condition holds is sent as the run passes it, so the run never stands at it.
/// Pure: it changes only the <see cref="SequencerRun"/> it is handed.
/// </summary>
/// <remarks>Rule: local ADR 0094 §25 and §26</remarks>
public static class LaneWalker
{
    /// <summary>The fields of a <c>phases</c> entry a phase step may carry, handed to the
    /// runner as the step's <c>fields</c>.</summary>
    private static readonly string[] StepFields = ["agent", "skill", "model", "effort", "mcp", "before", "after", "app", "targets"];

    /// <summary>The phase the ready check answers under.</summary>
    private const string ReadyPhase = "phase-ready";

    /// <summary>The outcome a step its kind skips takes.</summary>
    private const string SkippedOutcome = "skipped";

    /// <summary>Parses a pinned configuration.</summary>
    public static JsonObject Parse(string configuration) =>
        JsonNode.Parse(configuration) as JsonObject
            ?? throw new SequencerRefusal("sequencer.configuration", "The pinned configuration is not a JSON object.");

    /// <summary>
    /// The step the run stands at, as <c>next_step</c> answers it: <c>{ step, phase, budgetLeft,
    /// fields }</c>, with <c>continues</c> naming the step whose session it runs in, a pair <c>{ together: [previous, step], mode }</c>, <c>{ gate: { id, kind,
    /// … } }</c>, or <c>{ done: true }</c> with the <c>reason</c> a run that escalated ends with.
    /// Changes nothing.
    /// </summary>
    public static JsonObject Describe(SequencerRun run, JsonObject configuration)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(configuration);

        if (run.Done)
        {
            var done = new JsonObject { ["done"] = true };
            if (run.Reason is { } reason) done["reason"] = reason;
            return done;
        }

        if (run.Current is SequencerSteps.UpdateBase or SequencerSteps.Scope)
        {
            return StepAnswer(run.Current, "phase-" + run.Current, null, new JsonObject(), Continued(configuration, run, run.Current));
        }

        if (run.At is { } pair)
        {
            return new JsonObject
            {
                ["together"] = new JsonArray(Answer(configuration, run, pair.Previous), Answer(configuration, run, pair.Step)),
                ["mode"] = pair.Mode,
            };
        }

        var step = Step(configuration, run, run.Current);

        return step.ContainsKey("gate")
            ? new JsonObject { ["gate"] = GateAnswer(run.Current, step) }
            : Answer(configuration, run, run.Current);
    }

    /// <summary>
    /// Records <paramref name="outcome"/> for <paramref name="stepId"/> and takes its edge: after
    /// Scope, into the lane that claims <paramref name="kind"/>; a hand-back that leads before
    /// the step spends its budget, and once spent the block's first outcome is taken instead; an
    /// edge that stays inside an open pair answers the pair again; every step its <c>when</c>
    /// skips and every gate whose condition does not match is passed over and recorded in
    /// <see cref="SequencerRun.Skipped"/>. Answers the steps this move passed over.
    /// </summary>
    /// <exception cref="SequencerRefusal">The step is not where the run stands, the outcome is
    /// not one the block reports or the gate holds, or no lane claims the kind.</exception>
    public static IReadOnlyList<SkippedStep> Complete(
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

        var skipped = new List<SkippedStep>();

        // Any block may end blocked: it stops the run on that stage and is never an edge. The
        // time is kept, as the failure the repository's failures in a row count; any later
        // outcome means the run moved on.
        if (outcome == SequencerSteps.Blocked)
        {
            run.BlockedAt = now;
            return skipped;
        }

        if (stepId == SequencerSteps.UpdateBase || stepId == SequencerSteps.Scope)
        {
            RequireCurrent(run, stepId);
            run.BlockedAt = null;
            run.Ended = stepId;
            CompleteSharedStart(run, configuration, stepId, outcome, kind, facts, now, skipped);
            return skipped;
        }

        var pair = run.At is { } open && open.Holds(stepId) ? open : null;
        if (pair is null) RequireCurrent(run, stepId);
        run.BlockedAt = null;

        var step = Step(configuration, run, stepId);
        string? target;

        if (step.ContainsKey("gate"))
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

            target = Edge(step, stepId, outcome);
        }
        else
        {
            var outcomes = FactoryChecker.OutcomesOf(step);
            if (!SequencerRunRules.AStepOutOfTurnIsRefused.Check((outcome, outcomes)))
            {
                throw new SequencerRefusal(
                    "sequencer.unknown_outcome",
                    $"'{outcome}' is not an outcome {Phase(step)} reports. It reports {string.Join(", ", outcomes)}.");
            }

            run.Passes[stepId] = run.Passes.GetValueOrDefault(stepId) + 1;
            run.PhaseOutcomes[BasePhase(Phase(step))] = outcome;
            target = Edge(step, stepId, outcome);
        }

        run.Ended = stepId;
        target = Spend(run, configuration, stepId, step, outcome, target);

        // While a pair is open, an edge into either of its steps answers the pair again; it
        // closes on an edge that leaves both.
        if (pair is not null && target is not null && pair.Holds(target)) return skipped;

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
        return kind == FactoryBlocks.Notification ? $"{kind} {gate["mode"]?.GetValue<string>()}" : kind;
    }

    /// <summary>
    /// The pairs of a lane: each phase step set <c>together</c> or <c>sliced</c>, with the one
    /// step before it that leads straight to it. A step entered from more than one, which the
    /// checker refuses, pairs with none.
    /// </summary>
    public static IReadOnlyList<SequencerPair> Pairs(JsonObject lane)
    {
        ArgumentNullException.ThrowIfNull(lane);

        var steps = lane["steps"] as JsonObject ?? [];
        var first = FactoryChecker.Text(lane["first"]) ?? string.Empty;
        var pairs = new List<SequencerPair>();

        foreach (var (id, node) in steps)
        {
            if (node is not JsonObject step || !FactoryChecker.IsPaired(step)) continue;

            var into = FactoryChecker.Before(steps, first, id)
                .Where(from => steps[from] is JsonObject before && FactoryChecker.TargetsOf(before).Contains(id))
                .ToList();

            if (into.Count == 1) pairs.Add(new SequencerPair(into[0], id, FactoryChecker.Text(step["withPrevious"])!));
        }

        return pairs;
    }

    /// <summary>Whether <paramref name="target"/> comes before <paramref name="from"/> in the
    /// lane: reached from <c>first</c> without passing <paramref name="from"/>. Scope is before
    /// every step.</summary>
    public static bool IsBefore(JsonObject lane, string from, string target)
    {
        ArgumentNullException.ThrowIfNull(lane);

        if (target == SequencerSteps.Scope) return true;

        var steps = lane["steps"] as JsonObject ?? [];
        return FactoryChecker.Before(steps, FactoryChecker.Text(lane["first"]) ?? string.Empty, from).Contains(target);
    }

    private static void CompleteSharedStart(
        SequencerRun run,
        JsonObject configuration,
        string stepId,
        string outcome,
        string? kind,
        GateFacts facts,
        DateTimeOffset now,
        List<SkippedStep> skipped)
    {
        if (stepId == SequencerSteps.UpdateBase)
        {
            RequireOutcome(FactoryBlocks.UpdateBase, outcome);
            run.PhaseOutcomes[FactoryBlocks.UpdateBase] = outcome;
            run.Current = SequencerSteps.Scope;
            return;
        }

        RequireOutcome(FactoryBlocks.Scope, outcome);
        run.PhaseOutcomes[FactoryBlocks.Scope] = outcome;

        if (outcome == "escalate")
        {
            // Scope escalated: the run ends here, with the reason, and no lane runs.
            run.Reason = "escalate";
            MoveTo(run, configuration, null, facts, now, skipped);
            return;
        }

        if (string.IsNullOrWhiteSpace(kind))
        {
            throw new SequencerRefusal(
                "sequencer.kind_unknown",
                "Scope's kind picks the lane: pass the kind Scope derived — a flow-code kind such as feature or defect, or a flow-spec folder.");
        }

        var lanes = configuration["lanes"] as JsonObject
            ?? throw new SequencerRefusal("sequencer.configuration", "The pinned configuration has no lanes.");

        var claimed = lanes
            .Where(lane => (run.Flow is null || FactoryChecker.Text(lane.Value?["flow"]) == run.Flow)
                && lane.Value?["kinds"] is JsonArray kinds
                && kinds.Any(claim => FactoryBlocks.SameKind(FactoryChecker.Text(claim), kind)))
            .Select(lane => lane.Key)
            .FirstOrDefault()
            ?? throw new SequencerRefusal(
                "sequencer.kind_unclaimed",
                run.Flow is null
                    ? $"No lane of the pinned configuration claims the kind '{kind}'."
                    : $"No {run.Flow} lane of the pinned configuration claims the kind '{kind}'.");

        run.Kind = kind;
        run.Lane = claimed;

        var first = Lane(configuration, claimed)["first"]?.GetValue<string>()
            ?? throw new SequencerRefusal("sequencer.configuration", $"The lane '{claimed}' names no first step.");

        MoveTo(run, configuration, first, facts, now, skipped);
    }

    /// <summary>
    /// The budget a step's outcome spends, and where the outcome leads once it is spent. Only a
    /// hand-back — the block's <b>Hands back</b> outcome, or the ready check's <c>missing</c> —
    /// that leads to a step before this one spends; once none is left the run goes on by the
    /// block's first outcome, its open items carried in the runner's brief. Any other outcome
    /// closes an unpaired step's unit of work; a paired step's budget counts for the whole run.
    /// </summary>
    private static string? Spend(SequencerRun run, JsonObject configuration, string stepId, JsonObject step, string outcome, string? target)
    {
        if (step["budget"] is not JsonValue value || !value.TryGetValue<int>(out var budget)) return target;

        var spends = FactoryChecker.HandsBack(step) ?? (step.ContainsKey("check") ? "missing" : null);

        if (outcome == spends && target is not null && IsBefore(Lane(configuration, run.Lane!), stepId, target))
        {
            if (!SequencerRunRules.ASpentBudgetTakesTheFirstOutcome.Check((run.Spent.GetValueOrDefault(stepId), budget)))
            {
                return Edge(step, stepId, FactoryChecker.OutcomesOf(step)[0]);
            }

            run.Spent[stepId] = run.Spent.GetValueOrDefault(stepId) + 1;
        }
        else if (outcome != spends && !FactoryChecker.IsPaired(step))
        {
            run.Spent.Remove(stepId);
        }

        return target;
    }

    /// <summary>Stands the run at <paramref name="stepId"/>, or past it: a step whose
    /// <c>when</c> skips the run's kind takes its <c>skipped</c> edge, a gate whose condition
    /// does not match takes its passing edge, both recorded; an <c>inform</c> that applies is
    /// sent and held at nothing; a step of a pair opens the pair, unless the other's <c>when</c>
    /// skips it.</summary>
    private static void MoveTo(SequencerRun run, JsonObject configuration, string? stepId, GateFacts facts, DateTimeOffset now, List<SkippedStep> skipped)
    {
        run.GateReachedAt = null;
        run.At = null;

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
                foreach (var phase in run.PhaseOutcomes.Keys.Where(key => key != FactoryBlocks.UpdateBase).ToList()) run.PhaseOutcomes.Remove(phase);
                return;
            }

            var step = Step(configuration, run, stepId);

            if (SkipsKind(step, run.Kind))
            {
                var passed = new SkippedStep(stepId, (JsonObject)step["when"]!.DeepClone(), null, null, $"Its when does not hold for the kind '{run.Kind}'.");
                run.Skipped.Add(passed);
                skipped.Add(passed);
                stepId = Edge(step, stepId, SkippedOutcome);
                continue;
            }

            if (Gate(step) is { } gate)
            {
                var kind = GateKind(gate);
                var condition = gate["appliesWhen"] as JsonObject;
                var (applies, _, reason) = GateConditions.Evaluate(condition, facts.TargetBranch, facts.DefaultBranch, facts.ChangedPaths);

                if (!applies)
                {
                    var passed = new SkippedStep(stepId, null, gate["kind"]?.GetValue<string>(), condition?.DeepClone(), reason!);
                    run.Skipped.Add(passed);
                    skipped.Add(passed);
                    stepId = Edge(step, stepId, PassingOutcome(kind));
                    continue;
                }

                if (kind == SequencerSteps.PersonalValidation && facts.Size is { } size && SequencerRunRules.OnlyASmallChangePassesValidation.Check((condition, facts)))
                {
                    var passed = new SkippedStep(stepId, null, kind, condition!.DeepClone(), $"A small change: {size.Paths.Count} files and {size.Lines} lines, all in paths a small change may touch.")
                    {
                        Small = new SmallChangeSize(size.Paths.Count, size.Lines, size.Head),
                    };
                    run.Skipped.Add(passed);
                    skipped.Add(passed);
                    stepId = Edge(step, stepId, PassingOutcome(kind));
                    continue;
                }

                if (kind == SequencerSteps.NotificationInform)
                {
                    run.Informed.Add(stepId);
                    run.Ended = stepId;
                    stepId = Edge(step, stepId, "sent");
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

            var lane = Lane(configuration, run.Lane!);
            if (Pairs(lane).FirstOrDefault(pair => pair.Holds(stepId)) is { } open
                && !SkipsKind(Step(configuration, run, open.Previous == stepId ? open.Step : open.Previous), run.Kind))
            {
                run.At = open;
            }

            return;
        }

        throw new SequencerRefusal("sequencer.configuration", "The pinned configuration's edges never reach a step that runs.");
    }

    /// <summary>The outcome a gate whose condition does not hold passes by: an inform's
    /// <c>sent</c>, an ask's <c>approve</c>, a fact gate's first outcome, and <c>approve</c> for
    /// any other.</summary>
    private static string PassingOutcome(string kind) =>
        kind == SequencerSteps.NotificationInform ? "sent"
        : FactoryBlocks.Gates.TryGetValue(kind, out var outcomes) && FactGates.Is(kind) ? outcomes[0]
        : SequencerSteps.Approve;

    private static bool SkipsKind(JsonObject step, string? kind) =>
        step["when"]?["kinds"] is JsonArray kinds && !kinds.Any(claim => FactoryBlocks.SameKind(FactoryChecker.Text(claim), kind));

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

    private static int? BudgetLeft(SequencerRun run, string stepId, JsonObject step) =>
        step["budget"] is JsonValue value && value.TryGetValue<int>(out var budget)
            ? Math.Max(0, budget - run.Spent.GetValueOrDefault(stepId))
            : null;

    private static JsonObject Fields(JsonObject step)
    {
        var fields = new JsonObject();
        foreach (var name in StepFields)
        {
            if (step.TryGetPropertyValue(name, out var value)) fields[name] = value?.DeepClone();
        }

        return fields;
    }

    private static JsonObject Answer(JsonObject configuration, SequencerRun run, string stepId)
    {
        var step = Step(configuration, run, stepId);
        var phase = step.ContainsKey("check") ? ReadyPhase : Phase(step);
        var fields = Fields(step);
        if (FactoryChecker.Continues(step))
        {
            // The runner never resolves a chain itself, so the step carries what its chain set.
            var (steps, first) = Graph(configuration, run);
            foreach (var (name, value) in FactoryChecker.SessionFieldsOf(steps, first, stepId)) fields[name] = value?.DeepClone();
        }

        return StepAnswer(stepId, phase, BudgetLeft(run, stepId, step), fields, Continued(configuration, run, stepId));
    }

    private static JsonObject StepAnswer(string stepId, string phase, int? budgetLeft, JsonObject fields, string? continues)
    {
        var answer = new JsonObject
        {
            ["step"] = stepId,
            ["phase"] = phase,
            ["budgetLeft"] = budgetLeft,
            ["fields"] = fields,
        };
        if (continues is not null) answer["continues"] = continues;
        return answer;
    }

    /// <summary>The step whose session <paramref name="stepId"/> runs in, or null when it runs in
    /// its own: a <c>continue</c> step continues the step before it only when that step is the one
    /// that just ended, so one reached by a hand-back or past a skip takes turns.</summary>
    private static string? Continued(JsonObject configuration, SequencerRun run, string stepId)
    {
        string? previous = null;
        if (stepId == SequencerSteps.Scope)
        {
            var scope = configuration["start"] is JsonArray { Count: > 1 } start ? start[1] as JsonObject : null;
            if (FactoryChecker.Text(scope?["withPrevious"]) == FactoryBlocks.Continue) previous = SequencerSteps.UpdateBase;
        }
        else if (stepId != SequencerSteps.UpdateBase && FactoryChecker.Continues(Step(configuration, run, stepId)))
        {
            var (steps, first) = Graph(configuration, run);
            previous = FactoryChecker.PreviousOf(steps, first, stepId);
        }

        return previous is not null && run.Ended == previous ? previous : null;
    }

    private static (JsonObject Steps, string First) Graph(JsonObject configuration, SequencerRun run)
    {
        var lane = Lane(configuration, run.Lane!);
        return (lane["steps"] as JsonObject ?? [], FactoryChecker.Text(lane["first"]) ?? string.Empty);
    }

    /// <summary>A gate as <c>next_step</c> answers it: its id and every key the configuration
    /// gave it; Personal Validation as its kind and the step's own <c>appliesWhen</c>.</summary>
    private static JsonObject GateAnswer(string stepId, JsonObject step)
    {
        var answer = new JsonObject { ["id"] = stepId };

        if (step["gate"] is JsonObject gate)
        {
            foreach (var (key, value) in gate) answer[key] = value?.DeepClone();
        }
        else
        {
            answer["kind"] = SequencerSteps.PersonalValidation;
            if (step["appliesWhen"] is { } appliesWhen) answer["appliesWhen"] = appliesWhen.DeepClone();
        }

        return answer;
    }

    private static void RequireCurrent(SequencerRun run, string stepId)
    {
        if (!SequencerRunRules.AStepOutOfTurnIsRefused.Check((stepId, [run.Current])))
        {
            throw new SequencerRefusal(
                "sequencer.wrong_step",
                $"The run stands at '{run.Current}', not '{stepId}': call next_step for the step to run.");
        }
    }

    private static void RequireOutcome(string phase, string outcome)
    {
        var outcomes = SequencerBlocks.Outcomes.GetValueOrDefault(phase) ?? [];
        if (!SequencerRunRules.AStepOutOfTurnIsRefused.Check((outcome, outcomes)))
        {
            throw new SequencerRefusal(
                "sequencer.unknown_outcome",
                $"'{outcome}' is not an outcome {phase} reports. It reports {string.Join(", ", outcomes)}.");
        }
    }
}

/// <summary>Delivery's blocks and the closed outcome set each reports (devbook's engine
/// contract, <b>Blocks</b>), read from the checker's own table so the two never drift.</summary>
public static class SequencerBlocks
{
    /// <summary>Every block's outcomes, by its phase id or <c>ready</c>.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Outcomes { get; } =
        FactoryBlocks.Blocks
            .Where(block => block.Key != FactoryBlocks.PersonalValidation)
            .ToDictionary(block => block.Key, block => block.Value.Outcomes, StringComparer.Ordinal);
}
