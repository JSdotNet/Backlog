using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Inbox.Abstractions.Services;

/// <summary>
/// The Work context, as the Inbox is allowed to see it: a place that turns a
/// routed item into entries and says which entries it made.
/// <para>
/// A port declared here and answered in <c>src/Infrastructure</c>, never a
/// reference to Tasks. The Inbox is upstream of Tasks on the context map and
/// the boundary tests forbid one module's UI consuming another module's
/// published surface — so the join lives in an adapter that may see both, the
/// same arrangement the roadmap's cross-context joins already use. The adapter
/// is also the only thing that knows the entry text grammar; this port is
/// phrased in facts.
/// </para>
/// </summary>
public interface IInboxBacklogTarget
{
    /// <summary>One entry per repository in the request — or exactly one
    /// untargeted entry when it names none — each stamped with the item's id as
    /// its source. The ids come back in the same order as the repositories.
    /// A failure leaves the item unrouted; the entries created before the
    /// failure are named in the error so nothing is silently orphaned.</summary>
    Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(InboxRouteRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>A batch of items as one plan import: the entries
    /// <see cref="CreateTasksAsync"/> would make for each item, all under the
    /// batch's shared plan tag and each stamped with its own item as its source.
    /// <para>
    /// Decided per item first, by the one side that knows the grammar: an item
    /// whose notes would split or merge the document, or that names a repository
    /// the workspace does not know, is left out and comes back refused with its
    /// reason. The rest go as one document, and that part is all or nothing —
    /// Tasks takes it whole or refuses it, and its refusal comes back as
    /// <see cref="InboxBatchTargetResultDto.DocumentRefused"/> with no entry
    /// made. With every item refused, Tasks is not asked at all.
    /// </para>
    /// <para>
    /// Imported items come back in the order of the request, each carrying only
    /// its own task ids in the order of its repositories. No repository is ever
    /// registered by a batch.
    /// </para></summary>
    Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(
        InboxBatchRouteRequestDto request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Undoing "Move to backlog": deletes the entries a route made, named by
    /// <paramref name="taskIds"/> — all of them or none. Refused with
    /// <see cref="InboxErrors.UndoTaskStarted"/>, naming the first one in the
    /// list, when any of them is no longer a draft or ready: someone has started
    /// it, and deleting started work is not what an undo is for. An id the
    /// backlog no longer has is skipped, since it is already what the undo asks.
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
