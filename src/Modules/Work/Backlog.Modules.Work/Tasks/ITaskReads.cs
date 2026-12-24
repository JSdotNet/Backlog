using Backlog.Modules.Work.Contracts.Tasks;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// The read side of the tasks, beside <see cref="ITaskRepository"/>: each member selects the columns
/// one Tasks query answers straight into that query's response, so no query loads a
/// <see cref="Domain.TaskItem"/>. It writes no task, begins no transaction of its own and tracks
/// nothing; a query handler takes this port and never the repository (local ADR 0085 §6).
/// </summary>
/// <remarks>
/// A value the aggregate works out when it loads a row — a trimmed area, the sub-item counts, the
/// dependency list cleaned of blanks — is written out in the projection, and
/// <c>SqliteTaskReadsTests</c> compares every member with the aggregate read from the same row. A
/// member reads only the columns it answers, so a row hand-edited into a shape the aggregate refuses
/// fails <see cref="ListAsync"/> and <see cref="GetAsync"/> as it failed the repository, while the
/// narrower reads fail only on a column they read.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public interface ITaskReads
{
    /// <summary>Every live task as <see cref="TaskView"/>, in the rank order
    /// <see cref="ITaskRepository.ListAsync"/> answers: hand-ranked first, then newest first.
    /// Tombstones are not listed. <c>ListTasks</c>' answer.</summary>
    Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>One live task as <see cref="TaskView"/>, or null when there is none with that id
    /// or it is tombstoned. <c>GetTask</c>'s answer.</summary>
    Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The version the store holds of one live task — the stamp a conditional save
    /// compares (<see cref="Domain.TaskItem.LoadedUpdatedAt"/>) — or null when there is no such
    /// task, or its stamp would not write back as the same text. <c>GetTaskVersion</c>'s answer.</summary>
    Task<DateTimeOffset?> GetVersionAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>How many live tasks there are. <c>CountTasks</c>' answer.</summary>
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>Every live task as the row <c>ListDisconnectedSources</c> groups, in rank order.</summary>
    Task<IReadOnlyList<ListDisconnectedSources.Row>> ListLinkedAsync(CancellationToken cancellationToken = default);

    /// <summary>Every tombstone that names a source, as the row <c>ListDeletedLinkedSources</c>
    /// groups, oldest deletion first.</summary>
    Task<IReadOnlyList<ListDeletedLinkedSources.Row>> ListDeletedLinkedAsync(CancellationToken cancellationToken = default);
}
