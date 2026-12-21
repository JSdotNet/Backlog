using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>RemoveDependency</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Removing one that was never there succeeds.</summary>
public sealed class RemoveDependencyHandler(PlanWrites writes) : ICommandHandler<RemoveDependency.Command, Result>
{
    public Task<Result> Handle(RemoveDependency.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return writes.ChangeAsync(plan => plan.RemoveDependency(command.NodeId, command.DependsOnId), cancellationToken);
    }
}
