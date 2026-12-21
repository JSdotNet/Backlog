using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventCostHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventCost.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventCost.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => EventInput.ApplyCost(e, command.Cost), cancellationToken);
    }
}
