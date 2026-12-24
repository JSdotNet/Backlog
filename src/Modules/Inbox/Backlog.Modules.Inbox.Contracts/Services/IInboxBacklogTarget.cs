using Backlog.Modules.Inbox.Contracts.DataTransferObjects;

namespace Backlog.Modules.Inbox.Contracts.Services;

/// <summary>
/// The Work context, as the Inbox is allowed to see it: turns a routed item into entries and says which it made.
/// A port answered in <c>src/Infrastructure</c>, never a reference to Tasks (.devbook/domain/inbox/dependencies.md#notes);
/// the adapter alone knows the entry text grammar, so this port is phrased in facts.
/// </summary>
public interface IInboxBacklogTarget
{
    /// <summary>One entry per repository in the request — or exactly one
    /// untargeted entry when it names none — each stamped with the item's id as
    /// its source. The ids come back in the same order as the repositories.
    /// A refusal comes back as Work gave it. The entries made before it are the
    /// caller's to roll back, with its unit of work (local ADR 0086 §5).</summary>
    Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(InboxRouteRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>A batch of items as one plan import under the batch's shared plan tag, each entry stamped with its
    /// own item (.devbook/domain/inbox/requirements.md#route-a-batch-to-tasks). An item whose notes would split or merge
    /// the document, or whose repository the workspace does not know, comes back refused; the rest go whole or not
    /// at all (<see cref="InboxBatchTargetResultDto.DocumentRefused"/>), and with every item refused Tasks is not asked.
    /// Imported items come back in request order, each with its own task ids; no repository is registered.</summary>
    Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(
        InboxBatchRouteRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Undoing "Move to backlog": deletes the entries a route made, named by
    /// <paramref name="taskIds"/> — all of them or none. Refused with
    /// <see cref="InboxErrors.UndoTaskStarted"/>, naming the first one in the
    /// list, when any of them is past draft or ready: someone has started
    /// it, and deleting started work is not what an undo is for. An id the
    /// backlog does not have is skipped, since it is already what the undo asks.
    /// </summary>
    Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="DeleteRoutedTasksAsync(IReadOnlyList{Guid}, CancellationToken)"/>
    /// for a route that may have made its entries Done. With
    /// <paramref name="madeDone"/> — undoing Done now, whose one entry was born
    /// Done and ticked — Done is what the route made and is deleted too; archived
    /// still refuses. A target that never makes a Done entry answers the plain
    /// delete.
    /// </summary>
    Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, bool madeDone, CancellationToken cancellationToken = default) =>
        DeleteRoutedTasksAsync(taskIds, cancellationToken);
}
