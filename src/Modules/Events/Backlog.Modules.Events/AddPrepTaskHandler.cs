using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class AddPrepTaskHandler(IKnowledgeEventRepository events, IEventTaskTarget tasks, KnowledgeEventEdits edits)
    : ICommandHandler<AddPrepTask.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(AddPrepTask.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var trimmed = command.Title?.Trim() ?? string.Empty;
        if (trimmed.Length == 0) return EventsErrors.PrepTaskTitleMissing();

        // Loaded first, so a task is never filed for an event that is not there.
        if (await events.GetAsync(command.Id, cancellationToken).ConfigureAwait(false) is null)
            return EventsErrors.KnowledgeEventNotFound(command.Id);

        // The title alone: the task never names the event (ADR 0101 §3).
        var filed = await tasks.FileAsync(trimmed, cancellationToken).ConfigureAwait(false);
        return filed switch
        {
            // Loaded again: filing waits on Tasks, and a change saved elsewhere meanwhile is kept.
            Ok<string>(var taskId) => await edits.ChangeAsync(command.Id, e => e.LinkTask(EventTaskLink.Create(taskId, TaskPurpose.Prep)), cancellationToken).ConfigureAwait(false),
            Failure failure => failure,
        };
    }
}
