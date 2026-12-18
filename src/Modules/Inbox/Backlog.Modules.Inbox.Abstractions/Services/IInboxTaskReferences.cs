using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// The backlog's tasks, as far as an item's text could name one: a title, an issue, a link — read by the batch
/// proposal and by an item's relations. A port, since the Inbox may not see Tasks (.devbook/domain/inbox/dependencies.md#notes).
/// <see cref="OpenTasksAsync"/> answers neither done nor archived, as a dependency is only ever on open work;
/// <see cref="AllTasksAsync"/> answers done tasks too and leaves out only archived ones, as a relation is about what exists.
/// </summary>
public interface IInboxTaskReferences
{
    /// <summary>Every open task, in the backlog's order. Empty when there are none.</summary>
    Task<IReadOnlyList<InboxTaskReferenceDto>> OpenTasksAsync(CancellationToken cancellationToken = default);

    /// <summary>Every task but the archived ones, in the backlog's order, each
    /// saying whether it is still open. Empty when there are none.</summary>
    Task<IReadOnlyList<InboxTaskReferenceDto>> AllTasksAsync(CancellationToken cancellationToken = default);
}
