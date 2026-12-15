using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.DomainModels;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Features.AttachWork;

/// <summary>Attaches a plan, a task or a pull request to a goal
/// (<c>.devbook/domain/work/features.goals.md#attaching-work-to-a-goal</c>). One another goal
/// holds is refused unless <paramref name="MoveFromOtherGoal"/> is set.</summary>
public sealed record AttachToGoalCommand(Guid GoalId, GoalItemDto Item, bool MoveFromOtherGoal = false);

/// <summary>Detaches an item from a goal; nothing on the item changes. One the goal does not
/// hold is refused as <c>work.goal.detach-of-nothing-changes-nothing</c> and writes nothing.</summary>
public sealed record DetachFromGoalCommand(Guid GoalId, GoalItemDto Item);

public sealed class AttachWorkCommandHandler(GoalChanges changes, TimeProvider clock)
    : ICommandHandler<AttachToGoalCommand, Result<GoalDto>>,
      ICommandHandler<DetachFromGoalCommand, Result<GoalDto>>
{
    public Task<Result<GoalDto>> Handle(AttachToGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return AttachmentOf(command.Item, DateOnly.FromDateTime(clock.GetLocalNow().DateTime)) switch
        {
            Ok<GoalAttachment>(var item) => changes.ChangeAsync(
                command.GoalId,
                (all, goal) => GoalAssignment.Assign(all, goal, item, command.MoveFromOtherGoal) switch
                {
                    Ok<Goal?>(var moved) => Result.Success<IReadOnlyList<Goal>>(moved is { } movedFrom ? [movedFrom] : []),
                    Error error => Result.Failure<IReadOnlyList<Goal>>(error),
                    Failure failure => failure,
                },
                cancellationToken),
            Error error => Task.FromResult(Result.Failure<GoalDto>(error)),
            Failure failure => Task.FromResult<Result<GoalDto>>(failure),
        };
    }

    public Task<Result<GoalDto>> Handle(DetachFromGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return AttachmentOf(command.Item, DateOnly.MinValue) switch
        {
            Ok<GoalAttachment>(var item) => changes.ChangeAsync(
                command.GoalId,
                (_, goal) => goal.Detach(item) switch
                {
                    Ok => Result.Success<IReadOnlyList<Goal>>([]),
                    Error error => Result.Failure<IReadOnlyList<Goal>>(error),
                    Failure failure => failure,
                },
                cancellationToken),
            Error error => Task.FromResult(Result.Failure<GoalDto>(error)),
            Failure failure => Task.FromResult<Result<GoalDto>>(failure),
        };
    }

    /// <summary>The attachment a caller's item names.</summary>
    internal static Result<GoalAttachment> AttachmentOf(GoalItemDto? item, DateOnly attachedOn)
    {
        ArgumentNullException.ThrowIfNull(item);
        return GoalAttachment.Of(item.Kind, item.PlanTag, item.TaskId, item.Repository, item.Number, attachedOn);
    }
}
