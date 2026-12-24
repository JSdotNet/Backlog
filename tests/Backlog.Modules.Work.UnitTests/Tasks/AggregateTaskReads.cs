using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// The read port answered from a store that holds aggregates, for a test whose store is an
/// in-memory <see cref="ITaskRepository"/>: each read loads the tasks and projects them the way a
/// command answers one. <c>SqliteTaskReadsTests</c> proves the real port answers what this does
/// from the same rows.
/// </summary>
internal sealed class AggregateTaskReads(ITaskRepository repository) : ITaskReads
{
    public async Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) =>
        [.. (await repository.ListAsync(cancellationToken)).Select(task => task.ToView())];

    public async Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await repository.GetAsync(id, cancellationToken))?.ToView();

    public async Task<DateTimeOffset?> GetVersionAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await repository.GetAsync(id, cancellationToken))?.LoadedUpdatedAt;

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        repository.CountAsync(cancellationToken);

    public async Task<IReadOnlyList<ListDisconnectedSources.Row>> ListLinkedAsync(CancellationToken cancellationToken = default) =>
        [.. (await repository.ListAsync(cancellationToken))
            .Select(task => new ListDisconnectedSources.Row(task.Id, task.Status, task.SourceRef, task.UpdatedAt, [.. task.DependsOn]))];

    public async Task<IReadOnlyList<ListDeletedLinkedSources.Row>> ListDeletedLinkedAsync(CancellationToken cancellationToken = default) =>
        [.. (await repository.ListDeletedAsync(cancellationToken))
            .Where(task => task.SourceRef is not null)
            .Select(task => new ListDeletedLinkedSources.Row(task.SourceRef!, task.UpdatedAt))];
}
