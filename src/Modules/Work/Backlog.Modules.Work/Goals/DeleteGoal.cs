using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>DeleteGoal</c> use case, whose request <c>Backlog.Modules.Work.Contracts</c>
/// publishes (local ADR 0085 §6, §7). The goal is tombstoned under the goals' gate
/// (<see cref="GoalChanges.DeleteAsync"/>), so the deletion travels.</summary>
public sealed class DeleteGoalHandler(GoalChanges changes)
    : ICommandHandler<DeleteGoal.Command, Result>
{
    public Task<Result> Handle(DeleteGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.DeleteAsync(command.GoalId, cancellationToken);
    }
}
