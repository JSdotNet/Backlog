using System.Text.Json;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// A repository's phase map, and what a run uses for a step from it: the step's own values in
/// <c>.devbook/factory.json</c> first, then the lane flow's entry, then delivery's default, each
/// field on its own. A port of delivery's rule, <c>resources/phase-resolution.md</c> in the
/// delivery plugin, so a delivery release that changes that rule changes this type.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#phase-map</remarks>
public sealed class FactoryPhaseMap
{
    private const string Inherit = "inherit";
    private const string SessionValue = "session";
    private const string DeliveryValue = "delivery's default";
    private const string UnknownValue = "not known";
    private const string AsBefore = "as before";

    private const string Implement = "phase-implement";
    private const string Drafting = "phase-drafting";

    /// <summary>The phases delivery gives a context of their own when nothing is set; it runs
    /// every other one in the run's session.</summary>
    private static readonly HashSet<string> OwnContext = new(StringComparer.Ordinal)
    {
        "phase-scope", FactoryMap.Plan, FactoryMap.Structure, FactoryMap.Reproduce, Implement, "phase-review",
        "phase-build-test", "phase-verify", "phase-spec-check", Drafting, "phase-report-back",
    };

    /// <summary>The phases whose own skill sets a model and an effort, used while nothing is set.</summary>
    private static readonly HashSet<string> OwnTuning = new(StringComparer.Ordinal) { FactoryMap.Reproduce, Implement, "phase-review" };

    private static readonly string[] DefaultAreas = ["frontend", "backend"];

    private readonly Dictionary<string, Dictionary<string, Entry>> _flows;
    private readonly IReadOnlyList<string> _areas;

    private FactoryPhaseMap(Dictionary<string, Dictionary<string, Entry>> flows, IReadOnlyList<string> areas, bool unreadable = false)
    {
        _flows = flows;
        _areas = areas.Count == 0 ? DefaultAreas : areas;
        Unreadable = unreadable;
    }

    /// <summary>Whether what the phase map sets is not known; false when there is none.</summary>
    public bool Unreadable { get; }

