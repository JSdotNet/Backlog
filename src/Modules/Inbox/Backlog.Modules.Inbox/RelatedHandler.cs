using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Reads the item, every other item, and the backlog's tasks, and hands them to <see cref="RelationFinder"/>
/// (.devbook/domain/inbox/features.md#related-items-and-tasks); decided items are included. The task port is
/// optional; the open tasks it reads are handed back too, as what "Link to task…" offers after the related ones.
/// </summary>
public sealed class RelatedHandler(
    IInboxItemRepository items,
    IInboxTaskReferences? taskReferences = null)
    : IQueryHandler<Related.Query, Result<InboxRelationsDto>>
{
    public async Task<Result<InboxRelationsDto>> Handle(Related.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var item = await items.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return Result.Failure<InboxRelationsDto>(InboxErrors.ItemNotFound);

        var others = await items.ListAsync(cancellationToken).ConfigureAwait(false);
        var tasks = taskReferences is null
            ? []
            : await taskReferences.AllTasksAsync(cancellationToken).ConfigureAwait(false);

        return RelationFinder.Find(item, others, tasks) with
        {
            OpenTasks = [.. tasks.Where(task => task.IsOpen).Select(task => new InboxTaskOptionDto(task.Id, task.Title))],
        };
    }
}
