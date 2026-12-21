using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>ReorderTasks</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class ReorderTasksHandler(ITaskRepository entries)
    : ICommandHandler<ReorderTasks.Command, Result>
{
    public Task<Result> Handle(ReorderTasks.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result> HandleCore(ReorderTasks.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The list is whole aggregates, so it is all a drag needs to read: the
        // entries that moved are re-ranked from it and written back together, as
        // one write, rather than fetched again one by one. An id the list does
        // not have — gone, or tombstoned — is skipped. Each position is compared
        // with the rank as it was read, not as this loop has left it, so an id
        // sent twice ends where it did before the list was read whole.
        var current = (await entries.ListAsync(cancellationToken)).ToDictionary(entry => entry.Id);
        var rankAsRead = current.ToDictionary(pair => pair.Key, pair => pair.Value.Order);
        var moved = new List<TaskItem>();

        for (var index = 0; index < command.IdsInOrder.Count; index++)
        {
            var id = command.IdsInOrder[index];
            if (!current.TryGetValue(id, out var entry) || rankAsRead[id] == index) continue;

            entry.SetOrder(index);
            if (!moved.Contains(entry)) moved.Add(entry);
        }

        if (moved.Count > 0) await entries.SaveManyAsync(moved, cancellationToken);
        return Result.Success();
    }
}