    /// <summary>Reads the phase map from <c>.devbook/config.json</c>'s text. Null text is an absent
    /// file, which sets nothing; text that is no configuration counts as unreadable.</summary>
    public static FactoryPhaseMap Read(string? stackConfig, bool unreadable = false)
    {
        if (unreadable) return new([], [], unreadable: true);
        if (stackConfig is null) return new([], []);

        try
        {
            using var document = JsonDocument.Parse(stackConfig);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new([], [], unreadable: true);

            var flows = new Dictionary<string, Dictionary<string, Entry>>(StringComparer.Ordinal);
            if (root.TryGetProperty("phases", out var phases))
            {
                if (phases.ValueKind != JsonValueKind.Object) return new([], [], unreadable: true);

                foreach (var flow in phases.EnumerateObject())
                {
                    if (flow.Value.ValueKind != JsonValueKind.Object) return new([], [], unreadable: true);

                    var entries = flows[flow.Name] = new(StringComparer.Ordinal);
                    foreach (var phase in flow.Value.EnumerateObject())
                    {
                        if (phase.Value.ValueKind != JsonValueKind.Object) return new([], [], unreadable: true);

                        entries[phase.Name] = Entry.Of(phase.Value);
                    }
                }
            }

            var areas = root.TryGetProperty("areas", out var named) && named.ValueKind == JsonValueKind.Object
                ? named.EnumerateObject().Select(area => area.Name).ToList()
                : [];
            return new(flows, areas);
        }
        // A lone surrogate escape parses, and throws only when the string or the name is read.
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return new([], [], unreadable: true);
        }
    }

    /// <summary>What a run uses for a lane's phase step.</summary>
    public FactoryStepRun StepRun(FactoryLane lane, FactoryStep step)
    {
        ArgumentNullException.ThrowIfNull(lane);
        ArgumentNullException.ThrowIfNull(step);

        var index = lane.Steps.TakeWhile(other => other.Id != step.Id).Count();
        return Resolve(lane, step, index).Shown;
    }

    /// <summary>The effort <paramref name="step"/> would use without its own, and the file that
    /// sets it: what clearing the step's effort gives.</summary>
    public string EffortWhenUnset(FactoryLane lane, FactoryStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        var run = StepRun(lane, step with { Effort = null });
        return run.Runs is [var only] && !only.Run.InSession ? only.Run.Effort.WithSource : run.EffortText;
    }

    /// <summary>What a run uses for a step of the shared start, which every lane's flow takes from
    /// its own entry.</summary>
    /// <param name="map">The configuration the step is read from.</param>
    /// <param name="start">The step as <see cref="FactoryMap.Start"/> names it.</param>
    public FactoryStepRun StartRun(FactoryMap map, string start)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(start);

        var flows = map.Lanes.Select(lane => lane.Flow).Distinct(StringComparer.Ordinal).DefaultIfEmpty(FactoryMap.FlowCode);
        var phase = FactoryMap.StartPhase(start);
        var continues = map.ScopeContinues && map.Start.Count > 1 && map.Start[1] == start;

        var runs = new List<(string?, FactoryRun)>();
        var sharings = new List<FactorySharing>();
        foreach (var flow in flows)
        {
            var entry = Lookup(flow, phase);
            var sharing = FactorySharing.NotAsked;
            if (continues)
            {
                var first = FactoryMap.StartPhase(map.Start[0]);
                sharing = Share(entry, [Run(first, Lookup(flow, first))]);
            }

            sharings.Add(sharing);
            runs.Add((flow, sharing == FactorySharing.Shared ? Continued(entry) : Run(phase, entry)));
        }

        return new(Collapse(runs), "flow", Combine(sharings));
    }

    /// <summary>One answer for every area or flow: one that takes its own turn is enough not to
    /// promise a shared session.</summary>
    private static FactorySharing Combine(IReadOnlyCollection<FactorySharing> sharings) =>
        sharings.Distinct().Count() == 1 ? sharings.First()
        : sharings.Contains(FactorySharing.NotKnown) ? FactorySharing.NotKnown
        : FactorySharing.OwnTurn;

    /// <summary>What <paramref name="step"/> shows, and what its session runs on, which a step
    /// continuing it is compared with.</summary>
    private (FactoryStepRun Shown, IReadOnlyList<FactoryRun> RanOn) Resolve(FactoryLane lane, FactoryStep step, int index)
    {
        var phase = step.Phase ?? string.Empty;
        var own = Entry.Of(step);
        var entries = AreasOf(phase, lane).Select(area => (Area: area, Entry: own.Over(Lookup(lane.Flow, area is null ? phase : $"{phase}:{area}")))).ToList();
        var runs = entries.Select(entry => (entry.Area, Run(phase, entry.Entry))).ToList();

        if (step.WithPrevious == FactoryMap.Continue)
        {
            var before = index > 0 && lane.Steps[index - 1] is { Kind: FactoryStepKind.Phase } previous
                ? Resolve(lane, previous, index - 1).RanOn
                : [];
            var sharing = Combine([.. entries.Select(entry => Share(entry.Entry, before))]);
            if (sharing == FactorySharing.Shared)
            {
                return (new(Collapse([.. entries.Select(entry => (entry.Area, Continued(entry.Entry)))]), "area", FactorySharing.Shared), before);
            }

            return (new(Collapse(runs), "area", sharing), [.. runs.Select(run => run.Item2)]);
        }

        return (new(Collapse(runs), "area"), [.. runs.Select(run => run.Item2)]);
    }

    /// <summary>The areas a bare phase may be narrowed to: Implement's are the repository's,
    /// Drafting's the lane's kinds. A single null is a phase that is not narrowed.</summary>
    private IReadOnlyList<string?> AreasOf(string phase, FactoryLane lane)
    {
        if (!Unreadable && phase == Implement) return _areas;
        if (!Unreadable && phase == Drafting && lane.Kinds.Count > 0) return lane.Kinds;
        return [null];
    }

    /// <summary>The flow's entry for a phase, a qualified one over its bare one, field by field.</summary>
    private Entry Lookup(string flow, string phase)
    {
        if (!_flows.TryGetValue(flow, out var entries)) return Entry.Unset;

        var block = FactoryMap.BlockOf(phase);
        var bare = entries.GetValueOrDefault(block, Entry.Unset);
        if (block == phase) return bare;

        var area = phase[(block.Length + 1)..];
        var qualified = entries.GetValueOrDefault(phase)
            ?? entries.FirstOrDefault(entry => FactoryMap.BlockOf(entry.Key) == block && entry.Key != block
                && DevbookPaths.SameArea(entry.Key[(block.Length + 1)..], area)).Value;
        return qualified?.Over(bare) ?? bare;
    }

    private FactoryRun Run(string phase, Entry entry)
    {
        var block = FactoryMap.BlockOf(phase);
        var sessionAgent = entry.Agent is { Value: null };

        if (Unreadable && !sessionAgent)
        {
            var (unknownState, unknownRunner) = Runner(entry, FactoryRunnerState.NotKnown, new(UnknownValue));
            return new(unknownState, unknownRunner, Tuning(entry.Model, UnknownValue), Tuning(entry.Effort, UnknownValue));
        }

        // `inherit` asks for the session's value, which moves a phase only where its own skill
        // would have answered with another one.
        bool Asks(Setting? setting) => setting is not null && (setting.Value != Inherit || OwnTuning.Contains(block));

        var configured = entry.Agent is { Value: not null } || Asks(entry.Model) || Asks(entry.Effort);
        if (sessionAgent || (!configured && !OwnContext.Contains(block)))
        {
            var (state, runner) = Runner(entry, FactoryRunnerState.InSession, new(FactoryStepRun.SessionText, entry.Agent?.Source ?? FactorySettingSource.None));
            return new(state, runner, Tuning(Unused(entry.Model), SessionValue), Tuning(Unused(entry.Effort), SessionValue), InSession: true);
        }

        var unset = !configured && OwnTuning.Contains(block) ? DeliveryValue : SessionValue;
        var (ownState, ownRunner) = Runner(entry, FactoryRunnerState.DefaultAgent, new("default agent"));
        return new(ownState, ownRunner, Tuning(entry.Model, unset), Tuning(entry.Effort, unset));

        static Setting? Unused(Setting? setting) => setting?.Value == Inherit ? null : setting;
    }

    private static FactoryRunValue Tuning(Setting? setting, string unset) =>
        setting?.Value is not { } value ? new(unset) : new(value == Inherit ? SessionValue : value, setting.Source);

    /// <summary>The agent, else the skill, else what neither leaves.</summary>
    private static (FactoryRunnerState State, FactoryRunValue Runner) Runner(Entry entry, FactoryRunnerState otherwise, FactoryRunValue words) =>
        entry.Agent is { Value: { } agent } named ? (FactoryRunnerState.Agent, new(agent, named.Source))
        : entry.Skill is { Value: { } skill } set ? (FactoryRunnerState.Skill, new("/" + skill, set.Source))
        : (otherwise, words);

    private static FactoryRun Continued(Entry entry)
    {
        var (state, runner) = Runner(entry with { Agent = null }, FactoryRunnerState.StepBefore, new("as the step before"));
        return new(state, runner, new(AsBefore), new(AsBefore));
    }

    /// <summary>Whether a continued step runs on what the step before it ran on. A skill is each
    /// step's own and never parts them.</summary>
    private FactorySharing Share(Entry entry, IReadOnlyList<FactoryRun> before)
    {
        if (Unreadable) return FactorySharing.NotKnown;
        if (entry is { Agent: null, Model: null, Effort: null }) return FactorySharing.Shared;

        return before.Count > 0 && before.All(Matches) ? FactorySharing.Shared : FactorySharing.OwnTurn;

        bool Matches(FactoryRun run)
        {
            if (entry.Agent is { Value: null }) return run.InSession;
            if (entry.Agent is { Value: { } agent } && (run.State != FactoryRunnerState.Agent || run.Runner.Text != agent)) return false;

            return SameTuning(entry.Model, run.Model) && SameTuning(entry.Effort, run.Effort);

            bool SameTuning(Setting? setting, FactoryRunValue ran) =>
                setting is null || Tuning(setting, SessionValue).Text == (run.InSession ? SessionValue : ran.Text);
        }
    }

    private static IReadOnlyList<(string? For, FactoryRun Run)> Collapse(IReadOnlyList<(string? For, FactoryRun Run)> runs) =>
        runs.Select(entry => entry.Run).Distinct().Count() == 1 ? [(null, runs[0].Run)] : runs;

    /// <summary>One field as a file sets it. A null value is <c>null</c> written there, which stops
    /// the lookup; a field no file sets is no setting at all.</summary>
    private sealed record Setting(string? Value, FactorySettingSource Source);

    private sealed record Entry(Setting? Agent, Setting? Skill, Setting? Model, Setting? Effort)
    {
        public static Entry Unset { get; } = new(null, null, null, null);

        /// <summary>These fields, each falling back to <paramref name="other"/>'s.</summary>
        public Entry Over(Entry other) => new(Agent ?? other.Agent, Skill ?? other.Skill, Model ?? other.Model, Effort ?? other.Effort);

        public static Entry Of(JsonElement phase)
        {
            return new(Field("agent", nullable: true), Field("skill", nullable: true), Field("model"), Field("effort"));

            Setting? Field(string name, bool nullable = false) =>
                !phase.TryGetProperty(name, out var value) ? null
                : value.ValueKind == JsonValueKind.String ? Named(value.GetString(), FactorySettingSource.StackConfig)
                : nullable && value.ValueKind == JsonValueKind.Null ? new(null, FactorySettingSource.StackConfig)
                : null;
        }

        public static Entry Of(FactoryStep step) => new(
            step.AgentIsNull ? new(null, FactorySettingSource.FactoryFile)
                : step.Runner == FactoryRunnerKind.Agent ? Named(step.Agent, FactorySettingSource.FactoryFile) : null,
            Named(step.Skill, FactorySettingSource.FactoryFile),
            Named(step.Model, FactorySettingSource.FactoryFile),
            Named(step.Effort, FactorySettingSource.FactoryFile));

        private static Setting? Named(string? value, FactorySettingSource source) =>
            string.IsNullOrWhiteSpace(value) ? null : new(value.Trim(), source);
    }
}
