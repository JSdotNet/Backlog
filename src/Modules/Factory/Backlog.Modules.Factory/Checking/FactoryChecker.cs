using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;

namespace Backlog.Modules.Factory.Checking;

/// <summary>
/// The factory contract's checker (local ADR 0079 §1): every refusal
/// <c>factory-contract.md</c> lists, each by its code and where it applies, run on every save.
/// <para>
/// A configuration that breaks the schema is refused <c>shape</c> alone, because the other
/// rules read a well-formed graph. Otherwise every rule runs and every refusal found is
/// reported. The rules follow devbook's reference checker
/// (<c>plugins/delivery-backlog/dev/conformance.test.mjs</c>) rule for rule; the conformance
/// vectors under <c>tests/Fixtures/factory-conformance/</c> are what this class is held to.
/// </para>
/// <para>
/// An <c>agent</c> or <c>skill</c> is checked for shape only: Backlog cannot see which plugins a
/// machine has, and the runner resolves the name when the phase starts.
/// </para>
/// </summary>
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
        if (!FactoryShape.IsValid(configuration))
        {
            return [new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)];
        }

        var config = configuration!.AsObject();
        var found = new List<FactoryRefusal>();
        void Refuse(string code, string where)
        {
            var refusal = new FactoryRefusal(code, where);
            if (!found.Contains(refusal)) found.Add(refusal);
        }

        var start = config["start"]!.AsArray();
        if (start.Count != 2 || Text(start[0]) != "update-base" || Text(start[1]) != "scope")
        {
            Refuse(FactoryRefusalCodes.SharedStart, "start");
        }

        var lanes = config["lanes"]!.AsObject();
        CheckClaims(lanes, Refuse);

        foreach (var (laneId, laneNode) in lanes)
        {
            CheckLane(laneId, laneNode!.AsObject(), Refuse);
        }

        return found;
    }

    private static void CheckClaims(JsonObject lanes, Action<string, string> refuse)
    {
        var claims = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, laneNode) in lanes)
        {
            var lane = laneNode!.AsObject();
            var flow = Text(lane["flow"]);
            foreach (var kind in lane["kinds"]!.AsArray())
            {
                var key = $"{flow}/{Text(kind)}";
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

    private static void CheckLane(string laneId, JsonObject lane, Action<string, string> refuse)
    {
        var where = $"lanes.{laneId}";
        var flow = Text(lane["flow"])!;
        var steps = lane["steps"]!.AsObject();
        var first = Text(lane["first"])!;

        if (!steps.ContainsKey(first)) refuse(FactoryRefusalCodes.UnknownStep, $"{where}.first");

        foreach (var (stepId, stepNode) in steps)
        {
            CheckStep(flow, steps, $"{where}.steps.{stepId}", stepNode!.AsObject(), refuse);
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

        foreach (var (id, stepNode) in steps)
        {
            var step = stepNode!.AsObject();
            if (Text(step["withReview"]) != "together") continue;

            var builtTo = step["next"] is JsonObject edges ? Text(edges["built"]) : Text(step["next"]);
            var review = builtTo is not null && steps[builtTo] is JsonObject r ? r : null;

            string? Back(string outcome) =>
                review?["next"] is JsonObject back ? Text(back[outcome]) : Text(review?["next"]);

            if (review is null
                || BlockOf(review) != FactoryBlocks.Review
                || Back("blockers") != id
                || Back("next-slice") != id)
            {
                refuse(FactoryRefusalCodes.GateInsideTogether, $"{where}.steps.{id}");
            }
        }

        if (HasUnboundedCycle(steps)) refuse(FactoryRefusalCodes.UnboundedCycle, where);
    }

    private static void CheckStep(string flow, JsonObject steps, string where, JsonObject step, Action<string, string> refuse)
    {
        var block = BlockOf(step);
        var keys = step.Select(pair => pair.Key).ToList();

        if (step.ContainsKey("phase"))
        {
            if (block is FactoryBlocks.UpdateBase or FactoryBlocks.Scope)
            {
                refuse(FactoryRefusalCodes.SharedStart, where);
            }
            else if (!FactoryBlocks.Blocks.TryGetValue(block, out var known) || !known.Flows.Contains(flow) || block == FactoryBlocks.Ready)
            {
                refuse(FactoryRefusalCodes.UnknownBlock, where);
            }

            var allowed = new List<string> { "phase", "next", "budget", "when" };
            allowed.AddRange(FactoryBlocks.WhoAndHow);
            if (block == FactoryBlocks.Implement) allowed.Add("withReview");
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
            if (keys.Any(key => key is not ("gate" or "next" or "budget"))
                || gate.Any(pair => !FactoryBlocks.GateKeys.Contains(pair.Key)))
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
            else if (!allowed.Contains(key)) refuse(FactoryRefusalCodes.UnknownField, where);
        }
    }

    private static void CheckCondition(JsonNode? condition, bool onValidation, string where, Action<string, string> refuse)
    {
        if (condition is not JsonObject when) return;

        if (when.Any(pair => pair.Key is not ("target" or "paths")))
        {
            refuse(FactoryRefusalCodes.UnknownCondition, where);
        }
        else if (onValidation && !(when.Count == 1 && Text(when["target"]) == "default-branch"))
        {
            refuse(FactoryRefusalCodes.PersonalValidationCondition, where);
        }
    }

    /// <summary>The block a step names: a phase id without its qualifier, the ready check, or
    /// a gate kind.</summary>
    private static string BlockOf(JsonObject step)
    {
        if (Text(step["phase"]) is { } phase) return phase.Split(':')[0];
        if (step.ContainsKey("check")) return FactoryBlocks.Ready;

        return step["gate"] is JsonObject gate ? Text(gate["kind"]) ?? string.Empty : FactoryBlocks.PersonalValidation;
    }

    private static IReadOnlyList<string> OutcomesOf(JsonObject step)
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
    private static IEnumerable<string?> TargetsOf(JsonObject step) =>
        step["next"] is JsonObject edges
            ? edges.Select(pair => Text(pair.Value))
            : [Text(step["next"])];

    /// <summary>Every step reachable from <paramref name="from"/> without passing through one
    /// <paramref name="stop"/> holds for.</summary>
    private static HashSet<string> Reachable(JsonObject steps, string from, Func<JsonObject, bool> stop)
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

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
}
