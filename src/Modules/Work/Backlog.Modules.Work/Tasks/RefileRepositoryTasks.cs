using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of <c>RefileRepositoryTasks</c>, whose request and response <c>Work.Contracts</c> publishes (local ADR 0085 §6, §7). Moves or drops the open tasks and answers how many it changed, for the
/// settings screen's status line, as the rename does.</summary>
public sealed class RefileRepositoryTasksHandler(ITaskRepository entries, TimeProvider time)
    : ICommandHandler<RefileRepositoryTasks.Command, Result<RefileRepositoryTasks.Response>>
{
    public Task<Result<RefileRepositoryTasks.Response>> Handle(RefileRepositoryTasks.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<RefileRepositoryTasks.Response>> HandleCore(RefileRepositoryTasks.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!IsValid(command)) return RefileRepositoryTasks.Command.Invalid;

        var repositoryId = command.RepositoryId.Trim();
        var moveToId = command.MoveToId?.Trim();
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);

        // Snapshotted before the loop saves into the store it read from, as the
        // rename does.
        var stored = (await entries.ListAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var changed = 0;

        foreach (var entry in stored)
        {
            if (entry.DeletedAt is not null || !IsOpen(entry.Status)) continue;
            if (!entry.RepoIds.Any(id => Matches(id, repositoryId))) continue;

            if (command.Drop)
            {
                entry.OverrideStatus(EntryStatus.Archived, today);
            }
            else
            {
                entry.SetRepoIds(entry.RepoIds
                    .Select(id => Matches(id, repositoryId) ? moveToId! : id)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList());
            }

            await entries.SaveAsync(entry, cancellationToken).ConfigureAwait(false);
            changed++;
        }

        return new RefileRepositoryTasks.Response(changed);
    }

    /// <summary>Exactly one of a move to a different repository and a drop.</summary>
    private static bool IsValid(RefileRepositoryTasks.Command command)
    {
        if (string.IsNullOrWhiteSpace(command.RepositoryId)) return false;

        var moves = !string.IsNullOrWhiteSpace(command.MoveToId);
        if (moves == command.Drop) return false;

        return !moves || !Matches(command.MoveToId!, command.RepositoryId.Trim());
    }

    private static bool IsOpen(EntryStatus status) =>
        status is EntryStatus.Draft or EntryStatus.Ready or EntryStatus.InProgress;

    /// <summary>Registry ids compare without regard to case, as everywhere else.</summary>
    private static bool Matches(string stored, string id) =>
        string.Equals(stored.Trim(), id, StringComparison.OrdinalIgnoreCase);
}
