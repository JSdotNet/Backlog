using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>GetGoal</c> use case, whose request <c>Backlog.Modules.Work.Contracts</c>
/// publishes (local ADR 0085 §6, §7). It projects one goal through the read port and loads none.</summary>
public sealed class GetGoalHandler(IGoalReads reads)
    : IQueryHandler<GetGoal.Query, Result<GoalDto>>
{
    public async Task<Result<GoalDto>> Handle(GetGoal.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await reads.GetAsync(query.GoalId, cancellationToken).ConfigureAwait(false) is { } goal
            ? goal
            : GoalsErrors.GoalNotFound(query.GoalId);
    }
}
