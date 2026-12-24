using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>RestoreDeletedLinkedTasks</c> use case, one file (local ADR 0085 §6).</summary>
public static class RestoreDeletedLinkedTasks
{
    /// <summary>
    /// Brings back every deleted task a connected target brought in, however it was deleted,
    /// through <see cref="Domain.TaskItem.Restore"/>, dropping
    /// <see cref="LinkedTaskFlags.DeletedWithSource"/>. Nothing is fetched or written back; the
    /// next sync refreshes the tasks from the source.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#linked-task</remarks>
    public sealed record Command(string ConnectorId, string Target)
    {
        public const string NotConnectedCode = "linked_tasks.target_not_connected";

        public static readonly Error BlankPair = Error.Validation(
            "linked_tasks.restore_blank_pair",
            "Both the connector and the repository or product are needed.");

        /// <summary>The pair was disconnected between the card and the confirmation:
        /// its tasks would come back as a disconnected source's, which is not what was
        /// confirmed.</summary>
        public static Error NotConnected(string target) => Error.Conflict(
            NotConnectedCode,
            $"{target} is no longer connected, so its tasks were not restored.");
    }

    /// <summary>How many tasks the restore brought back, for the settings page's status line.</summary>
    public sealed record Response(int Restored);

    /// <summary>Runs the restore and answers how many tasks it brought back.</summary>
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

            if (targets.Get(command.ConnectorId, command.Target) is null)
            {
                return Command.NotConnected(command.Target);
            }

            var deleted = await tasks.ListDeletedAsync(cancellationToken).ConfigureAwait(false);
            var restored = 0;

            foreach (var task in deleted)
            {
                if (task.SourceRef is not { } source
                    || !string.Equals(source.ConnectorId, command.ConnectorId, StringComparison.Ordinal)
                    || !string.Equals(source.Target, command.Target, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Cleared before the restore, so the one save carries both and the
                // restore's stamp is the last one the task took.
                task.SetSourceRef(source.WithFlag(LinkedTaskFlags.DeletedWithSource, set: false));
                task.Restore();
                await tasks.SaveAsync(task, cancellationToken).ConfigureAwait(false);
                restored++;
            }

            return new Response(restored);
        }
    }
}
