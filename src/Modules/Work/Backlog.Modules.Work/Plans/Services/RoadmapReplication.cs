using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The published <see cref="IRoadmapReplication"/> port: the plan and the pace as two whole
/// documents, last write wins on each one's own stamp; an equal stamp is an echo and an older
/// one is refused, both writing nothing. Whether a copy reads as its document is the store's question.
/// </summary>
/// <remarks>
/// Decision: local ADR 0088. <see cref="Changed"/> forwards a plan a command saved here
/// (<see cref="ForwardPlanChangeToSync"/>) and a pace change. A pulled plan is written verbatim, never
/// through the <see cref="Domain.RoadmapPlan"/>, so it raises no <see cref="Domain.PlanChanged"/> and is
/// never pushed back; the screens hear it through the <see cref="PlanChangeNotice"/>. The pace notice a
/// pulled pace raises is silenced for this port's listeners alone by an async-local depth counter, as
/// <c>TaskChangeNotice</c> does.
/// </remarks>
internal sealed class RoadmapReplication : IRoadmapReplication
{
    private readonly Dictionary<RoadmapReplicaDocument, IRoadmapReplicaStore> _stores;
    private readonly PlanChangeNotice _notice;
    private readonly RoadmapPlanGate? _gate;
    private readonly AsyncLocal<int> _applying = new();

    /// <param name="stores">Whichever documents this host keeps. One missing is a
    /// head that keeps no such document, and a copy of it reads as
    /// unreadable.</param>
    /// <param name="notice">The plan's change notice — what the roadmap redraws on, raised here
    /// for a copy taken.</param>
    /// <param name="pace">The pace settings, for their change notice only. Optional:
    /// a host without a pace file has no pace change to hear.</param>
    /// <param name="gate">The plan's one-writer gate. A pulled plan is written only while
    /// no plan writer of this process holds it. Optional, for a host — or a test — with no
    /// plan writer to wait for.</param>
    public RoadmapReplication(
        IEnumerable<IRoadmapReplicaStore> stores,
        PlanChangeNotice notice,
        IPlanningVelocitySettings? pace = null,
        RoadmapPlanGate? gate = null)
    {
        ArgumentNullException.ThrowIfNull(stores);
        ArgumentNullException.ThrowIfNull(notice);

        _stores = [];
        foreach (var store in stores)
        {
            _stores.TryAdd(store.Document, store);
        }

        _notice = notice;
        _gate = gate;
        if (pace is not null) pace.Changed += OnLocalChange;
    }

    public event Action? Changed;

    /// <summary>Tells the sync loop that the plan changed here.</summary>
    public void ForwardLocalChange() => OnLocalChange();

    public async Task<RoadmapReplicaCopyDto?> ReadAsync(
        RoadmapReplicaDocument document,
        CancellationToken cancellationToken = default) =>
        _stores.TryGetValue(document, out var store)
            ? await store.ReadAsync(cancellationToken).ConfigureAwait(false)
            : null;

    public async Task<ReplicaOutcome> ApplyAsync(
        RoadmapReplicaDocument document,
        RoadmapReplicaCopyDto inbound,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inbound);

        if (!_stores.TryGetValue(document, out var store)) return ReplicaOutcome.Unreadable;

        _applying.Value++;
        try
        {
            var outcome = await WriteAsync(document, store, inbound, cancellationToken).ConfigureAwait(false);

            // The roadmap redraws on the plan's own notice. Raised for the pace too:
            // bar lengths are divided by it, and the band reads it on every load. Raised
            // once the gate is let go, so nothing that hears it waits on this pull.
            if (outcome == ReplicaOutcome.Taken) _notice.Raise();

            return outcome;
        }
        finally
        {
            _applying.Value--;
        }
    }

    /// <summary>
    /// The stamp decision and the write, for the plan inside the plan's gate.
    /// </summary>
    /// <remarks>
    /// Inside the gate so a pull never lands between a plan writer's load and save and is saved
    /// over from a stale read. No plan writer reaches this port while holding the gate, so the
    /// wait cannot close a circle.
    /// </remarks>
    private async Task<ReplicaOutcome> WriteAsync(
        RoadmapReplicaDocument document,
        IRoadmapReplicaStore store,
        RoadmapReplicaCopyDto inbound,
        CancellationToken cancellationToken)
    {
        using var held = document == RoadmapReplicaDocument.Plan && _gate is not null
            ? await _gate.EnterAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var local = await store.ReadAsync(cancellationToken).ConfigureAwait(false);

        if (LastWriteWins.Weigh(inbound.UpdatedAt, local?.UpdatedAt) is { } settled) return settled;

        return await store.TryWriteAsync(inbound, cancellationToken).ConfigureAwait(false)
            ? ReplicaOutcome.Taken
            : ReplicaOutcome.Unreadable;
    }

    private void OnLocalChange()
    {
        if (_applying.Value > 0) return;

        Changed?.Invoke();
    }
}
