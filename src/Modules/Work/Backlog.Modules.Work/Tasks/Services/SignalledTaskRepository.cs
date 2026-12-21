using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The module's <see cref="ITaskRepository"/> over the store a host composes: every read and write is the store's, and
/// <see cref="ITaskChangeSignal.Raise"/> follows each write once it landed — the module raising its own signal after the
/// save, as <c>ImpedimentChanges</c> does, and never the storage adapter (local ADR 0085 §8). Every head registers its store
/// behind this, so every task write on the machine, the sync merge's and an undo's included, is announced; the merge's
/// <see cref="ITaskChangeSignal.Suppress"/> scope silences its own.
/// </summary>
public sealed class SignalledTaskRepository(ITaskRepository store, ITaskChangeSignal? changes = null) : ITaskRepository
{
    private readonly ITaskRepository _store = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>The store this announces the writes of, for a host or test that needs the store's own members.</summary>
    public ITaskRepository Store => _store;

    public async Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        await _store.SaveAsync(task, cancellationToken).ConfigureAwait(false);

        changes?.Raise();
    }

    /// <summary>One write, so one signal: a listener reloading on it reloads once for a drag rather than once per row
    /// it moved. Nothing to write announces nothing.</summary>
    public async Task SaveManyAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (tasks.Count == 0) return;

        await _store.SaveManyAsync(tasks, cancellationToken).ConfigureAwait(false);

        changes?.Raise();
    }

    public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        _store.GetAsync(id, cancellationToken);

    public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
        _store.GetIncludingDeletedAsync(id, cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
        _store.ListAsync(cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        _store.CountAsync(cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListDeletedAsync(CancellationToken cancellationToken = default) =>
        _store.ListDeletedAsync(cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
        _store.ListChangedSinceAsync(since, cancellationToken);
}
