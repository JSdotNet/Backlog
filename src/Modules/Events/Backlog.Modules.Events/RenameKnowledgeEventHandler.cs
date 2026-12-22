using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class RenameKnowledgeEventHandler(KnowledgeEventEdits edits)
    : ICommandHandler<RenameKnowledgeEvent.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(RenameKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.Rename(command.Title), cancellationToken);
    }
}
