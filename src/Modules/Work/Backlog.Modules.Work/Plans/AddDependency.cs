using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>AddDependency</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). A refused dependency leaves the stored plan as it was.</summary>
public sealed class AddDependencyHandler(PlanWrites writes) : ICommandHandler<AddDependency.Command, Result>
{
    public Task<Result> Handle(AddDependency.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return writes.ChangeAsync(plan => plan.AddDependency(command.NodeId, command.DependsOnId), cancellationToken);
    }
}
