using Backlog.Modules.Work.Tasks.Domain;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// Local-first persistence for <see cref="TaskItem"/> aggregates. One local
/// store holds them whole; the task's content is markdown text inside the
/// aggregate rather than a document the store has to parse.
/// <para>
/// No delete member: deleting is <see cref="TaskItem.MarkDeleted"/> and a <see cref="SaveAsync"/>.
/// Only <see cref="GetIncludingDeletedAsync"/> and <see cref="ListChangedSinceAsync"/> see a tombstone.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#tombstone</remarks>
public interface ITaskRepository
{
    /// <summary>Creates or updates a task.
    /// <para>
    /// Applies only while the store still holds <see cref="TaskItem.LoadedUpdatedAt"/>; a task
    /// with no loaded stamp is written unconditionally. On success the loaded stamp moves to
    /// what it saved, so the same instance can be saved again.
    /// </para>
    /// <para>
    /// The store tracks the task once it is written (<c>UnitOfWork.Track</c>), so the command hands
    /// on the events it raised.
    /// </para></summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused</remarks>
    /// <exception cref="StaleTaskWriteException">The store holds a later version.</exception>
    Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or updates several tasks as one write — a drag that re-ranks a
    /// dozen rows is one change, not a dozen.
    /// <para>
    /// Implemented by default as one <see cref="SaveAsync"/> per task, so an
    /// in-memory store needs nothing new; a store that can write them together
    /// overrides it.
    /// </para>
    /// </summary>
    async Task SaveManyAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tasks);

        foreach (var task in tasks)
        {
            await SaveAsync(task, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Loads a full aggregate, or null if there is no task with that id —
    /// including when the row is there but tombstoned, because a deleted task is
    /// gone as far as every read is concerned.</summary>
    Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The one read that sees a tombstone: the same aggregate as
    /// <see cref="GetAsync"/>, and the row it hides as well.
    /// <para>
    /// For the replica merge alone, which must tell "deleted here" from "never seen here";
    /// every other caller uses <see cref="GetAsync"/>, which hides a tombstone.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#tombstone (local ADR 0087)</remarks>
    Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every live task, in rank order: hand-ranked order first, then
    /// newest-first for the tasks nobody has ranked. Tombstoned tasks are not
    /// listed.
    /// </summary>
    Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// How many live tasks there are — the length <see cref="ListAsync"/> would
    /// answer with. Tombstoned tasks are not counted.
    /// Implemented by default over <see cref="ListAsync"/>; a store that can count without reading every row overrides it.
    /// </summary>
    async Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        (await ListAsync(cancellationToken).ConfigureAwait(false)).Count;

    /// <summary>
    /// Every tombstone — the tasks <see cref="ListAsync"/> hides and nothing else.
    /// For the connector settings page's Restore deleted tasks alone.
    /// <para>
    /// Implemented by default over <see cref="ListChangedSinceAsync"/> from the
    /// beginning of time; a store that can filter on the deletion stamp overrides it.
    /// </para>
    /// </summary>
    async Task<IReadOnlyList<TaskItem>> ListDeletedAsync(CancellationToken cancellationToken = default) =>
        [.. (await ListChangedSinceAsync(DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false))
            .Where(task => task.DeletedAt is not null)];

    /// <summary>
    /// Every task whose <see cref="TaskItem.UpdatedAt"/> is strictly later than
    /// <paramref name="since"/>, oldest first — <b>tombstones included</b>. The sync read.
    /// Ascending, so a run that stops half way leaves a true watermark.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#tombstone</remarks>
    /// <param name="since">The exclusive lower bound — the caller's watermark.</param>
    Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default);
}
