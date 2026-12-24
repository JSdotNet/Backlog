using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// The read side of the impediments, beside <see cref="IImpedimentRepository"/>: each member reads
/// the stored impediment documents straight into <see cref="ImpedimentDto"/>, so no Goals query
/// loads an <see cref="Domain.Impediment"/>. It writes nothing, begins no transaction of its own
/// and tracks nothing (local ADR 0085 §6).
/// </summary>
/// <remarks>
/// What the aggregate works out when it loads a row — its state as its last step's, blank names
/// and notes read as none, a repeated held-back item kept once, a version 1 document's tasks — is
/// written out in the projection, and <c>SqliteImpedimentReadsTests</c> compares every member with
/// the aggregate read from the same rows.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public interface IImpedimentReads
{
    /// <summary>Every impediment, in the order they were raised, as
    /// <see cref="IImpedimentRepository.ListAsync"/> answers it. Documents this build cannot read
    /// are not listed.</summary>
    Task<IReadOnlyList<ImpedimentDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>One impediment, or null when none has that id or its document does not read.</summary>
    Task<ImpedimentDto?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
