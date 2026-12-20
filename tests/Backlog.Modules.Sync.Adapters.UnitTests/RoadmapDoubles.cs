using Backlog.Modules.Work.Adapters.Sync;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// Roadmap's replication port, holding one copy of each document and answering
/// whatever the test set. The sync client never sees past this port (local ADR
/// 0088 §4), so what the roadmap does with a copy is not this project's business —
/// only that it was handed over whole, and how the answer is counted.
/// </summary>
internal sealed class RecordingRoadmapReplication : IRoadmapReplication
{
    public event Action? Changed;

    /// <summary>What <see cref="ReadAsync"/> answers, per document. Absent is a
    /// document this device never saved.</summary>
    public Dictionary<RoadmapReplicaDocument, RoadmapReplicaCopyDto> Held { get; } = [];

    /// <summary>Every copy offered, in order.</summary>
    public List<(RoadmapReplicaDocument Document, RoadmapReplicaCopyDto Copy)> Offered { get; } = [];

    /// <summary>What <see cref="ApplyAsync"/> answers. Taken by default.</summary>
    public ReplicaOutcome Answer { get; set; } = ReplicaOutcome.Taken;

    public void RaiseChanged() => Changed?.Invoke();

    public Task<RoadmapReplicaCopyDto?> ReadAsync(
        RoadmapReplicaDocument document,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Held.TryGetValue(document, out var copy) ? copy : null);

    public Task<ReplicaOutcome> ApplyAsync(
        RoadmapReplicaDocument document,
        RoadmapReplicaCopyDto inbound,
        CancellationToken cancellationToken = default)
    {
        Offered.Add((document, inbound));
        return Task.FromResult(Answer);
    }
}

/// <summary>Roadmap documents the way the desktop writes them onto the feed.</summary>
internal static class RoadmapReplicaChanges
{
    public static TaskChange Plan(string content, DateTimeOffset updatedAt) =>
        RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Plan, content, updatedAt);

    public static TaskChange Pace(string content, DateTimeOffset updatedAt) =>
        RoadmapReplicaDocuments.ToChange(RoadmapReplicaDocument.Pace, content, updatedAt);
}
