using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// The read side of the goals, beside <see cref="IGoalRepository"/>: each member reads the stored
/// goal documents straight into <see cref="GoalDto"/>, so no Goals query loads a
/// <see cref="Domain.Goal"/>. It writes no goal, begins no transaction of its own and tracks
/// nothing; a query handler takes this port and never the repository (local ADR 0085 §6).
/// </summary>
/// <remarks>
/// What the aggregate works out when it loads a row — a blank outcome read as none, a repeated
/// attachment kept once, <c>0001-01-01</c> read as no due date, a document without its set
/// moment placed by its row's — is written out in the projection, and <c>SqliteGoalReadsTests</c>
/// compares every member with the aggregate read from the same rows.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public interface IGoalReads
{
    /// <summary>Every goal, in the person's order (<see cref="Contracts.Goals.GoalOrder"/>), as
    /// <see cref="IGoalRepository.ListAsync"/> answers it. Tombstones and documents this build
    /// cannot read are not listed. Empty, never null, on a first run.</summary>
    Task<IReadOnlyList<GoalDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>One goal, or null when none has that id, it is tombstoned, or its document does
    /// not read.</summary>
    Task<GoalDto?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}
