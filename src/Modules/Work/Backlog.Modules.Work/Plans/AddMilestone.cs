using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>AddMilestone</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The plan refuses a blank title.</summary>
public sealed class AddMilestoneHandler(PlanWrites writes)
    : ICommandHandler<AddMilestone.Command, Result<AddMilestone.Response>>
{
    public async Task<Result<AddMilestone.Response>> Handle(AddMilestone.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await writes.ChangeAsync(plan => plan.AddMilestone(command), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Milestone>(var milestone) => new AddMilestone.Response(milestone.ToDto()),
            Failure failure => failure,
        };
    }
}
