using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>DeleteDisconnectedLinkedTasks</c> use case, one file (local ADR 0085 §6).</summary>
public static class DeleteDisconnectedLinkedTasks
{
    /// <summary>
    /// Deletes every task a disconnected source brought in, whatever its status, as a
    /// tombstone flagged <see cref="LinkedTaskFlags.DeletedWithSource"/>; the settings
    /// page's "Delete tasks", once confirmed. Nothing is written back to the source, and
    /// tasks that wait on a deleted one are left as a single delete leaves them.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-reconnecting-a-target-restores-the-tasks-deleted-with-it</remarks>
    public sealed record Command(string ConnectorId, string Target)
    {
        public const string StillConnectedCode = "linked_tasks.target_connected";

        public static readonly Error BlankPair = Error.Validation(
            "linked_tasks.delete_blank_pair",
            "Both the connector and the repository or product are needed.");

        /// <summary>The pair was connected again between the list and the confirmation,
        /// so its tasks are the sync's again and are not deleted.</summary>
        public static Error StillConnected(string target) => Error.Conflict(
            StillConnectedCode,
            $"{target} is connected again, so its tasks were not deleted.");
    }

    /// <summary>How many tasks the delete tombstoned, for the settings page's status line.</summary>
    public sealed record Response(int Deleted);

    /// <summary>Runs the delete and answers how many tasks it tombstoned.</summary>
    public sealed class Handler(ITaskRepository tasks, IConnectedTargets targets)
        : ICommandHandler<Command, Result<Response>>
    {
        public async Task<Result<Response>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (string.IsNullOrWhiteSpace(command.ConnectorId) || string.IsNullOrWhiteSpace(command.Target))
            {
                return Command.BlankPair;
            }

            if (targets.Get(command.ConnectorId, command.Target) is not null)
            {
                return Command.StillConnected(command.Target);
            }

            // Snapshotted before the loop saves into the store it read from.
            var stored = (await tasks.ListAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var deleted = 0;

            foreach (var task in stored)
            {
                if (task.SourceRef is not { } source
                    || !string.Equals(source.ConnectorId, command.ConnectorId, StringComparison.Ordinal)
                    || !string.Equals(source.Target, command.Target, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Flagged before the tombstone, so the one save carries both.
                task.SetSourceRef(source.WithFlag(LinkedTaskFlags.DeletedWithSource, set: true));
                task.MarkDeleted();
                await tasks.SaveAsync(task, cancellationToken).ConfigureAwait(false);
                deleted++;
            }

            return new Response(deleted);
        }
    }
}
