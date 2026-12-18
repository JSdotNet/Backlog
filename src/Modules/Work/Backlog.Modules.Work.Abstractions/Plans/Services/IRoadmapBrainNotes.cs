using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>
/// The notes in this device's Brain, as a roadmap item may gather them
/// (local ADR 0053 §3 and §5): a Knowledge Ref written <c>#brain:&lt;path&gt;</c> resolves
/// against them, and gathering by tag reaches every note whose <c>roadmap</c> list names
/// the item's tag. Only the Brain's owner gets notes back; any other reader gets null, so
/// the item's Brain refs read as unresolved for want of a Brain. Read once per gathering.
/// </summary>
public interface IRoadmapBrainNotes
{
    /// <summary>Every note and every chapter of a note this device's Brain indexes,
    /// those naming no <c>roadmap</c> item included — a direct reference resolves
    /// against them too. Null when no Brain is set or its index cannot be read, so a
    /// reader can tell that from a Brain that holds no notes; never throws for
    /// either.</summary>
    Task<IReadOnlyList<RoadmapBrainNote>?> ReadAsync(CancellationToken cancellationToken = default);
}
