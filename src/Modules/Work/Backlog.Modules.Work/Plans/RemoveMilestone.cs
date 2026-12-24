using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>RemoveMilestone</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Every dependency that waited on the milestone goes with it.</summary>
public sealed class RemoveMilestoneHandler(PlanWrites writes) : ICommandHandler<RemoveMilestone.Command, Result>
{
    public Task<Result> Handle(RemoveMilestone.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return writes.ChangeAsync(plan => plan.RemoveMilestone(command.MilestoneId), cancellationToken);
    }
}
