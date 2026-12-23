using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>Into Harvested, the harvest task is completed after the save and before the read, so the move
/// holds whatever Tasks answers and the event reads its task as Done. The policy is best effort: a completion
/// that fails is not the move's failure.</summary>
public sealed class MoveKnowledgeEventHandler(KnowledgeEventEdits edits, HarvestTaskPolicy harvest)
    : ICommandHandler<MoveKnowledgeEvent.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(MoveKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return edits.ChangeAsync(command.Id, e => e.MoveTo(command.Target), cancellationToken,
            command.Target == KnowledgeEventState.Harvested ? e => harvest.OnHarvestedAsync(e, cancellationToken) : null);
    }
}
