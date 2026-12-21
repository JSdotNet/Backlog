using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class SetEventVerdictHandler(KnowledgeEventEdits edits)
    : ICommandHandler<SetEventVerdict.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(SetEventVerdict.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.SetVerdict(command.Verdict), cancellationToken);
    }
}
