using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>ImportPlanItems</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ImportPlanItemsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ImportPlanItems
{
    /// <summary>
    /// Lays plan-level entries out on the plan: one Roadmap Item per tag, created or found again,
    /// and placed from the work gathered under it. All or nothing — a refused dependency leaves the
    /// plan as it was. Every door into an imported plan comes through here, so none places an item
    /// by a rule the others do not follow.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/features.plan.md#placing-a-plan-in-time (local ADR 0096 §4, §6, §7)</remarks>
    /// <param name="Entries">The document's plan-level entries, in document order.</param>
    /// <param name="GatheredEffort">Per tag, what the tasks under it registered; a tag no entry names
    /// still re-lays out its item while it is effort-placed.</param>
    /// <param name="CreateIfMissing">Entries laid out only when no item carries their tag yet, for a
    /// document with no <c>plan</c> entry; an existing item keeps its title.</param>
    public sealed record Command(
        IReadOnlyList<PlanImportEntryDto> Entries,
        IReadOnlyList<PlanTagEffortDto>? GatheredEffort = null,
        IReadOnlyList<PlanImportEntryDto>? CreateIfMissing = null);

    /// <summary>What the import did to the plan, entry by entry, including what it declined to do.</summary>
    /// <param name="Created">Items the import added, as they now stand.</param>
    /// <param name="Updated">Items the import matched by tag and revised.</param>
    /// <param name="SkippedWithoutTag">The titles of entries that named no tag.</param>
    /// <param name="AmbiguousTags">Tags that more than one existing item carries.</param>
    /// <param name="UnresolvedDependencies">The <c>after:</c> values that named nothing, not stored.</param>
    /// <param name="Scheduled">Every window the import set or moved, as <c>RoadmapItemScheduled</c>.</param>
    /// <param name="Relengthened">Items no entry named whose effort-placed window the gathered effort
    /// re-lengthened — the start kept, the end recomputed.</param>
    public sealed record Response(
        IReadOnlyList<RoadmapItemDto> Created,
        IReadOnlyList<RoadmapItemDto> Updated,
        IReadOnlyList<string> SkippedWithoutTag,
        IReadOnlyList<AmbiguousPlanTagDto> AmbiguousTags,
        IReadOnlyList<UnresolvedPlanDependencyDto> UnresolvedDependencies,
        IReadOnlyList<RoadmapItemScheduledDto> Scheduled,
        IReadOnlyList<RoadmapItemDto> Relengthened);
}
