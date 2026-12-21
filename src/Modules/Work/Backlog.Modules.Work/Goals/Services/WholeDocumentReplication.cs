using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.SharedKernel.Replication;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The published <see cref="IGoalReplication"/> port: each goal as one whole document, last
/// write wins on each goal's own stamp (local ADRs 0088 §2 and 0097 §8).
/// <para>
/// <b>Two goals may hold one item after a pull.</b> Two desktops that each attached the
/// same task to a different goal offline both keep theirs. The pull leaves both as they
/// arrived; the counting reads the item in both until a person detaches it from one. No
/// rule here picks a winner, because the requirement names none.
/// </para>
/// <para>
/// A pulled copy is written verbatim, never through the <see cref="Domain.Goal"/>, so it raises no
/// <see cref="Domain.GoalChanged"/> and is never pushed back; the screens hear it through the
/// <see cref="GoalChangeNotice"/>. A person's change reaches <see cref="WholeDocumentReplication{TCopy}.Changed"/>
/// through <see cref="ForwardGoalChangeToSync"/> (local ADR 0086 §6).
/// </para>
/// </summary>
internal sealed class GoalReplication(IGoalReplicaStore? store, GoalChangeNotice notice, GoalsGate gate)
    : WholeDocumentReplication<GoalReplicaCopyDto>(store, gate), IGoalReplication
{
    private readonly GoalChangeNotice _notice = notice ?? throw new ArgumentNullException(nameof(notice));

    /// <summary>Tells the sync loop that a goal changed here.</summary>
    public void ForwardLocalChange() => OnLocalChange();

    protected override void AnnouncePulled() => _notice.Raise();
}

/// <summary>The published <see cref="IImpedimentReplication"/> port: each impediment as one
/// whole document, on the terms <see cref="GoalReplication"/> keeps for a goal. Its change signal,
/// <see cref="ImpedimentSaved"/>, reaches both the screens and the sync loop, and is not forwarded
/// while a pulled copy raises it.</summary>
internal sealed class ImpedimentReplication : WholeDocumentReplication<ImpedimentReplicaCopyDto>, IImpedimentReplication
{
    private readonly ImpedimentSaved _saved;

    public ImpedimentReplication(IImpedimentReplicaStore? store, ImpedimentSaved saved, GoalsGate gate)
        : base(store, gate)
    {
        ArgumentNullException.ThrowIfNull(saved);
        _saved = saved;
        _saved.Changed += OnLocalChange;
    }

    protected override void AnnouncePulled() => _saved.Raise();
}

/// <summary>
/// One Goals document kind replicated whole, last write wins on each document's own
/// stamp (local ADRs 0088 §2 and 0097 §8) — the goals' and the impediments' alike. A
/// later copy is written through the store verbatim; an equal or older one writes nothing.
/// Written inside <see cref="GoalsGate"/>, so it cannot land between a command's load and save.
/// </summary>
/// <typeparam name="TCopy">One copy of the document as it travels.</typeparam>
internal abstract class WholeDocumentReplication<TCopy> : IWholeDocumentReplication<TCopy>
    where TCopy : class, IWholeDocumentCopy
{
    private readonly IWholeDocumentReplicaStore<TCopy>? _store;
    private readonly GoalsGate _gate;
    private readonly AsyncLocal<int> _applying = new();

    /// <param name="store">Where this host keeps the documents, or null on a head that keeps
    /// none — then there is nothing to send, and every copy reads as unreadable.</param>
    /// <param name="gate">The gate every Goals command holds while it writes.</param>
    protected WholeDocumentReplication(IWholeDocumentReplicaStore<TCopy>? store, GoalsGate gate)
    {
        ArgumentNullException.ThrowIfNull(gate);

        _store = store;
        _gate = gate;
    }

    /// <summary>A document of this kind changed here, by a person or an agent: the sync loop pushes it.</summary>
    public event Action? Changed;

    public async Task<IReadOnlyList<TCopy>> ReadAllAsync(CancellationToken cancellationToken = default) =>
        _store is null
            ? []
            : await _store.ReadAllAsync(cancellationToken).ConfigureAwait(false);

    public async Task<ReplicaOutcome> ApplyAsync(TCopy inbound, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inbound);

        if (_store is null) return ReplicaOutcome.Unreadable;

        _applying.Value++;
        try
        {
            var outcome = await WriteAsync(_store, inbound, cancellationToken).ConfigureAwait(false);

            // Raised once the gate is let go, so nothing that hears it waits on this pull.
            if (outcome == ReplicaOutcome.Taken) AnnouncePulled();

            return outcome;
        }
        finally
        {
            _applying.Value--;
        }
    }

    private async Task<ReplicaOutcome> WriteAsync(
        IWholeDocumentReplicaStore<TCopy> store,
        TCopy inbound,
        CancellationToken cancellationToken)
    {
        using var held = await _gate.EnterAsync(cancellationToken).ConfigureAwait(false);

        var local = await store.ReadAsync(inbound.Id, cancellationToken).ConfigureAwait(false);

        if (LastWriteWins.Weigh(inbound.UpdatedAt, local?.UpdatedAt) is { } settled) return settled;

        return await store.TryWriteAsync(inbound, cancellationToken).ConfigureAwait(false)
            ? ReplicaOutcome.Taken
            : ReplicaOutcome.Unreadable;
    }

    /// <summary>Tells the screens that a copy was taken; never the sync loop, which sent it.</summary>
    protected abstract void AnnouncePulled();

    /// <summary>Raises <see cref="Changed"/>, unless a pulled copy is being applied on this flow.</summary>
    protected void OnLocalChange()
    {
        if (_applying.Value > 0) return;

        Changed?.Invoke();
    }
}
