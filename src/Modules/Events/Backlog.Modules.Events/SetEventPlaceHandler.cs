using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventPlaceHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventPlace.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventPlace.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => EventInput.ApplyPlace(e, command.Place), cancellationToken);
    }
}
