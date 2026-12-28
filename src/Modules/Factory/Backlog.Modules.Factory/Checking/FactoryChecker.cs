using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// The factory contract's checker: every refusal <c>factory-contract.md</c> lists, each by its
/// code and where it applies, run on every save. A configuration that breaks the schema is
/// refused <c>shape</c> alone, because the other rules read a well-formed graph; otherwise every
/// refusal found is reported. An <c>agent</c> or <c>skill</c> is checked for shape only: Backlog
/// cannot see a machine's plugins, and the runner resolves the name when the phase starts.
/// </summary>
/// <remarks>Rule: local ADR 0094 §22; held to the vectors under <c>tests/Fixtures/factory-conformance/</c>.</remarks>
public static class FactoryChecker
{
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 64 };

    /// <summary>Every refusal <paramref name="configuration"/>'s JSON text trips; empty when it
    /// passes. Text that is not JSON is refused <c>shape</c>.</summary>
    public static IReadOnlyList<FactoryRefusal> Check(string configuration)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(configuration, documentOptions: ParseOptions);
        }
        catch (JsonException)
        {
            return [new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)];
        }

        try
        {
            return Check(node);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException or InvalidOperationException)
        {
            // JSON the reader takes but the rules cannot read — a number past a double's range,
            // a key given twice — is not the schema's shape; the reference refuses it the same.
            return [new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)];
        }
    }

    /// <summary>Every refusal <paramref name="configuration"/> trips; empty when it passes.</summary>
    public static IReadOnlyList<FactoryRefusal> Check(JsonNode? configuration)
    {
        if (!FactoryConfigurationRules.BadShapeIsRefusedAlone.Check(configuration))
        {
            return [new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)];
        }

        var config = configuration!.AsObject();
        var found = new List<FactoryRefusal>();
        void Refuse(string code, string where)
        {
            var refusal = new FactoryRefusal(code, where);
            if (FactoryConfigurationRules.EveryRefusalIsReportedOnce.Check((found, refusal))) found.Add(refusal);
        }

        var start = config["start"]!.AsArray();
        if (start.Count != 2 || Text(start[0]) != "update-base" || StartId(start[1]) != "scope")
        {
            Refuse(FactoryRefusalCodes.SharedStart, "start");
        }

        var lanes = config["lanes"]!.AsObject();
        CheckClaims(lanes, Refuse);

        var hasNewNames = HasNewBlockNames(lanes);
        foreach (var (laneId, laneNode) in lanes)
        {
            CheckLane(laneId, laneNode!.AsObject(), hasNewNames, Refuse);
        }

        return found;
    }

    /// <summary>Whether a step of any lane names Structure or Reproduce, which leaves
    /// <c>phase-plan</c> no block in this file.</summary>
    /// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
    private static bool HasNewBlockNames(JsonObject lanes) =>
        lanes.SelectMany(lane => lane.Value!["steps"]!.AsObject())
            .Any(step => BlockOf(step.Value!.AsObject()) is FactoryBlocks.Structure or FactoryBlocks.Reproduce);

    private static void CheckClaims(JsonObject lanes, Action<string, string> refuse)
    {
        var claims = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, laneNode) in lanes)
        {
            var lane = laneNode!.AsObject();
            var flow = Text(lane["flow"]);

            // A lane naming the architecture kind by both its spellings claims it once.
            foreach (var kind in lane["kinds"]!.AsArray().Select(kind => DevbookPaths.AreaOf(Text(kind) ?? string.Empty)).Distinct(StringComparer.Ordinal))
            {
                var key = $"{flow}/{kind}";
                claims[key] = claims.GetValueOrDefault(key) + 1;
            }
        }

        foreach (var (flow, kinds) in FactoryBlocks.Kinds)
        {
            foreach (var kind in kinds)
            {
                var count = claims.GetValueOrDefault($"{flow}/{kind}");
                if (count == 0) refuse(FactoryRefusalCodes.KindUnclaimed, $"{flow}/{kind}");
                if (count > 1) refuse(FactoryRefusalCodes.KindClaimedTwice, $"{flow}/{kind}");
            }
        }
    }

    private static void CheckLane(string laneId, JsonObject lane, bool hasNewNames, Action<string, string> refuse)
    {
        var where = $"lanes.{laneId}";
        var flow = Text(lane["flow"])!;
        var steps = lane["steps"]!.AsObject();
        var first = Text(lane["first"])!;

        if (!steps.ContainsKey(first)) refuse(FactoryRefusalCodes.UnknownStep, $"{where}.first");

        foreach (var (stepId, stepNode) in steps)
        {
            CheckStep(flow, steps, $"{where}.steps.{stepId}", stepNode!.AsObject(), hasNewNames, refuse);
        }

        var present = steps.Select(pair => BlockOf(pair.Value!.AsObject())).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, block) in FactoryBlocks.Blocks)
        {
            if (block.Required
                && block.Flows.Contains(flow)
                && id != FactoryBlocks.UpdateBase
                && id != FactoryBlocks.Scope
                && !present.Contains(id))
            {
                refuse(FactoryRefusalCodes.MissingRequiredBlock, where);
            }
        }

        foreach (var id in Reachable(steps, first, step => BlockOf(step) == FactoryBlocks.PersonalValidation))
        {
            var block = BlockOf(steps[id]!.AsObject());
            if (block == FactoryBlocks.CreatePr) refuse(FactoryRefusalCodes.PersonalValidationBypassed, $"{where}.steps.{id}");
            if (block == FactoryBlocks.PrChecks) refuse(FactoryRefusalCodes.PrChecksBeforeValidation, $"{where}.steps.{id}");
        }

        CheckChains(first, steps, where, refuse);
        CheckPairs(first, steps, where, refuse);

        if (HasUnboundedCycle(steps)) refuse(FactoryRefusalCodes.UnboundedCycle, where);
    }

    /// <summary>
    /// The chain rules: a step set <c>continue</c> runs in the session of the one phase step
    /// before it that leads to it, so it names no other agent, model or effort than its chain,
    /// and that step is in no overlapping pair, whose two sessions leave none to continue.
    /// </summary>
    private static void CheckChains(string first, JsonObject steps, string where, Action<string, string> refuse)
    {
        var overlapped = steps
            .Where(pair => IsPaired(pair.Value as JsonObject))
            .Select(pair => PreviousOf(steps, first, pair.Key))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (id, stepNode) in steps)
        {
            var step = stepNode!.AsObject();
            if (!Continues(step)) continue;

            var at = $"{where}.steps.{id}";
            if (first == id
                || PreviousOf(steps, first, id) is not { } previous
                || IsPaired(steps[previous] as JsonObject)
                || overlapped.Contains(previous))
            {
                refuse(FactoryRefusalCodes.PairBroken, at);
                continue;
            }

            var chain = SessionFieldsOf(steps, first, previous);
            if (FactoryBlocks.SessionFields.Any(field => step.ContainsKey(field)
                && !(chain.TryGetPropertyValue(field, out var held) && JsonNode.DeepEquals(step[field], held))))
            {
                refuse(FactoryRefusalCodes.ContinueDiverges, at);
            }
        }
    }

    /// <summary>
    /// The pairing rules: a step set <c>together</c> or <c>sliced</c> pairs with the one phase
    /// step before it that edges into it — before meaning reached from <c>first</c> without
    /// passing the paired step, so a hand-back into it never counts. Only Implement builds in
    /// slices, and a hand-back that leads before the paired step spends its budget.
    /// </summary>
    private static void CheckPairs(string first, JsonObject steps, string where, Action<string, string> refuse)
    {
        foreach (var (id, stepNode) in steps)
        {
            var step = stepNode!.AsObject();
            if (!IsPaired(step)) continue;

            var at = $"{where}.steps.{id}";
            var before = Before(steps, first, id);
            var into = before.Where(from => TargetsOf(steps[from]!.AsObject()).Contains(id)).ToList();
            var previous = into.Count == 1 ? steps[into[0]] as JsonObject : null;
            var sliced = Text(step["withPrevious"]) == "sliced";

            var broken = first == id
                || previous is null
                || !previous.ContainsKey("phase")
                || IsPaired(previous)
                || Continues(previous)
                || (sliced && OutcomesOf(step).Contains("next-slice") && Edge(step, "next-slice") != into[0]);

            if (broken) refuse(FactoryRefusalCodes.PairBroken, at);
            else if (sliced && BlockOf(previous!) != FactoryBlocks.Implement) refuse(FactoryRefusalCodes.SlicedWithoutSlices, at);

            if (HandsBack(step) is { } handsBack
                && Edge(step, handsBack) is { } target
                && before.Contains(target)
                && !step.ContainsKey("budget"))
            {
                refuse(FactoryRefusalCodes.HandBackUnbudgeted, at);
            }
        }
    }

    private static void CheckStep(string flow, JsonObject steps, string where, JsonObject step, bool hasNewNames, Action<string, string> refuse)
    {
        var block = BlockOf(step);
        var keys = step.Select(pair => pair.Key).ToList();

        if (step.ContainsKey("phase"))
        {
            if (block is FactoryBlocks.UpdateBase or FactoryBlocks.Scope)
            {
                refuse(FactoryRefusalCodes.SharedStart, where);
            }
            else if (!FactoryBlocks.Blocks.TryGetValue(block, out var known)
                || !known.Flows.Contains(flow)
                || block == FactoryBlocks.Ready
                || (block == FactoryBlocks.Plan && hasNewNames))
            {
                refuse(FactoryRefusalCodes.UnknownBlock, where);
            }

            var allowed = new List<string> { "phase", "next", "budget", "when", "withPrevious" };
            allowed.AddRange(FactoryBlocks.WhoAndHow);
            if (block == FactoryBlocks.Verify) allowed.Add("app");
            if (block == FactoryBlocks.ReportBack) allowed.Add("targets");

            CheckKeys(keys, allowed, where, refuse);
        }
        else if (step.ContainsKey("check"))
        {
            CheckKeys(keys, ["check", "next", "budget"], where, refuse);
        }
        else if (block == FactoryBlocks.PersonalValidation)
        {
            if (keys.Any(key => key is not ("gate" or "next" or "appliesWhen")))
            {
                refuse(FactoryRefusalCodes.PersonalValidationField, where);
            }

            CheckCondition(step["appliesWhen"], onValidation: true, where, refuse);
        }
        else
        {
            var gate = step["gate"]!.AsObject();
            string[] allowed = ["gate", "next", "budget"];
            if (keys.Any(key => !FactoryConfigurationRules.AKeyOutsideAStepsFieldsIsRefused.Check((key, allowed)))
                || gate.Any(pair => !FactoryConfigurationRules.AKeyOutsideAStepsFieldsIsRefused.Check((pair.Key, FactoryBlocks.GateKeys))))
            {
                refuse(FactoryRefusalCodes.UnknownField, where);
            }

            if (FactoryBlocks.FactGates.Contains(block) && string.IsNullOrEmpty(Text(gate["timeout"])))
            {
                refuse(FactoryRefusalCodes.FactGateTimeout, where);
            }

            CheckCondition(gate["appliesWhen"], onValidation: false, where, refuse);
        }

        foreach (var target in TargetsOf(step))
        {
            if (target is not null && target != "scope" && !steps.ContainsKey(target))
            {
                refuse(FactoryRefusalCodes.UnknownStep, where);
            }
        }

        if (step["next"] is JsonObject next)
        {
            var outcomes = OutcomesOf(step);
            if (next.Any(pair => !outcomes.Contains(pair.Key))) refuse(FactoryRefusalCodes.UnknownOutcome, where);
            if (outcomes.Any(outcome => !next.ContainsKey(outcome))) refuse(FactoryRefusalCodes.MissingEdge, where);
        }
    }

    private static void CheckKeys(IEnumerable<string> keys, IReadOnlyCollection<string> allowed, string where, Action<string, string> refuse)
    {
        foreach (var key in keys)
        {
            if (FactoryBlocks.PromptKeys.Contains(key)) refuse(FactoryRefusalCodes.PromptText, where);
            else if (!FactoryConfigurationRules.AKeyOutsideAStepsFieldsIsRefused.Check((key, allowed))) refuse(FactoryRefusalCodes.UnknownField, where);
        }
    }

    private static void CheckCondition(JsonNode? condition, bool onValidation, string where, Action<string, string> refuse)
    {
        if (condition is not JsonObject when) return;

        if (when.Any(pair => pair.Key is not ("target" or "paths") && !(onValidation && pair.Key == SmallChange.Key)))
        {
            refuse(FactoryRefusalCodes.UnknownCondition, where);
        }
        else if (onValidation && (when.ContainsKey("paths") || Text(when["target"]) != "default-branch"))
        {
            refuse(FactoryRefusalCodes.PersonalValidationCondition, where);
        }
        else if (when.ContainsKey(SmallChange.Key) && !SmallChange.IsWellFormed(when[SmallChange.Key]))
        {
            refuse(FactoryRefusalCodes.Shape, where);
        }
    }

    /// <summary>The block a step names: a phase id without its qualifier, the ready check, or
    /// a gate kind.</summary>
    internal static string BlockOf(JsonObject step)
    {
        if (Text(step["phase"]) is { } phase) return phase.Split(':')[0];
        if (step.ContainsKey("check")) return FactoryBlocks.Ready;

        return step["gate"] is JsonObject gate ? Text(gate["kind"]) ?? string.Empty : FactoryBlocks.PersonalValidation;
    }

    /// <summary>The outcomes a step's block reports — a notification's by its mode — with
    /// <c>skipped</c> on a step that carries <c>when</c>.</summary>
    internal static IReadOnlyList<string> OutcomesOf(JsonObject step)
    {
        var block = BlockOf(step);
        if (block == FactoryBlocks.Notification)
        {
            return FactoryBlocks.Gates.GetValueOrDefault($"notification {Text(step["gate"]!["mode"])}") ?? [];
        }

        var outcomes = FactoryBlocks.Blocks.TryGetValue(block, out var known)
            ? known.Outcomes
            : FactoryBlocks.Gates.GetValueOrDefault(block) ?? [];

        return step.ContainsKey("when") ? [.. outcomes, "skipped"] : outcomes;
    }

    /// <summary>Where a step's edges lead: one target, or one per outcome; null ends the run.</summary>
    internal static IEnumerable<string?> TargetsOf(JsonObject step) =>
        step["next"] is JsonObject edges
            ? edges.Select(pair => Text(pair.Value))
            : [Text(step["next"])];

    /// <summary>Every step reachable from <paramref name="from"/> without passing through one
    /// <paramref name="stop"/> holds for.</summary>
    internal static HashSet<string> Reachable(JsonObject steps, string from, Func<JsonObject, bool> stop)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([from]);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (seen.Contains(id) || steps[id] is not JsonObject step) continue;

            seen.Add(id);
            if (stop(step)) continue;

            foreach (var target in TargetsOf(step))
            {
                if (!string.IsNullOrEmpty(target)) queue.Enqueue(target);
            }
        }

        return seen;
    }

    /// <summary>The steps before <paramref name="stepId"/>: reached from <paramref name="first"/>
    /// without passing it. An edge into it from a later step never makes that step before it.</summary>
    internal static HashSet<string> Before(JsonObject steps, string first, string stepId)
    {
        var stop = steps[stepId];
        var before = Reachable(steps, first, step => ReferenceEquals(step, stop));
        before.Remove(stepId);
        return before;
    }

    /// <summary>Whether a step sets <c>withPrevious</c> to <c>together</c> or <c>sliced</c>.</summary>
    internal static bool IsPaired(JsonObject? step) =>
        step is not null && step.ContainsKey("phase") && Text(step["withPrevious"]) is { } mode && FactoryBlocks.PairModes.Contains(mode);

    /// <summary>Whether a step sets <c>withPrevious</c> to <c>continue</c>.</summary>
    internal static bool Continues(JsonObject? step) =>
        step is not null && step.ContainsKey("phase") && Text(step["withPrevious"]) == FactoryBlocks.Continue;

    /// <summary>The step id of a <c>start</c> entry: the string itself, or the <c>step</c> of
    /// <c>{ step, withPrevious }</c>.</summary>
    internal static string? StartId(JsonNode? entry) => Text(entry is JsonObject start ? start["step"] : entry);

    /// <summary>The one phase step before <paramref name="stepId"/> that leads straight to it, or
    /// null. An edge from a gate, the ready check or a later step never counts.</summary>
    internal static string? PreviousOf(JsonObject steps, string first, string stepId)
    {
        var into = Before(steps, first, stepId)
            .Where(from => steps[from] is JsonObject step && step.ContainsKey("phase") && TargetsOf(step).Contains(stepId))
            .ToList();

        return into.Count == 1 ? into[0] : null;
    }

    /// <summary>The agent, model and effort <paramref name="stepId"/> runs on: its own, and for a
    /// <c>continue</c> step what its chain set before it.</summary>
    internal static JsonObject SessionFieldsOf(JsonObject steps, string first, string stepId)
    {
        var fields = new JsonObject();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var id = stepId; id is not null && seen.Add(id); id = PreviousOf(steps, first, id))
        {
            var step = steps[id]!.AsObject();
            foreach (var field in FactoryBlocks.SessionFields)
            {
                if (!fields.ContainsKey(field) && step.TryGetPropertyValue(field, out var value)) fields[field] = value?.DeepClone();
            }

            if (!Continues(step)) break;
        }

        return fields;
    }

    /// <summary>The outcome that hands back if the step's block is paired, or null.</summary>
    internal static string? HandsBack(JsonObject step) =>
        FactoryBlocks.Blocks.TryGetValue(BlockOf(step), out var block) ? block.HandsBack : null;

    /// <summary>The edge <paramref name="outcome"/> takes: a string <c>next</c>'s one target, an
    /// object's key for it, or null — the end, or an outcome the object has no edge for.</summary>
    internal static string? Edge(JsonObject step, string outcome) =>
        step["next"] is JsonObject edges ? Text(edges[outcome]) : Text(step["next"]);

    /// <summary>Whether the steps left once every budgeted step is removed still hold a cycle.</summary>
    private static bool HasUnboundedCycle(JsonObject steps)
    {
        var ids = steps.Where(pair => !pair.Value!.AsObject().ContainsKey("budget")).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        var state = new Dictionary<string, bool>(StringComparer.Ordinal); // false: open, true: closed

        bool Visit(string id)
        {
            state[id] = false;
            foreach (var target in TargetsOf(steps[id]!.AsObject()))
            {
                if (target is null || !ids.Contains(target)) continue;
                if (state.TryGetValue(target, out var closed))
                {
                    if (!closed) return true;
                }
                else if (Visit(target))
                {
                    return true;
                }
            }

            state[id] = true;
            return false;
        }

        return ids.Any(id => !state.ContainsKey(id) && Visit(id));
    }

    internal static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
