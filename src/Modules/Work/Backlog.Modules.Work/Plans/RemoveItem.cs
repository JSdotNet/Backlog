using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Plans.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans;

/// <summary>The handler of the <c>RemoveItem</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). Every dependency that pointed at the item goes with it.</summary>
public sealed class RemoveItemHandler(PlanWrites writes) : ICommandHandler<RemoveItem.Command, Result>
{
    public Task<Result> Handle(RemoveItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return writes.ChangeAsync(plan => plan.RemoveItem(command.ItemId), cancellationToken);
    }
}
