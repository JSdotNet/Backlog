using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class LinkExistingTaskHandler(IEventTaskTarget tasks, KnowledgeEventEdits edits)
    : ICommandHandler<LinkExistingTask.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(LinkExistingTask.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!Guid.TryParse(command.TaskId?.Trim(), out var parsed) || parsed == Guid.Empty) return EventsErrors.TaskNotInBacklog();

        var normalized = parsed.ToString("D");
        var held = await tasks.LookupAsync([normalized], cancellationToken).ConfigureAwait(false);
        if (!held.ContainsKey(normalized)) return EventsErrors.TaskNotInBacklog();

        return await edits.ChangeAsync(command.Id, e => e.LinkTask(EventTaskLink.Create(normalized, TaskPurpose.Linked)), cancellationToken).ConfigureAwait(false);
    }
}
