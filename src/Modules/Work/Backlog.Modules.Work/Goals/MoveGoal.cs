using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>MoveGoal</c> use case, whose request <c>Backlog.Modules.Work.Contracts</c>
/// publishes (local ADR 0085 §6, §7). The goals that take a new rank are saved under the goals'
/// gate (<see cref="GoalChanges.MoveAsync"/>).</summary>
public sealed class MoveGoalHandler(GoalChanges changes)
    : ICommandHandler<MoveGoal.Command, Result>
{
    public Task<Result> Handle(MoveGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.MoveAsync(command.GoalId, command.ToIndex, cancellationToken);
    }
}
