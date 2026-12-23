using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventTicketHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventTicket.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventTicket.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.SetTicket(command.Ticket), cancellationToken);
    }
}
