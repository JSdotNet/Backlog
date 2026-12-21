using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;

namespace Backlog.Modules.Work.UnitTests.Goals;

/// <summary>
/// The goals' read port answered from a store that holds aggregates, for a test whose store is an
/// in-memory <see cref="IGoalRepository"/>: each read loads the goals and projects them the way a
/// command answers one. <c>SqliteGoalReadsTests</c> proves the real port answers what this does
/// from the same rows.
/// </summary>
internal sealed class AggregateGoalReads(IGoalRepository repository) : IGoalReads
{
    public async Task<IReadOnlyList<GoalDto>> ListAsync(CancellationToken cancellationToken = default) =>
        [.. (await repository.ListAsync(cancellationToken)).Select(goal => goal.ToDto())];

    public async Task<GoalDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await repository.GetAsync(new GoalId(id), cancellationToken))?.ToDto();
}

/// <summary>As <see cref="AggregateGoalReads"/>, for the impediments; <c>SqliteImpedimentReadsTests</c>
/// proves the real port answers alike.</summary>
internal sealed class AggregateImpedimentReads(IImpedimentRepository repository) : IImpedimentReads
{
    public async Task<IReadOnlyList<ImpedimentDto>> ListAsync(CancellationToken cancellationToken = default) =>
        [.. (await repository.ListAsync(cancellationToken)).Select(impediment => impediment.ToDto())];

    public async Task<ImpedimentDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await repository.GetAsync(id, cancellationToken))?.ToDto();
}
