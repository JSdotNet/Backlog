using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Work.Abstractions.Plans.Services;

/// <summary>The two roadmap documents that travel between a person's devices
/// (local ADR 0088 §4 and §5): the whole plan, and the pace it is drawn at. Two rather than
/// one, so a pace changed on one PC and a plan edited on another both
/// survive.</summary>
public enum RoadmapReplicaDocument
{
    Plan,
    Pace,
}

/// <summary>
/// The port the sync client hands the replicated roadmap documents to, and reads them
/// from. The client carries a document's text and stamp and never looks inside; which
/// copy wins, and whether a copy reads at all, is decided here.
/// </summary>
/// <remarks>Decision: local ADR 0088</remarks>
public interface IRoadmapReplication
{
    /// <summary>
    /// Raised after the plan or the pace was written on this machine, so a sync loop can
    /// push it within seconds; may arrive on any thread. Never for a copy
    /// <see cref="ApplyAsync"/> took, or every received cycle would start another.
    /// </summary>
    event Action? Changed;

    /// <summary>The document as this device holds it, or <c>null</c> when it was
    /// never saved here — so a device that never planned has nothing to send,
    /// and never replaces another device's plan with an empty one.</summary>
    Task<RoadmapReplicaCopyDto?> ReadAsync(
        RoadmapReplicaDocument document,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Offers a copy that arrived from another device. A later stamp is taken
    /// whole — the stored text replaced verbatim, with the inbound stamp rather
    /// than this machine's clock — and the roadmap redraws. An equal stamp is an
    /// echo and an older one is refused; neither writes anything. A copy that does
    /// not read as the document it claims to be leaves the local one as it was.
    /// </summary>
    Task<ReplicaOutcome> ApplyAsync(
        RoadmapReplicaDocument document,
        RoadmapReplicaCopyDto inbound,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Brings the plan and the pace up to date with the person's other devices before the
/// roadmap first reads them (local ADR 0088 §4). The host answers it over its sync loop
/// and bounds the wait; a host that does not replicate registers none.
/// </summary>
public interface IRoadmapCatchUp
{
    /// <summary>Completes once this device has pulled, or has given up waiting
    /// for a pull. Never throws for a failed pull: the roadmap draws what it has
    /// either way.</summary>
    Task CatchUpAsync(CancellationToken cancellationToken = default);
}
