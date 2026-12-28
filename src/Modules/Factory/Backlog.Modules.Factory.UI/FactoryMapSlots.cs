namespace Backlog.Modules.Factory.UI;

/// <summary>One slot of the aligned map: a canonical role every lane has a cell in, or a slot
/// one lane's added gate or extra phase owns.</summary>
/// <param name="Id">The role's id, such as <c>review</c>; for an owned slot, <c>{lane}-{step}</c>.</param>
/// <param name="Name">The role's name, drawn in a lane that skips it.</param>
/// <param name="OwnerLane">The lane that owns the slot; null for a canonical role.</param>
public sealed record FactorySlot(string Id, string Name, string? OwnerLane)
{
    public bool Canonical => OwnerLane is null;
}

/// <summary>One loop drawn as a bracket: the step that goes back, the step it goes back to,
/// both as slots of <see cref="FactoryMapSlots"/>, its limit, and the track it nests on.</summary>
/// <param name="Budget">The rounds the loop may take; null when the step sets none.</param>
/// <param name="Check">Whether the ready check goes back, which the map draws in its own tone.</param>
/// <param name="Depth">The track, 0 innermost: a loop sits outside every shorter loop it overlaps.</param>
public sealed record FactoryLoop(string LaneId, string From, string BackTo, int FromSlot, int ToSlot, int? Budget, bool Check, int Depth);

/// <summary>
/// The map's lanes lined up by role (local ADR 0094 §23): each lane's step for a role sits in
/// that role's slot, a role a lane skips is an absent cell, and a step with no role of its own
/// in the lane gets a slot right after the step it follows.
/// </summary>
public sealed class FactoryMapSlots
{
    internal FactoryMapSlots(IReadOnlyList<FactorySlot> slots, IReadOnlyDictionary<string, FactoryStep?[]> cells, IReadOnlySet<string> defectLanes)
    {
        Slots = slots;
        _cells = cells;
        _defectLanes = defectLanes;
    }

    private readonly IReadOnlyDictionary<string, FactoryStep?[]> _cells;
    private readonly IReadOnlySet<string> _defectLanes;

    /// <summary>The slots, in the order every lane draws them.</summary>
    public IReadOnlyList<FactorySlot> Slots { get; }

    /// <summary>The lane's step in each slot, one per <see cref="Slots"/>; null where the lane has
    /// none. Empty for a lane the map does not hold.</summary>
    public IReadOnlyList<FactoryStep?> Cells(string laneId) => _cells.TryGetValue(laneId, out var cells) ? cells : [];

    /// <summary>Whether the lane skips a canonical role at <paramref name="slot"/>, drawn as a
    /// dashed slot with the role's name.</summary>
    public bool Absent(string laneId, int slot) =>
        slot >= 0 && slot < Slots.Count && Slots[slot].Canonical && _cells.TryGetValue(laneId, out var cells) && cells[slot] is null;

    /// <summary>The name a dashed slot carries in the lane: the role's, but Reproduce for the
    /// first role in a lane that takes <c>defect</c> and not <c>create</c>.</summary>
    /// <remarks>Rule: .devbook/design/interaction-guidelines.md#map-layout</remarks>
    public string AbsentName(string laneId, int slot) =>
        Slots[slot].Id == FactoryMap.FirstRole && _defectLanes.Contains(laneId)
            ? FactoryMap.PhaseName(FactoryMap.Reproduce)
            : Slots[slot].Name;

    /// <summary>The slot the step sits in; -1 when the lane holds no such step.</summary>
    public int SlotOf(string laneId, string stepId) =>
        _cells.TryGetValue(laneId, out var cells) ? Array.FindIndex(cells, step => step?.Id == stepId) : -1;

    /// <summary>The lane's step at <paramref name="slot"/>, else the nearest one, the earlier on
    /// a tie; null for a lane with no step.</summary>
    public FactoryStep? NearestStep(string laneId, int slot)
    {
        if (!_cells.TryGetValue(laneId, out var cells)) return null;
        var from = Math.Clamp(slot, 0, Math.Max(cells.Length - 1, 0));
        for (var distance = 0; distance < cells.Length; distance++)
        {
            if (from - distance >= 0 && cells[from - distance] is { } before) return before;
            if (from + distance < cells.Length && cells[from + distance] is { } after) return after;
        }

        return null;
    }
}

public sealed partial class FactoryMap
{
    /// <summary>The id of the role before Implement.</summary>
    internal const string FirstRole = "structure";

    /// <summary>The roles every lane lines up on, in run order: Drafting takes Implement's slot
    /// and Check review takes Review's, so the spec lane lines up with the code lanes; Structure
    /// and Reproduce share the first.</summary>
    public static IReadOnlyList<FactorySlot> CanonicalSlots { get; } =
    [
        new(FirstRole, "Structure", null),
        new("implement", "Implement", null),
        new("review", "Review", null),
        new("build-test", "Build & test", null),
        new("verify", "Verify", null),
        new("spec-check", "Spec check", null),
        new("ready", "Ready check", null),
        new("personal-validation", "Personal Validation", null),
        new("create-pr", "Ready for review", null),
        new("report-back", "Report back", null),
        new("summary", "Summary", null),
    ];

