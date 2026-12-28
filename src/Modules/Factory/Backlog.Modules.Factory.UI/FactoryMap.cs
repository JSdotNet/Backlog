using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Factory.UI;

/// <summary>What a step of a lane is: a delivery phase, the ready check, Personal Validation,
/// or a gate the person added.</summary>
public enum FactoryStepKind
{
    Phase,
    Check,
    PersonalValidation,
    Gate,
}

/// <summary>What runs a phase step: an agent, under the step's <c>agent</c> key, or a skill,
/// under its <c>skill</c> key.</summary>
public enum FactoryRunnerKind
{
    Agent,
    Skill,
}

/// <summary>Who answers a gate, as the map colours it: the person, Backlog watching a fact,
/// or Backlog telling the person and carrying on.</summary>
public enum FactoryGateTone
{
    None,
    You,
    Fact,
    Inform,
}

/// <summary>
/// One step of a lane, read off the configuration: its id, what it is, its who-and-how, its
/// limit, the condition it applies under, and the step its loop goes back to.
/// </summary>
public sealed record FactoryStep(
    string Id,
    string Name,
    FactoryStepKind Kind,
    string? Phase,
    string? GateKind,
    string? GateMode,
    string? Agent,
    string? Model,
    string? Effort,
    int? Budget,
    string? Timeout,
    string? WithPrevious,
    string? AppliesTarget,
    IReadOnlyList<string> AppliesPaths,
    string? BackTo,
    IReadOnlyList<string> WhenKinds,
    string? Forward)
{
    /// <summary>Whether <see cref="Agent"/> names an agent or a skill, as the step's key says;
    /// a step that names neither reads as an agent, with <see cref="Agent"/> null.</summary>
    public FactoryRunnerKind Runner { get; init; }

    /// <summary>The skill the step names, beside or without an agent, or null.</summary>
    public string? Skill { get; init; }

    /// <summary>Whether the step sets <c>agent</c> to null, which runs it in the run's own
    /// session; a step that leaves <c>agent</c> out does not.</summary>
    public bool AgentIsNull { get; init; }

    /// <summary>The gate the step holds, as the gate catalogue names it: a notification by its
    /// mode, any other gate by its kind; null for a step that is no added gate.</summary>
    public string? GateId => Kind != FactoryStepKind.Gate ? null
        : GateKind == "notification" ? (GateMode == "inform" ? FactoryGates.Inform : FactoryGates.Ask)
        : GateKind;

    /// <summary>Who answers the gate, as the map colours it.</summary>
    public FactoryGateTone Tone => Kind == FactoryStepKind.PersonalValidation ? FactoryGateTone.You
        : FactoryGates.Find(GateId)?.Tone ?? FactoryGateTone.None;

    /// <summary>Whether the step takes an agent, a model and an effort: a phase.</summary>
    public bool TakesWho => Kind == FactoryStepKind.Phase;

    /// <summary>Whether the step takes a limit of rounds: one that goes back.</summary>
    public bool TakesBudget => BackTo is not null || Budget is not null;

    /// <summary>Whether the step takes a longest wait: a fact gate.</summary>
    public bool TakesTimeout => Tone == FactoryGateTone.Fact && Kind == FactoryStepKind.Gate;

    /// <summary>Whether the step takes a condition: a gate, Personal Validation included.</summary>
    public bool TakesCondition => Kind is FactoryStepKind.Gate or FactoryStepKind.PersonalValidation;

    /// <summary>Whether the step can leave the lane: an added gate, or a block delivery marks
    /// optional.</summary>
    public bool Removable => Kind == FactoryStepKind.Gate || (Phase is not null && FactoryMap.OptionalPhases.Contains(FactoryMap.BlockOf(Phase)));
}

/// <summary>One lane: its id, name, flow, the kinds it takes, and its steps in the order a run
/// meets them.</summary>
public sealed record FactoryLane(
    string Id,
    string Name,
    string Flow,
    IReadOnlyList<string> Kinds,
    IReadOnlyList<FactoryStep> Steps)
{
    /// <summary>The label on the branch from Which lane? into this lane.</summary>
    public string RouteLabel => Flow == FactoryMap.FlowSpec ? FactoryMap.FlowSpec
        : Kinds.Count == 0 ? "no kind"
        : Kinds.Count < 3 ? string.Join(", ", Kinds)
        : "other kinds";

    /// <summary>Whether the lane takes a kind, the architecture kind by either folder name.</summary>
    public bool Takes(string kind) => Kinds.Any(held => DevbookPaths.SameArea(held, kind));

    public FactoryStep? Step(string id) => Steps.FirstOrDefault(step => step.Id == id);

    /// <summary>Whether the step at <paramref name="index"/> and the one after it run as a
    /// pair — the later one set <c>together</c> or <c>sliced</c> with it — drawn in one box.</summary>
    public bool PairsAt(int index) =>
        index + 1 < Steps.Count
        && Steps[index].Kind == FactoryStepKind.Phase
        && Steps[index + 1].Kind == FactoryStepKind.Phase
        && Steps[index + 1].WithPrevious is FactoryMap.Together or FactoryMap.Sliced;
}

