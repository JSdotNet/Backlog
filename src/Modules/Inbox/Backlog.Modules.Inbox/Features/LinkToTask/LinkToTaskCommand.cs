using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.LinkToTask;

/// <summary>Records that an item is already a task the backlog has — "Link to
/// task…" — so it leaves the queue routed to that task and no new one is made.</summary>
public sealed record LinkToTaskCommand(Guid Id, Guid TaskId);

/// <summary>
/// The Inbox side only: the task is not rewritten, since its source is fixed when it is made. With the task
/// port, a task gone or archived is refused and the routing records the task's own repositories; a host
/// without the port takes the id as given and records the item's repositories.
/// </summary>
public sealed class LinkToTaskCommandHandler(
    IInboxItemRepository items,
    TimeProvider clock,
    IInboxTaskReferences? taskReferences = null)
    : ICommandHandler<LinkToTaskCommand, Result>
{
    public async Task<Result> Handle(LinkToTaskCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure(InboxErrors.ItemNotFound);

        // The item and the home it goes to are one change set (local ADR 0086 §7).
        using var change = TriageChangeSet.Begin(item.Title);

        IReadOnlyList<string> repoIds = [.. item.RepoIds];

        if (taskReferences is not null)
        {
            var tasks = await taskReferences.AllTasksAsync(cancellationToken).ConfigureAwait(false);
            if (tasks.FirstOrDefault(task => task.Id == command.TaskId) is not { } task) return Result.Failure(InboxErrors.TaskNotFound);

            repoIds = [.. task.RepoIds];
        }

        try
        {
            var refused = item.LinkToTask(command.TaskId, repoIds, clock.GetUtcNow()).AsInvalidTransition();
            if (refused is Failure) return refused;
        }
        catch (ArgumentException)
        {
            return Result.Failure(InboxErrors.TaskNotFound);
        }

        await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }
}
