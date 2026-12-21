using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>AttachToGoal</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Which goal holds an
/// item is <see cref="GoalAssignment"/>'s to decide, over every goal; the goal an item moves from
/// is saved in the same change.</summary>
public sealed class AttachToGoalHandler(GoalChanges changes, TimeProvider clock)
    : ICommandHandler<AttachToGoal.Command, Result<AttachToGoal.Response>>
{
    public async Task<Result<AttachToGoal.Response>> Handle(AttachToGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return GoalAssignment.AttachmentOf(command.Item, DateOnly.FromDateTime(clock.GetLocalNow().DateTime)) switch
        {
            Ok<GoalAttachment>(var item) => await AttachAsync(item).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<AttachToGoal.Response>> AttachAsync(GoalAttachment item) =>
            await changes.ChangeAsync(
                command.GoalId,
                (all, goal) => GoalAssignment.Assign(all, goal, item, command.MoveFromOtherGoal) switch
                {
                    Ok<GoalAssigned>(var assigned) => Result.Success<IReadOnlyList<Goal>>(
                        assigned.MovedFrom is { } movedFrom ? [movedFrom, assigned.Target] : [assigned.Target]),
                    Failure failure => failure,
                },
                cancellationToken).ConfigureAwait(false) switch
            {
                Ok<GoalDto>(var goal) => new AttachToGoal.Response(goal),
                Failure failure => failure,
            };
    }
}