/// <summary>One gate the plus between two steps adds.</summary>
public sealed record FactoryGateKind(string Id, string Name, string What, FactoryGateTone Tone, string? DefaultTimeout);

/// <summary>The gates a lane can hold (devbook's factory contract), in the order the Add a gate
/// panel lists them.</summary>
public static class FactoryGates
{
    public const string Approval = "approval";
    public const string Inform = "notification-inform";
    public const string Ask = "notification-ask";
    public const string PrChecks = "pr-checks";

    public static IReadOnlyList<FactoryGateKind> All { get; } =
    [
        new(Approval, "Approval", "You answer, in chat or from the notification.", FactoryGateTone.You, null),
        new(Inform, "Notification, inform", "Tells you. The run carries on.", FactoryGateTone.Inform, null),
        new(Ask, "Notification, ask", "The run waits for your reply.", FactoryGateTone.You, null),
        new("dependencies", "Dependencies done", "Every entry this one depends on is done.", FactoryGateTone.Fact, "P3D"),
        new("no-impediment", "No open impediment", "Nothing is raised on the entry.", FactoryGateTone.Fact, "P2D"),
        new(PrChecks, "Pull request checks green", "From Personal Validation on, once the draft is open.", FactoryGateTone.Fact, "PT2H"),
        new("in-iteration", "In this iteration", "The entry is due in the current iteration.", FactoryGateTone.Fact, "P7D"),
    ];

    public static FactoryGateKind? Find(string? id) => All.FirstOrDefault(gate => gate.Id == id);
}

/// <summary>
/// A repository's factory configuration as the Factory map reads and edits it (local ADR 0094 §23):
/// the shared start and the lanes, each lane's steps in forward-edge order, and every edit as the
/// next configuration's JSON text. It never decides validity — the checker behind
/// <c>IFactoryConfigurations</c> does — but keeps each edit inside the contract's shape where it
/// can, and says what it can see is missing, such as a lane that takes no kind yet.
/// </summary>
public sealed partial class FactoryMap
{
    public const string FlowCode = "flow-code";
    public const string FlowSpec = "flow-spec";

    /// <summary>The optional blocks a code lane may run before Implement.</summary>
    /// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
    internal const string Plan = "phase-plan";

    /// <inheritdoc cref="Plan"/>
    internal const string Structure = "phase-structure";

    /// <inheritdoc cref="Plan"/>
    internal const string Reproduce = "phase-reproduce";

    /// <summary>The <c>withPrevious</c> modes: one after the other (the default), both at once,
    /// the step reading each slice the previous one finishes, or one after the other in the
    /// previous step's session.</summary>
    public const string InTurns = "in-turns";

    /// <inheritdoc cref="InTurns"/>
    public const string Together = "together";

    /// <inheritdoc cref="InTurns"/>
    public const string Sliced = "sliced";

    /// <inheritdoc cref="InTurns"/>
    public const string Continue = "continue";

