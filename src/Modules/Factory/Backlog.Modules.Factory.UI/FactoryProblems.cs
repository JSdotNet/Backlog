using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// The refusals of devbook's factory contract, said in the map's words: each where it applies —
/// a lane and step, a lane, a kind, the shared start — and what to change (local ADR 0094 §22).
/// </summary>
public static class FactoryProblems
{
    /// <summary>The problems a configuration has, the map's own first and then each refusal in
    /// the checker's order. A bare <c>shape</c> refusal is left out when the map already said
    /// what broke the shape.</summary>
    public static IReadOnlyList<string> Describe(FactoryMap? map, IReadOnlyList<FactoryRefusal> refusals)
    {
        ArgumentNullException.ThrowIfNull(refusals);

        var problems = new List<string>(map?.Gaps() ?? []);
        foreach (var refusal in refusals)
        {
            if (refusal.Code == FactoryRefusalCodes.Shape && problems.Count > 0) continue;
            var text = Describe(map, refusal);
            if (!problems.Contains(text, StringComparer.Ordinal)) problems.Add(text);
        }

        return problems;
    }

    /// <summary>One refusal in words.</summary>
    public static string Describe(FactoryMap? map, FactoryRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);

        var at = Where(map, refusal.Where);
        // The checker names the lane a loop is in; the map can name the step that goes back.
        if (refusal.Code == FactoryRefusalCodes.UnboundedCycle
            && refusal.Where.Split('.') is ["lanes", var laneId]
            && map?.Lane(laneId) is { } looping
            && looping.Steps.FirstOrDefault(step => step.BackTo is not null && step.Budget is null) is { } unlimited)
        {
            at = $"{FactoryMap.LaneLabel(looping)}, {unlimited.Name}";
        }

        // The card reads Structure for both ids, so the words name the id to change.
        if (refusal.Code == FactoryRefusalCodes.UnknownBlock && MixesNames(map, refusal.Where))
        {
            return $"{at} names {FactoryMap.Plan} in a configuration that also uses the new block names. Old and new names cannot be mixed: use {FactoryMap.Structure}, which reports structured instead of planned.";
        }

        return refusal.Code switch
        {
            "shape" => "The configuration does not have the factory contract's shape.",
            "unknown-block" => $"{at} names a block delivery does not have.",
            "prompt-text" => $"{at} carries prompt text, which no block takes.",
            "missing-required-block" => $"{at} is missing a block delivery requires.",
            "kind-unclaimed" => $"The kind {Kind(refusal.Where)} has no lane.",
            "kind-claimed-twice" => $"The kind {Kind(refusal.Where)} is in two lanes.",
            "personal-validation-bypassed" => $"{at} reaches the pull request without Personal Validation.",
            "shared-start" => "The shared start must be Update base, then Scope, and no lane may hold either.",
            "unknown-condition" => $"{at} applies under a condition other than the target and the paths.",
            "personal-validation-condition" => $"{at}: Personal Validation can only be limited to the default branch, and passed there by a small change.",
            "pair-broken" => $"{at} runs with a step it cannot run with: it must follow exactly one step, a phase that is not itself paired.",
            "continue-diverges" => $"{at} runs in the session of the step before it, so its agent, model and effort must be that step's. Clear them here.",
            "sliced-without-slices" => $"{at} reads slices from a step that does not build in slices: only Implement does.",
            "hand-back-unbudgeted" => $"{at} hands back to an earlier step without a limit of rounds.",
            "unbounded-cycle" => $"{at} goes back without a limit.",
            "unknown-outcome" => $"{at} leads somewhere for an outcome its block never reports.",
            "missing-edge" => $"{at} does not say where every outcome leads.",
            "unknown-field" => $"{at} has a setting its step does not take.",
            "personal-validation-field" => $"{at}: Personal Validation takes no settings but when it applies.",
            "fact-gate-timeout" => $"{at} has no longest wait.",
            "pr-checks-before-validation" => $"{at} checks the pull request before Personal Validation opens it.",
            "unknown-step" => $"{at} leads to a step the lane does not have.",
            _ => $"{at}: {refusal.Code}.",
        };
    }

    /// <summary>Whether the refused step names <c>phase-plan</c> in a map that also names
    /// <c>phase-structure</c> or <c>phase-reproduce</c>.</summary>
    private static bool MixesNames(FactoryMap? map, string where) =>
        where.Split('.') is ["lanes", var laneId, "steps", var stepId]
        && Block(map?.Lane(laneId)?.Step(stepId)) == FactoryMap.Plan
        && map!.Lanes.SelectMany(lane => lane.Steps).Any(step => Block(step) is FactoryMap.Structure or FactoryMap.Reproduce);

    private static string? Block(FactoryStep? step) => step?.Phase is { } phase ? FactoryMap.BlockOf(phase) : null;

    /// <summary>Where a refusal applies, in words: "Feature lane, Review", "Bug lane", "The
    /// configuration".</summary>
    public static string Where(FactoryMap? map, string where)
    {
        if (string.IsNullOrEmpty(where)) return "The configuration";
        if (where == "start") return "The shared start";

        var parts = where.Split('.');
        if (parts.Length < 2 || parts[0] != "lanes") return where;

        var lane = map?.Lane(parts[1]);
        var laneLabel = lane is null ? $"Lane {parts[1]}" : FactoryMap.LaneLabel(lane);
        if (parts.Length >= 4 && parts[2] == "steps")
        {
            var step = lane?.Step(parts[3]);
            return $"{laneLabel}, {step?.Name ?? parts[3]}";
        }

        return laneLabel;
    }

    private static string Kind(string where) => where.Contains('/', StringComparison.Ordinal) ? where[(where.IndexOf('/', StringComparison.Ordinal) + 1)..] : where;
}
