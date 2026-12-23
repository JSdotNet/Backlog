using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>UpdateMilestone</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Every field is applied at once.</summary>
public sealed class UpdateMilestoneHandler(PlanWrites writes)
    : ICommandHandler<UpdateMilestone.Command, Result<UpdateMilestone.Response>>
{
    public async Task<Result<UpdateMilestone.Response>> Handle(UpdateMilestone.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.UpdateMilestone(command.MilestoneId, command), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Milestone>(var milestone) => new UpdateMilestone.Response(milestone.ToDto()),
            Failure failure => failure,
        };
    }
}
