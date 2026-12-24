using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SkipKnowledgeEventHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SkipKnowledgeEvent.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SkipKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.Skip(command.Reason), cancellationToken);
    }
}