    /// <summary>The kinds each flow's Scope derives; every one belongs to exactly one lane.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> KindsOf { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [FlowCode] = ["feature", "create", "refactor", "defect", "config", "dependency", "project"],
        [FlowSpec] = [.. DevbookPaths.FolderNames],
    };

    /// <summary>The kinds of a flow as this configuration spells them: the architecture kind
    /// under the folder name a lane holds, one entry however many names it goes by.</summary>
    public IReadOnlyList<string> KindsFor(string flow) =>
        KindsOf.TryGetValue(flow, out var kinds)
            ? [.. kinds.Select(kind => Lanes
                .Where(lane => lane.Flow == flow)
                .SelectMany(lane => lane.Kinds)
                .FirstOrDefault(held => DevbookPaths.SameArea(held, kind)) ?? kind)]
            : [];

    /// <summary>The blocks delivery marks optional: a lane may leave them out.</summary>
    public static IReadOnlySet<string> OptionalPhases { get; } = new HashSet<string>(StringComparer.Ordinal) { Plan, Structure, Reproduce, "phase-verify", "phase-spec-check" };

    /// <summary>The efforts a phase may run at.</summary>
    public static IReadOnlyList<string> Efforts { get; } = ["low", "medium", "high", "xhigh", "max", "inherit"];

    /// <summary>The model aliases a phase may name, as delivery's engine contract lists them.
    /// A full model id is allowed too; the field suggests these and takes any text.</summary>
    public static IReadOnlyList<string> Models { get; } = ["opus", "sonnet", "haiku", "fable", "inherit"];

    /// <summary>
    /// The delivery agents the field suggests before any is configured. No catalogue of the
    /// agents installed on the machine reaches the Factory tab, so this is the set delivery's
    /// phase map binds; anything else is typed, and once configured it is suggested too.
    /// </summary>
    public static IReadOnlyList<string> Agents { get; } =
    [
        "architecture:architect",
        "csharp-coding:coding",
        "qa:qa",
        "domain-design:domain-architect",
        "ux-design:ux-designer",
        "documentation:documentation",
    ];

    /// <summary>The value of an <c>appliesWhen.target</c> that means the default branch.</summary>
    public const string DefaultBranch = "default-branch";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly JsonObject _root;

    private FactoryMap(JsonObject root, IReadOnlyList<string> start, IReadOnlyList<FactoryLane> lanes)
    {
        _root = root;
        Start = start;
        Lanes = lanes;
    }

    /// <summary>The shared start every lane follows: update-base, then scope.</summary>
    public IReadOnlyList<string> Start { get; }

    /// <summary>Whether Scope runs in Update Base's session.</summary>
    public bool ScopeContinues => _root["start"] is JsonArray { Count: > 1 } start
        && start[1] is JsonObject scope
        && scope["withPrevious"] is JsonValue value && value.TryGetValue<string>(out var mode) && mode == Continue;

    /// <summary>The lanes, in the configuration's order.</summary>
    public IReadOnlyList<FactoryLane> Lanes { get; }

    public FactoryLane? Lane(string id) => Lanes.FirstOrDefault(lane => lane.Id == id);

    /// <summary>What the agent field suggests: <see cref="Agents"/>, then every other agent
    /// the lanes already name, in lane and step order, each once.</summary>
    public IReadOnlyList<string> AgentSuggestions => Suggest(Agents, step => step.Agent);

    /// <summary>What the model field suggests: <see cref="Models"/>, then every other model
    /// the lanes already name — a full model id, say — in lane and step order, each once.</summary>
    public IReadOnlyList<string> ModelSuggestions => Suggest(Models, step => step.Model);

    private List<string> Suggest(IReadOnlyList<string> known, Func<FactoryStep, string?> value)
    {
        // Case-blind, so a hand-typed "Opus" does not sit beside the alias as a second choice.
        var seen = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        var suggestions = new List<string>(known);
        foreach (var named in Lanes.SelectMany(lane => lane.Steps).Select(value))
        {
            if (string.IsNullOrWhiteSpace(named)) continue;
            var trimmed = named.Trim();
            if (seen.Add(trimmed)) suggestions.Add(trimmed);
        }

        return suggestions;
    }

    /// <summary>Reads a configuration; null when the text is not a JSON object holding lanes.</summary>
    public static FactoryMap? TryParse(string? configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration)) return null;

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(configuration) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }

        if (root?["lanes"] is not JsonObject lanes) return null;

        var start = root["start"] is JsonArray startArray
            ? startArray.Select(node => (node is JsonObject entry ? entry["step"] : node) is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty).ToList()
            : [];

        var read = new List<FactoryLane>();
        foreach (var (id, node) in lanes)
        {
            if (node is JsonObject lane) read.Add(ReadLane(id, lane));
        }

        return new FactoryMap(root, start, read);
    }

    /// <summary>The configuration as indented JSON text.</summary>
    public string ToJson() => _root.ToJsonString(Indented);

    /// <summary>What the map can see is missing, in words, before the checker's refusals: a
    /// lane that takes no kind yet or has no name, both of which the checker can only call
    /// <c>shape</c>.</summary>
    public IReadOnlyList<string> Gaps()
    {
        var gaps = new List<string>();
        foreach (var lane in Lanes)
        {
            if (lane.Name.Trim().Length == 0) gaps.Add($"Lane {lane.Id} has no name.");
            if (lane.Kinds.Count == 0) gaps.Add($"{LaneLabel(lane)} takes no kind yet. Open the lane and tick one.");
        }

        return gaps;
    }

    /// <summary>The name a lane goes by in a sentence: "Feature lane".</summary>
    public static string LaneLabel(FactoryLane lane)
    {
        var name = lane.Name.Trim().Length == 0 ? lane.Id : lane.Name.Trim();
        return name.EndsWith("lane", StringComparison.OrdinalIgnoreCase) ? name : name + " lane";
    }

    // ------------------------------------------------------------------ edits

    /// <summary>Sets a phase's agent, model or effort; an empty value removes the key, so the
    /// step uses what the phase map sets, else delivery's default. The agent goes under the key
    /// the step's runner already uses, so a skill step stays a skill step
    /// (<see cref="FactoryStep.Runner"/>).</summary>
    public string SetStepValue(string laneId, string stepId, string field, string? value)
    {
        if (field is not ("agent" or "model" or "effort")) throw new ArgumentOutOfRangeException(nameof(field), field, "Only agent, model and effort are a step's values.");

        return Edit(root =>
        {
            var step = StepNode(root, laneId, stepId);
            var key = field == "agent" && RunnerOf(step) == FactoryRunnerKind.Skill ? "skill" : field;
            if (string.IsNullOrWhiteSpace(value)) step.Remove(key);
            else step[key] = value.Trim();
        });
    }

    /// <summary>Sets the rounds a step may go back; null removes the limit.</summary>
    public string SetBudget(string laneId, string stepId, int? budget) => Edit(root =>
    {
        var step = StepNode(root, laneId, stepId);
        if (budget is null) step.Remove("budget");
        else step["budget"] = budget.Value;
    });

    /// <summary>Sets a fact gate's longest wait, an ISO 8601 duration; null removes it.</summary>
    public string SetTimeout(string laneId, string stepId, string? timeout) => Edit(root =>
    {
        if (StepNode(root, laneId, stepId)["gate"] is not JsonObject gate) return;
        if (timeout is null) gate.Remove("timeout");
        else gate["timeout"] = timeout;
    });

    /// <summary>Sets when a gate applies: a target — the default branch or a pattern list —
    /// and changed paths; both empty means always. Personal Validation keeps its condition on
    /// the step and takes the default branch alone.</summary>
    public string SetAppliesWhen(string laneId, string stepId, string? target, IReadOnlyList<string>? paths) => Edit(root =>
    {
        var step = StepNode(root, laneId, stepId);
        var pv = step["gate"] is JsonValue;
        var holder = pv ? step : step["gate"] as JsonObject;
        if (holder is null) return;

        var condition = new JsonObject();
        if (!string.IsNullOrWhiteSpace(target)) condition["target"] = target.Trim();
        if (!pv && paths is { Count: > 0 }) condition["paths"] = new JsonArray([.. paths.Select(path => (JsonNode)path)]);

        // The map shows no control for it, so an edit that keeps the default branch keeps it.
        if (pv && (string?)condition["target"] == "default-branch" && holder["appliesWhen"]?["unlessSmall"] is { } small) condition["unlessSmall"] = small.DeepClone();

        if (condition.Count == 0) holder.Remove("appliesWhen");
        else holder["appliesWhen"] = condition;
    });

    /// <summary>Sets how a phase step runs beside the one before it: <c>in-turns</c>, the default,
    /// which leaves the key out; <c>together</c>; <c>sliced</c>; or <c>continue</c>. An arrangement the checker
    /// refuses stays a draft with its refusal, as any other edit does.</summary>
    public string SetWithPrevious(string laneId, string stepId, string mode) => Edit(root =>
    {
        var step = StepNode(root, laneId, stepId);
        if (mode is Together or Sliced or Continue) step["withPrevious"] = mode;
        else step.Remove("withPrevious");
    });

    /// <summary>The rounds a ship-flow reaction — <c>checks</c>, <c>branch</c> or
    /// <c>comments</c> — may take, as the configuration sets it, or null when it sets none and
    /// devbook's default applies.</summary>
    public int? ShipBudget(string reaction) =>
        _root["ship"]?[reaction]?["budget"] is JsonValue value && value.TryGetValue<int>(out var rounds) ? rounds : null;

    /// <summary>The days the ship flow watches a pull request, as the configuration sets it, or
    /// null when it sets none.</summary>
    public int? ShipWatchDays =>
        _root["ship"]?["watchDays"] is JsonValue value && value.TryGetValue<int>(out var days) ? days : null;

    /// <summary>Sets the rounds a ship-flow reaction may take; null removes the reaction, so
    /// devbook's default applies. The contract requires a budget on every reaction it holds.</summary>
    public string SetShipBudget(string reaction, int? budget) => Edit(root =>
    {
        if (reaction is not (FactoryShipFlow.Checks or FactoryShipFlow.Branch or FactoryShipFlow.Comments))
        {
            throw new ArgumentOutOfRangeException(nameof(reaction), reaction, "Only checks, branch and comments take a budget.");
        }

        if (root["ship"] is not JsonObject ship)
        {
            if (budget is null) return;
            ship = new JsonObject();
            root["ship"] = ship;
        }

        if (budget is null)
        {
            ship.Remove(reaction);
            if (ship.Count == 0) root.Remove("ship");
            return;
        }

        if (ship[reaction] is not JsonObject node)
        {
            node = new JsonObject();
            ship[reaction] = node;
        }

        node["budget"] = budget.Value;
    });

    /// <summary>Renames a lane.</summary>
    public string RenameLane(string laneId, string name) => Edit(root =>
        LaneNode(root, laneId)["name"] = name);

    /// <summary>Moves a kind into a lane of its flow, out of every other lane that held it.</summary>
    public string MoveKind(string kind, string toLaneId) => Edit(root =>
    {
        var flow = (string?)LaneNode(root, toLaneId)["flow"];
        foreach (var (_, node) in (JsonObject)root["lanes"]!)
        {
            if (node is not JsonObject lane || (string?)lane["flow"] != flow) continue;
            if (lane["kinds"] is JsonArray kinds)
            {
                foreach (var held in kinds.Where(k => DevbookPaths.SameArea((string?)k, kind)).ToList()) kinds.Remove(held);
            }
        }

        var target = LaneNode(root, toLaneId);
        if (target["kinds"] is not JsonArray into)
        {
            into = [];
            target["kinds"] = into;
        }

        into.Add(kind);
    });

    /// <summary>Adds a flow-code lane, a copy of the Bug lane's steps (or the first flow-code
    /// lane's) that takes no kind yet, and answers its id. Reproduce is left out: it serves the
    /// defect kind alone, which the copy does not take.</summary>
    public (string Configuration, string LaneId) AddLane()
    {
        var root = (JsonObject)_root.DeepClone();
        var lanes = (JsonObject)root["lanes"]!;
        var template = lanes["bug"] as JsonObject
            ?? lanes.Select(pair => pair.Value).OfType<JsonObject>().FirstOrDefault(lane => (string?)lane["flow"] == FlowCode)
            ?? throw new InvalidOperationException("No flow-code lane to copy.");

        var id = UniqueId(lanes.Select(pair => pair.Key), "lane");
        var copy = (JsonObject)template.DeepClone();
        copy["name"] = "New lane";
        copy["kinds"] = new JsonArray();
        while (ReadLane(id, copy).Steps.FirstOrDefault(step => step.Phase is { } phase && BlockOf(phase) == Reproduce) is { } reproduce)
        {
            TakeOut(copy, reproduce);
        }

        lanes[id] = copy;

        return (root.ToJsonString(Indented), id);
    }

    /// <summary>The rounds a gate whose revise goes back allows before the run stops.</summary>
    public const int DefaultGateBudget = 3;

    /// <summary>Puts a gate between a step and the step it leads to, and answers its id. Every
    /// edge from the step to the next one is moved onto the gate, and every outcome of the gate
    /// has an edge: the passing ones onward, revise and decline where Personal Validation sends
    /// them, a fact gate's parked to the end of the run.</summary>
    public (string Configuration, string StepId) InsertGate(string laneId, string afterStepId, string gateId)
    {
        var kind = FactoryGates.Find(gateId) ?? throw new ArgumentOutOfRangeException(nameof(gateId), gateId, "Not a gate the contract names.");
        var lane = Lane(laneId) ?? throw new ArgumentException($"No lane {laneId}.", nameof(laneId));
        var after = lane.Step(afterStepId) ?? throw new ArgumentException($"No step {afterStepId}.", nameof(afterStepId));
        var onward = after.Forward;

        var root = (JsonObject)_root.DeepClone();
        var steps = (JsonObject)LaneNode(root, laneId)["steps"]!;
        var id = UniqueId(steps.Select(pair => pair.Key), gateId);

        var gate = new JsonObject();
        switch (gateId)
        {
            case FactoryGates.Inform:
                gate["kind"] = "notification";
                gate["mode"] = "inform";
                break;
            case FactoryGates.Ask:
                gate["kind"] = "notification";
                gate["mode"] = "ask";
                break;
            default:
                gate["kind"] = gateId;
                break;
        }

        if (kind.DefaultTimeout is { } timeout) gate["timeout"] = timeout;

        var pv = lane.Steps.FirstOrDefault(step => step.Kind == FactoryStepKind.PersonalValidation);
        var pvNext = pv is null ? null : steps[pv.Id]?["next"] as JsonObject;
        JsonNode? next = kind.Tone switch
        {
            FactoryGateTone.Inform => onward,
            FactoryGateTone.Fact => new JsonObject { ["cleared"] = onward, ["parked"] = null },
            _ => new JsonObject
            {
                ["approve"] = onward,
                ["revise"] = (string?)pvNext?["revise"] ?? onward,
                ["decline"] = pvNext?["decline"]?.DeepClone(),
            },
        };

        var step = new JsonObject { ["gate"] = gate, ["next"] = next };

        // A revise that goes back makes a loop, and the contract wants every loop limited: the
        // gate carries the limit Personal Validation's own loop would, three rounds.
        if (next is JsonObject outcomes && (string?)outcomes["revise"] is { } back && back != onward)
        {
            step["budget"] = DefaultGateBudget;
        }

        // The new step goes right after the one it follows, so the file reads in run order.
        var rebuilt = new List<KeyValuePair<string, JsonNode?>>();
        foreach (var pair in steps.ToList())
        {
            steps.Remove(pair.Key);
            rebuilt.Add(pair);
            if (pair.Key == afterStepId) rebuilt.Add(new(id, step));
        }

        foreach (var pair in rebuilt) steps[pair.Key] = pair.Value;

        if (onward is not null) Redirect(steps[afterStepId] as JsonObject, onward, id);

        return (root.ToJsonString(Indented), id);
    }

    /// <summary>Takes a gate, or an optional block, out of its lane: every edge that led to it
    /// leads where it led onward, and a lane that started on it starts there.</summary>
    public string RemoveStep(string laneId, string stepId)
    {
        var lane = Lane(laneId) ?? throw new ArgumentException($"No lane {laneId}.", nameof(laneId));
        var step = lane.Step(stepId) ?? throw new ArgumentException($"No step {stepId}.", nameof(stepId));
        if (!step.Removable) throw new InvalidOperationException($"{step.Name} is a block every lane keeps.");

        return Edit(root => TakeOut(LaneNode(root, laneId), step));
    }

    /// <summary>Takes <paramref name="step"/> out of <paramref name="lane"/>, every edge that led
    /// to it, and the lane's start, leading where it led onward.</summary>
    private static void TakeOut(JsonObject lane, FactoryStep step)
    {
        var steps = (JsonObject)lane["steps"]!;
        if (step.Kind == FactoryStepKind.Phase && step.Forward is { } onward && steps[onward] is JsonObject next)
        {
            // What it ran with is gone, but the steps that continue its session still name the
            // values that session ran on.
            foreach (var (field, value) in SessionFields(steps, (string?)lane["first"], onward)) next[field] = value?.DeepClone();
            next.Remove("withPrevious");
        }

        steps.Remove(step.Id);

        foreach (var (_, node) in steps)
        {
            if (node is JsonObject other) Redirect(other, step.Id, step.Forward);
        }

        if ((string?)lane["first"] == step.Id) lane["first"] = step.Forward;
    }

    /// <summary>The agent, model and effort a step's session runs on: its own, and for a
    /// <c>continue</c> step what the steps before it in that session set.</summary>
    private static Dictionary<string, JsonNode?> SessionFields(JsonObject steps, string? first, string stepId)
    {
        var fields = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var id = stepId; id is not null && seen.Add(id) && steps[id] is JsonObject step; id = PhaseBefore(steps, first, id))
        {
            foreach (var field in new[] { "agent", "model", "effort" })
            {
                if (step.TryGetPropertyValue(field, out var value)) fields.TryAdd(field, value);
            }

            if ((string?)step["withPrevious"] != Continue) break;
        }

        return fields;
    }

    /// <summary>The one phase step that leads to a step and is reached from the lane's first
    /// without passing it, or null; a later step's hand-back never counts.</summary>
    private static string? PhaseBefore(JsonObject steps, string? first, string stepId)
    {
        var before = new HashSet<string>(StringComparer.Ordinal);
        Walk(first);
        var into = before.Where(id => steps[id]!["phase"] is not null && Targets(id).Contains(stepId)).ToList();
        return into.Count == 1 ? into[0] : null;

        void Walk(string? id)
        {
            if (id is null || id == stepId || steps[id] is not JsonObject || !before.Add(id)) return;
            foreach (var target in Targets(id)) Walk(target);
        }

        IEnumerable<string?> Targets(string id) =>
            steps[id]!["next"] is JsonObject outcomes ? outcomes.Select(pair => (string?)pair.Value) : [(string?)steps[id]!["next"]];
    }

    // ---------------------------------------------------------------- reading

    private static FactoryLane ReadLane(string id, JsonObject lane)
    {
        var flow = (string?)lane["flow"] ?? FlowCode;
        var kinds = lane["kinds"] is JsonArray array
            ? array.Select(node => (string?)node).OfType<string>().DistinctBy(DevbookPaths.AreaOf).ToList()
            : [];
        var steps = lane["steps"] as JsonObject ?? [];

        var order = new List<string>();
        var forward = new Dictionary<string, string?>(StringComparer.Ordinal);
        var cursor = (string?)lane["first"];
        while (cursor is not null && steps.ContainsKey(cursor) && !order.Contains(cursor))
        {
            order.Add(cursor);
            var onward = ForwardOf(steps[cursor] as JsonObject, steps, order);
            forward[cursor] = onward;
            cursor = onward;
        }

        // A step no forward edge reaches is still the lane's: it is listed after the path.
        foreach (var (stepId, _) in steps)
        {
            if (order.Contains(stepId)) continue;
            order.Add(stepId);
            forward[stepId] = ForwardOf(steps[stepId] as JsonObject, steps, order);
        }

        var read = order.Select((stepId, index) => ReadStep(stepId, steps[stepId] as JsonObject ?? [], forward[stepId], order, index)).ToList();
        return new FactoryLane(id, (string?)lane["name"] ?? id, flow, kinds, read);
    }

    /// <summary>Where a step leads when its block passes: its one <c>next</c>, or the first
    /// outcome's step the run has not met yet.</summary>
    private static string? ForwardOf(JsonObject? step, JsonObject steps, IReadOnlyList<string> met) => step?["next"] switch
    {
        JsonValue value when value.TryGetValue<string>(out var only) => steps.ContainsKey(only) ? only : null,
        JsonObject outcomes => outcomes
            .Select(pair => (string?)pair.Value)
            .FirstOrDefault(target => target is not null && steps.ContainsKey(target) && !met.Contains(target)),
        _ => null,
    };

    private static FactoryStep ReadStep(string id, JsonObject step, string? forward, IReadOnlyList<string> order, int index)
    {
        var phase = (string?)step["phase"];
        var check = (string?)step["check"];
        var gateNode = step["gate"];

        FactoryStepKind kind;
        string? gateKind = null, gateMode = null, timeout = null;
        JsonObject? condition;
        if (phase is not null)
        {
            kind = FactoryStepKind.Phase;
            condition = null;
        }
        else if (check is not null)
        {
            kind = FactoryStepKind.Check;
            condition = null;
        }
        else if (gateNode is JsonObject gate)
        {
            kind = FactoryStepKind.Gate;
            gateKind = (string?)gate["kind"];
            gateMode = (string?)gate["mode"];
            timeout = (string?)gate["timeout"];
            condition = gate["appliesWhen"] as JsonObject;
        }
        else
        {
            kind = FactoryStepKind.PersonalValidation;
            condition = step["appliesWhen"] as JsonObject;
        }

        // The step a loop goes back to: an outcome that leads to a step met earlier.
        string? back = null;
        if (step["next"] is JsonObject outcomes)
        {
            back = outcomes
                .Select(pair => (string?)pair.Value)
                .FirstOrDefault(target => target is not null && order.Take(index).Contains(target) && kind != FactoryStepKind.PersonalValidation);
        }

        var whenKinds = step["when"]?["kinds"] is JsonArray when
            ? when.Select(node => (string?)node).OfType<string>().DistinctBy(DevbookPaths.AreaOf).ToList()
            : [];

        var paths = condition?["paths"] is JsonArray pathArray
            ? pathArray.Select(node => (string?)node).OfType<string>().ToList()
            : [];

        var draft = new FactoryStep(
            id,
            string.Empty,
            kind,
            phase,
            gateKind,
            gateMode,
            (string?)step["agent"] ?? (string?)step["skill"],
            (string?)step["model"],
            (string?)step["effort"],
            step["budget"] is JsonValue budget && budget.TryGetValue<int>(out var rounds) ? rounds : null,
            timeout,
            (string?)step["withPrevious"],
            (string?)condition?["target"],
            paths,
            back,
            whenKinds,
            forward);

        return draft with
        {
            Name = NameOf(draft),
            Runner = RunnerOf(step),
            Skill = step["skill"] is JsonValue skill && skill.TryGetValue<string>(out var named) ? named : null,
            AgentIsNull = step.TryGetPropertyValue("agent", out var agent) && agent is null,
        };
    }

    /// <summary>A skill when the step names a skill and no agent, as the agent wins the read.</summary>
    private static FactoryRunnerKind RunnerOf(JsonObject step) =>
        step["agent"] is null && step["skill"] is not null ? FactoryRunnerKind.Skill : FactoryRunnerKind.Agent;

    private static readonly Dictionary<string, string> PhaseNames =new(StringComparer.Ordinal)
    {
        ["phase-update-base"] = "Update base",
        ["phase-scope"] = "Scope",
        [Plan] = "Structure",
        [Structure] = "Structure",
        [Reproduce] = "Reproduce",
        ["phase-implement"] = "Implement",
        ["phase-review"] = "Review",
        ["phase-build-test"] = "Build & test",
        ["phase-verify"] = "Verify",
        ["phase-spec-check"] = "Spec check",
        ["phase-drafting"] = "Drafting",
        ["phase-check-review"] = "Check review",
        ["phase-create-pr"] = "Ready for review",
        ["phase-report-back"] = "Report back",
        ["phase-summary"] = "Summary",
    };

    /// <summary>The block a phase names, without its qualifier: <c>phase-verify:mobile</c> is
    /// <c>phase-verify</c>.</summary>
    public static string BlockOf(string phase) => phase.Split(':', 2)[0];

    /// <summary>The phase a step of <see cref="Start"/> runs: <c>scope</c> is
    /// <c>phase-scope</c>.</summary>
    public static string StartPhase(string start) => start.StartsWith("phase-", StringComparison.Ordinal) ? start : "phase-" + start;

    /// <summary>The name the map draws on a step.</summary>
    public static string NameOf(FactoryStep step) => step.Kind switch
    {
        FactoryStepKind.Check => "Ready check",
        FactoryStepKind.PersonalValidation => "Personal Validation",
        FactoryStepKind.Gate => FactoryGates.Find(step.GateId)?.Name ?? "Gate",
        _ => PhaseName(step.Phase!),
    };

    /// <summary>A shared-start or lane phase's name.</summary>
    public static string PhaseName(string phase)
    {
        var parts = phase.Split(':', 2);
        var name = PhaseNames.TryGetValue(parts[0], out var known) ? known : parts[0];
        return parts.Length == 2 ? $"{name} ({parts[1]})" : name;
    }

    // ---------------------------------------------------------- durations

    /// <summary>A longest wait in words, from its ISO 8601 duration: <c>P3D</c> is "3 days".</summary>
    public static string DescribeDuration(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return string.Empty;
        var match = IsoDuration().Match(iso);
        if (!match.Success) return iso;

        var parts = new List<string>();
        void Add(string group, string unit)
        {
            if (!match.Groups[group].Success) return;
            var n = int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
            parts.Add($"{n} {unit}{(n == 1 ? string.Empty : "s")}");
        }

        Add("w", "week");
        Add("d", "day");
        Add("h", "hour");
        Add("m", "minute");
        return parts.Count == 0 ? iso : string.Join(" ", parts);
    }

    /// <summary>Reads a longest wait typed as words — "3 days", "2 hours", "45 minutes", "1
    /// week" — or as an ISO 8601 duration, and answers the duration; null when it is neither.</summary>
    public static string? ParseDuration(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        if (IsoDuration().IsMatch(trimmed.ToUpperInvariant())) return trimmed.ToUpperInvariant();

        var match = WordDuration().Match(trimmed);
        if (!match.Success) return null;

        var n = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        if (n < 1) return null;
        return match.Groups["unit"].Value.ToLowerInvariant()[0] switch
        {
            'w' => $"P{n}W",
            'd' => $"P{n}D",
            'h' => $"PT{n}H",
            _ => $"PT{n}M",
        };
    }

    [GeneratedRegex(@"^P(?!$)(?:(?<w>\d{1,4})W)?(?:(?<d>\d{1,4})D)?(?:T(?=\d)(?:(?<h>\d{1,4})H)?(?:(?<m>\d{1,4})M)?)?$")]
    private static partial Regex IsoDuration();

    [GeneratedRegex(@"^(?<n>\d{1,4})\s*(?<unit>w|weeks?|d|days?|h|hours?|m|min|mins|minutes?)$", RegexOptions.IgnoreCase)]
    private static partial Regex WordDuration();

    // ------------------------------------------------------------ helpers

    private string Edit(Action<JsonObject> change)
    {
        var root = (JsonObject)_root.DeepClone();
        change(root);
        return root.ToJsonString(Indented);
    }

    private static JsonObject LaneNode(JsonObject root, string laneId) =>
        root["lanes"]?[laneId] as JsonObject ?? throw new ArgumentException($"No lane {laneId}.", nameof(laneId));

    private static JsonObject StepNode(JsonObject root, string laneId, string stepId) =>
        LaneNode(root, laneId)["steps"]?[stepId] as JsonObject ?? throw new ArgumentException($"No step {stepId} in lane {laneId}.", nameof(stepId));

    /// <summary>Points every edge of <paramref name="step"/> that leads to <paramref name="from"/>
    /// at <paramref name="to"/>.</summary>
    private static void Redirect(JsonObject? step, string from, string? to)
    {
        if (step is null) return;
        switch (step["next"])
        {
            case JsonValue value when value.TryGetValue<string>(out var only) && only == from:
                step["next"] = to;
                break;
            case JsonObject outcomes:
                foreach (var key in outcomes.Where(pair => (string?)pair.Value == from).Select(pair => pair.Key).ToList())
                {
                    outcomes[key] = to;
                }

                break;
        }
    }

    private static string UniqueId(IEnumerable<string> taken, string stem)
    {
        var used = taken.ToHashSet(StringComparer.Ordinal);
        if (!used.Contains(stem)) return stem;
        for (var n = 2; ; n++)
        {
            var id = $"{stem}-{n}";
            if (!used.Contains(id)) return id;
        }
    }
}
