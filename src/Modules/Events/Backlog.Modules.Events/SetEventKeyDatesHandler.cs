using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventKeyDatesHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventKeyDates.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventKeyDates.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.KeyDates);

        return edits.ChangeAsync(command.Id, e => EventInput.ApplyKeyDates(e, command.KeyDates), cancellationToken);
    }
}
