using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>CreateGoal</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The new goal lands
/// last in the person's order, saved under the goals' gate (<see cref="GoalChanges.AddAsync"/>).</summary>
public sealed class CreateGoalHandler(GoalChanges changes, TimeProvider clock)
    : ICommandHandler<CreateGoal.Command, Result<CreateGoal.Response>>
{
    public async Task<Result<CreateGoal.Response>> Handle(CreateGoal.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var created = Goal.Create(new GoalId(Guid.NewGuid()), command.Title, command.Outcome, command.DueDate, clock.GetUtcNow());

        return created switch
        {
            Ok<Goal>(var goal) => await changes.AddAsync(goal, cancellationToken).ConfigureAwait(false) switch
            {
                Ok<GoalDto>(var saved) => new CreateGoal.Response(saved),
                Failure failure => failure,
            },
            Failure failure => failure,
        };
    }
}
