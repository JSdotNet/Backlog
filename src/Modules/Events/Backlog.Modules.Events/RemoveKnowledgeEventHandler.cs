using Backlog.Modules.Events.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class RemoveKnowledgeEventHandler(IKnowledgeEventRepository events)
    : ICommandHandler<RemoveKnowledgeEvent.Command, Result>
{
    public async Task<Result> Handle(RemoveKnowledgeEvent.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await events.GetAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } found)
            return Result.Failure(EventsErrors.KnowledgeEventNotFound(command.Id));

        var removed = found.Remove();
        if (removed is Failure) return removed;

        await events.SaveAsync(found, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
