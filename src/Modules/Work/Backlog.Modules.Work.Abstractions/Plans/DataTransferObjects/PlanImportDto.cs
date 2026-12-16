namespace Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

/// <summary>One parsed <c>plan</c> entry of an imported document, in plain values (local ADR 0013 §2).</summary>
/// <param name="Title">The entry's heading, as written.</param>
/// <param name="Tag">The plan's tag, bare; null or blank is reported and skipped.</param>
/// <param name="LocalId">The entry's <c>id:</c>, which siblings' <c>after:</c> name; defaults to the tag.</param>
/// <param name="RepositoryAliases">The entry's <c>repo:</c> values, as written.</param>
/// <param name="Due">The entry's <c>due:</c>, the last day inclusive; null when it wrote none.</param>
/// <param name="After">The entry's <c>after:</c> values: a sibling's local id, a plan item's tag, or a node id.</param>
/// <param name="Notes">The entry's body, verbatim.</param>
/// <param name="Start">The day a person chose for the window to open, never read from a document.</param>
/// <param name="KnowledgeRefs">The entry's <c>devbook:</c> values, set only on a created item (local ADR 0013 §5).</param>
public sealed record PlanImportEntryDto(
    string Title,
    string? Tag,
    string? LocalId = null,
    IReadOnlyList<string>? RepositoryAliases = null,
    PlanningPriority Priority = PlanningPriority.Medium,
    DateOnly? Due = null,
    IReadOnlyList<string>? After = null,
    string? Notes = null,
    DateOnly? Start = null,
    IReadOnlyList<string>? KnowledgeRefs = null);

/// <summary>
/// What the caller already knows about the work gathered under one plan tag: the
/// story points its tasks registered, and how many registered none.
/// </summary>
/// <remarks>Handed in rather than read: the caller has just written the tasks, and a read
/// could place the item against their earlier effort.</remarks>
/// <param name="Tag">The plan tag, bare.</param>
/// <param name="TotalEffort">The sum of the points the gathered tasks registered.</param>
/// <param name="UnestimatedCount">How many gathered tasks registered no estimate.</param>
public sealed record PlanTagEffortDto(string Tag, int TotalEffort, int UnestimatedCount);

/// <summary>What an import did to the plan, entry by entry, including what it declined to do.</summary>
/// <param name="Created">Items the import added, as they now stand.</param>
/// <param name="Updated">Items the import matched by tag and revised.</param>
/// <param name="SkippedWithoutTag">The titles of entries that named no tag.</param>
/// <param name="AmbiguousTags">Tags that more than one existing item carries.</param>
/// <param name="UnresolvedDependencies">The <c>after:</c> values that named nothing, not stored.</param>
/// <param name="Scheduled">Every window the import set or moved, as <c>RoadmapItemScheduled</c>.</param>
/// <param name="Relengthened">Items no entry named whose effort-placed window the
/// gathered effort re-lengthened — the start kept, the end recomputed.</param>
public sealed record PlanImportResultDto(
    IReadOnlyList<RoadmapItemDto> Created,
    IReadOnlyList<RoadmapItemDto> Updated,
    IReadOnlyList<string> SkippedWithoutTag,
    IReadOnlyList<AmbiguousPlanTagDto> AmbiguousTags,
    IReadOnlyList<UnresolvedPlanDependencyDto> UnresolvedDependencies,
    IReadOnlyList<RoadmapItemScheduledDto> Scheduled,
    IReadOnlyList<RoadmapItemDto> Relengthened);

/// <summary>
/// A tag more than one existing item carries. The first of them by creation order was
/// updated; the rest were left alone, and are named so a person can decide.
/// </summary>
public sealed record AmbiguousPlanTagDto(string Tag, Guid UpdatedItemId, IReadOnlyList<Guid> OtherItemIds);

/// <summary>An <c>after:</c> value on the entry tagged <paramref name="Tag"/> that
/// resolved to nothing on the plan or in the document.</summary>
public sealed record UnresolvedPlanDependencyDto(string Tag, string After);

/// <summary>A Roadmap Item's Planned Window was set or changed.</summary>
/// <remarks>Published language: .devbook/domain/work/domain.md#roadmapitemscheduled</remarks>
/// <param name="Start">The new window's first day, inclusive.</param>
/// <param name="End">The new window's last day, <em>inclusive</em>.</param>
/// <param name="PreviousStart">The replaced window's first day; null only when the item is
/// newly planned, never for "unchanged".</param>
/// <param name="PreviousEnd">The replaced window's last day; null when newly planned.</param>
public sealed record RoadmapItemScheduledDto(
    Guid RoadmapItemId,
    string Title,
    DateOnly Start,
    DateOnly End,
    DateOnly? PreviousStart,
    DateOnly? PreviousEnd,
    PlanningPriority PlanningPriority,
    IReadOnlyList<string> RepositoryAliases,
    Guid? TaskId);
