using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Features.SetGoal;

/// <summary>Sets a new goal (<c>.devbook/domain/work/features.goals.md#setting-a-goal</c>).</summary>
public sealed record CreateGoalCommand(SetGoalRequest Request);

/// <summary>Replaces a goal's title, outcome and due date.</summary>
public sealed record EditGoalCommand(Guid GoalId, SetGoalRequest Request);

/// <summary>Deletes a goal and its attachments; the work it held is unchanged
/// (<c>.devbook/domain/work/requirements.goals.md#requirement-deleting-a-goal-leaves-its-work-unchanged</c>).</summary>
public sealed record DeleteGoalCommand(Guid GoalId);

/// <summary>Puts a goal at <paramref name="ToIndex"/> in the person's order, counted among
/// every goal as the list gives them; nothing it holds changes.</summary>
public sealed record MoveGoalCommand(Guid GoalId, int ToIndex);

public sealed class SetGoalCommandHandler(GoalChanges changes, TimeProvider clock)
    : ICommandHandler<CreateGoalCommand, Result<GoalDto>>,
      ICommandHandler<EditGoalCommand, Result<GoalDto>>,
      ICommandHandler<DeleteGoalCommand, Result>,
      ICommandHandler<MoveGoalCommand, Result>
{
    public async Task<Result<GoalDto>> Handle(CreateGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Request);

        var created = Goal.Create(
            new GoalId(Guid.NewGuid()),
            command.Request.Title,
            command.Request.Outcome,
            command.Request.DueDate,
            clock.GetUtcNow());

        return created switch
        {
            Ok<Goal>(var goal) => await changes.AddAsync(goal, cancellationToken).ConfigureAwait(false),
            Failure failure => failure,
        };
    }

    public Task<Result<GoalDto>> Handle(EditGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Request);

        // One behaviour checks the edit whole, so a refused outcome never leaves a renamed goal.
        return changes.ChangeAsync(
            command.GoalId,
            (_, goal) => goal.Edit(command.Request.Title, command.Request.Outcome, command.Request.DueDate) switch
            {
                Ok<Goal>(var edited) => Result.Success<IReadOnlyList<Goal>>([edited]),
                Failure failure => failure,
            },
            cancellationToken);
    }

    public Task<Result> Handle(DeleteGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.DeleteAsync(command.GoalId, cancellationToken);
    }

    public Task<Result> Handle(MoveGoalCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return changes.MoveAsync(command.GoalId, command.ToIndex, cancellationToken);
    }
}
