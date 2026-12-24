using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>EditGoal</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class EditGoalHandler(GoalChanges changes)
    : ICommandHandler<EditGoal.Command, Result<EditGoal.Response>>
{
    public async Task<Result<EditGoal.Response>> Handle(EditGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // One behaviour checks the edit whole, so a refused outcome never leaves a renamed goal.
        var edited = await changes.ChangeAsync(
            command.GoalId,
            (_, goal) => goal.Edit(command) switch
            {
                Ok<Goal>(var next) => Result.Success<IReadOnlyList<Goal>>([next]),
                Failure failure => failure,
            },
            cancellationToken).ConfigureAwait(false);

        return edited switch
        {
            Ok<GoalDto>(var goal) => new EditGoal.Response(goal),
            Failure failure => failure,
        };
    }
}
