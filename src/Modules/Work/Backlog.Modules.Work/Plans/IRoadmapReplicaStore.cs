using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// Where one replicated roadmap document is kept, read and written as stored text
/// rather than as the aggregate (local ADR 0088 §4), and which says whether a copy reads
/// as that document before anything is written. An internal port the host registers.
/// </summary>
/// <remarks>Text, so a copy from another device is stored verbatim and a newer build's
/// fields survive.</remarks>
public interface IRoadmapReplicaStore
{
    /// <summary>Which document this store holds.</summary>
    RoadmapReplicaDocument Document { get; }

    /// <summary>The stored document and its stamp, or <c>null</c> when nothing was
    /// ever saved.</summary>
    Task<RoadmapReplicaCopyDto?> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Replaces the stored document with <paramref name="copy"/>'s text,
    /// verbatim, at <paramref name="copy"/>'s stamp. Answers <c>false</c> and writes
    /// nothing when the text does not read as this document.</summary>
    Task<bool> TryWriteAsync(RoadmapReplicaCopyDto copy, CancellationToken cancellationToken = default);
}
