namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>
/// The whole plan as a caller receives it: everything planned, everything fixed,
/// and everywhere the plan currently disagrees with itself.
/// <para>
/// One DTO for the lot rather than a list per concept, because a plan is only
/// meaningful whole — a dependency arrow needs both of its ends, and a
/// contradiction names a pair. Handing these back separately would let a caller
/// draw half a plan and believe it.
/// </para>
/// </summary>
public sealed record RoadmapPlanDto(
    IReadOnlyList<RoadmapItemDto> Items,
    IReadOnlyList<RoadmapMilestoneDto> Milestones,
    IReadOnlyList<PlanContradictionDto> Contradictions,
    IReadOnlyDictionary<string, int>? BandColours = null)
{
    public static RoadmapPlanDto Empty { get; } = new([], [], []);

    /// <summary>Which of the sanctioned band colours each repository has been given,
    /// keyed by alias. A repository absent from this has not been chosen for; the view
    /// places it. Never a colour value — only which of the approved set.</summary>
    public IReadOnlyDictionary<string, int> Bands =>
        BandColours ?? new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>Whether there is anything at all to draw.</summary>
    public bool IsEmpty => Items.Count == 0 && Milestones.Count == 0;
}

/// <summary>One piece of planned work.</summary>
/// <param name="Id">Stable across every reschedule.</param>
/// <param name="Start">First day, inclusive.</param>
/// <param name="End">Last day, <em>inclusive</em>.</param>
/// <param name="Priority">The plan's own priority, never a linked entry's.</param>
/// <param name="RepositoryAliases">As written and unresolved; empty means unfiled, not "all".</param>
/// <param name="Lane">The row within its repository band; null means the default lane.</param>
/// <param name="TaskId">The entry that executes this item, if any; may dangle.</param>
/// <param name="DependsOn">The nodes, items or milestones, this waits for.</param>
/// <param name="Tag">The slug it is known by, always present: .devbook/domain/work/domain.plan.md#roadmap-tag</param>
/// <param name="KnowledgeRefs">The devbook chapters it points at, opaque and possibly dangling.</param>
/// <param name="PlacedByImport">Which rule an import placed the window by; null once a person placed it.</param>
/// <param name="EndPinned">Whether a person fixed the end; otherwise started work's end is a forecast.</param>
/// <param name="CompletedOn">The day a person said it was done, or null; see <see cref="RoadmapItemCompletion"/>.</param>
/// <param name="MyDayOn">The day a person put this item's plan on My Day, or null (local ADR 0097 §15).</param>
public sealed record RoadmapItemDto(
    Guid Id,
    string Title,
    DateOnly Start,
    DateOnly End,
    PlanningPriority Priority,
    IReadOnlyList<string> RepositoryAliases,
    string? Lane,
    Guid? TaskId,
    IReadOnlyList<Guid> DependsOn,
    string? Notes = null,
    string Tag = "",
    IReadOnlyList<string>? KnowledgeRefs = null,
    ImportPlacement? PlacedByImport = null,
    bool EndPinned = false,
    DateOnly? CompletedOn = null,
    DateOnly? MyDayOn = null)
{
    /// <summary>How many days it covers, counting both ends.</summary>
    public int Days => End.DayNumber - Start.DayNumber + 1;

    /// <summary>The devbook chapters this item points at, never null.</summary>
    public IReadOnlyList<string> Knowledge => KnowledgeRefs ?? [];
}

/// <summary>
/// A single day the plan is read against. Not a one-day <see cref="RoadmapItemDto"/>:
/// it has no duration, and it is rescheduled by moving one date.
/// </summary>
/// <param name="IsPlanWide">Whether the whole plan is read against this date, rather
/// than one band — drawn as a line through every row.</param>
public sealed record RoadmapMilestoneDto(
    Guid Id,
    string Title,
    DateOnly On,
    MilestoneKind Kind,
    IReadOnlyList<string> RepositoryAliases,
    string? Lane,
    IReadOnlyList<Guid> DependsOn,
    bool IsPlanWide = false);

/// <summary>
/// Somewhere the plan disagrees with itself about dates: work opening before the thing it
/// waits on has closed. Not a cycle, which is refused and never reaches a caller.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-a-contradiction-is-reported-never-corrected</remarks>
/// <param name="NodeId">The node that waits.</param>
/// <param name="DependsOnId">The node it waits for.</param>
/// <param name="Reason">Why the two do not fit, in words that can be shown.</param>
public sealed record PlanContradictionDto(Guid NodeId, Guid DependsOnId, string Reason);