    private static readonly Dictionary<string, string> RoleOfBlock = new(StringComparer.Ordinal)
    {
        [Plan] = FirstRole,
        [Structure] = FirstRole,
        [Reproduce] = FirstRole,
        ["phase-implement"] = "implement",
        ["phase-drafting"] = "implement",
        ["phase-review"] = "review",
        ["phase-check-review"] = "review",
        ["phase-build-test"] = "build-test",
        ["phase-verify"] = "verify",
        ["phase-spec-check"] = "spec-check",
        ["phase-create-pr"] = "create-pr",
        ["phase-report-back"] = "report-back",
        ["phase-summary"] = "summary",
    };

    private FactoryMapSlots? _slots;

    /// <summary>The lanes lined up by role. A slot no lane fills is left out.</summary>
    public FactoryMapSlots Slots => _slots ??= AlignSlots();

    /// <summary>The lane's loops, in the order its steps that go back run; empty for a lane the
    /// map does not hold.</summary>
    public IReadOnlyList<FactoryLoop> Loops(string laneId)
    {
        var lane = Lane(laneId);
        if (lane is null) return [];

        var slots = Slots;
        var spans = lane.Steps
            .Where(step => step.BackTo is not null)
            .Select(step => (Step: step, From: slots.SlotOf(laneId, step.Id), To: slots.SlotOf(laneId, step.BackTo!)))
            .ToList();

        // Shortest first, so each loop takes the innermost track no overlapping loop holds yet.
        var depths = new int[spans.Count];
        var placed = new List<int>();
        foreach (var i in Enumerable.Range(0, spans.Count).OrderBy(i => spans[i].From - spans[i].To).ThenBy(i => spans[i].From))
        {
            var taken = placed
                .Where(j => spans[j].To <= spans[i].From && spans[i].To <= spans[j].From)
                .Select(j => depths[j])
                .ToHashSet();
            var depth = 0;
            while (taken.Contains(depth)) depth++;
            depths[i] = depth;
            placed.Add(i);
        }

        return [.. spans.Select((span, i) => new FactoryLoop(
            laneId, span.Step.Id, span.Step.BackTo!, span.From, span.To, span.Step.Budget, span.Step.Kind == FactoryStepKind.Check, depths[i]))];
    }

    private static int RoleIndex(FactoryStep step)
    {
        var role = step.Kind switch
        {
            FactoryStepKind.Check => "ready",
            FactoryStepKind.PersonalValidation => "personal-validation",
            FactoryStepKind.Phase => RoleOfBlock.GetValueOrDefault(BlockOf(step.Phase!)),
            _ => null,
        };

        return role is null ? -1 : CanonicalSlots.ToList().FindIndex(slot => slot.Id == role);
    }

    private FactoryMapSlots AlignSlots()
    {
        var filled = new bool[CanonicalSlots.Count];
        // An owned slot sits after the last role its lane filled before it; -1 is before any.
        var owned = new List<(int After, FactorySlot Slot)>();
        var placement = new Dictionary<string, List<(FactoryStep Step, string SlotId)>>(StringComparer.Ordinal);

        foreach (var lane in Lanes)
        {
            var steps = new List<(FactoryStep, string)>();
            var last = -1;
            foreach (var step in lane.Steps)
            {
                // A role is only taken in run order: a step whose role the lane already passed
                // (a second qualified phase, a role out of order) gets a slot of its own.
                var role = RoleIndex(step);
                if (role > last)
                {
                    filled[role] = true;
                    last = role;
                    steps.Add((step, CanonicalSlots[role].Id));
                }
                else
                {
                    var slot = new FactorySlot($"{lane.Id}-{step.Id}", step.Name, lane.Id);
                    owned.Add((last, slot));
                    steps.Add((step, slot.Id));
                }
            }

            placement[lane.Id] = steps;
        }

        var ordered = new List<FactorySlot>();
        for (var role = -1; role < CanonicalSlots.Count; role++)
        {
            if (role >= 0 && filled[role]) ordered.Add(CanonicalSlots[role]);
            ordered.AddRange(owned.Where(entry => entry.After == role).Select(entry => entry.Slot));
        }

        var index = ordered.Select((slot, i) => (slot.Id, i)).ToDictionary(pair => pair.Id, pair => pair.i, StringComparer.Ordinal);
        var cells = new Dictionary<string, FactoryStep?[]>(StringComparer.Ordinal);
        foreach (var (laneId, steps) in placement)
        {
            var row = new FactoryStep?[ordered.Count];
            foreach (var (step, slotId) in steps) row[index[slotId]] = step;
            cells[laneId] = row;
        }

        var defectLanes = Lanes.Where(lane => lane.Takes("defect") && !lane.Takes("create")).Select(lane => lane.Id).ToHashSet(StringComparer.Ordinal);
        return new FactoryMapSlots(ordered, cells, defectLanes);
    }
}
