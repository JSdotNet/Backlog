using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>
/// What a roadmap item has gathered, and the effort registered against it, summed as
/// arithmetic; nothing infers a number for work that carries none. Answered by an adapter
/// that sees both the tasks and the devbook folders, a join a screen may not make.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#roadmap-item-gathering</remarks>
public interface IRoadmapItemRollup
{
    /// <summary>
    /// Gathers the backlog entries and devbook chapters this item reaches — its
    /// direct links and everything carrying its tag — and rolls up their effort.
    /// </summary>
    Task<RoadmapItemRollupDto> GatherAsync(RoadmapItemDto item, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same gathering for every item of a plan at once, keyed by item id, in one read
    /// of the backlog and one of the knowledge graph rather than one per bar. Every item is
    /// present; one that gathered nothing answers <see cref="RoadmapItemRollupDto.Empty"/>.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, RoadmapItemRollupDto>> GatherPlanAsync(
        RoadmapPlanDto plan,
        CancellationToken cancellationToken = default);
}
