using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>DetachFromGoal</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class DetachFromGoalHandler(GoalChanges changes)
    : ICommandHandler<DetachFromGoal.Command, Result<DetachFromGoal.Response>>
{
    public async Task<Result<DetachFromGoal.Response>> Handle(DetachFromGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return GoalAssignment.AttachmentOf(command.Item, DateOnly.MinValue) switch
        {
            Ok<GoalAttachment>(var item) => await DetachAsync(item).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<DetachFromGoal.Response>> DetachAsync(GoalAttachment item) =>
            await changes.ChangeAsync(
                command.GoalId,
                (_, goal) => goal.Detach(item) switch
                {
                    Ok<Goal>(var next) => Result.Success<IReadOnlyList<Goal>>([next]),
                    Failure failure => failure,
                },
                cancellationToken).ConfigureAwait(false) switch
            {
                Ok<GoalDto>(var goal) => new DetachFromGoal.Response(goal),
                Failure failure => failure,
            };
    }
}
