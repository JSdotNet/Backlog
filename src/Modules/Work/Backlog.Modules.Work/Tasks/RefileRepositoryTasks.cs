using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>RefileRepositoryTasks</c> use case, one file (local ADR 0085 §6).</summary>
public static class RefileRepositoryTasks
{
    /// <summary>Moves the open (Draft, Ready, In progress) tasks of a repository being archived to
    /// <see cref="MoveToId"/>, replacing only that repository in their filing, or drops them to
    /// <c>archived</c> with their filing kept. Idempotent; soft-deleted entries are left alone.</summary>
    /// <remarks>Not <c>TaskItem.RenameRepository</c>: an issue link still points where the issue lives.
    /// Drop sets the status outside the lifecycle graph, as a person's <c>!archived</c> edit does.
    /// Rule: .devbook/domain/repositories/requirements.md#requirement-archiving-offers-to-move-or-drop-the-open-tasks</remarks>
    /// <param name="RepositoryId">The <c>owner/name</c> of the repository being archived, matched without regard to case.</param>
    /// <param name="MoveToId">The <c>owner/name</c> the open tasks move to; null when they are dropped.</param>
    /// <param name="Drop">Whether the open tasks are dropped rather than moved.</param>
    public sealed record Command(string RepositoryId, string? MoveToId, bool Drop)
    {
        /// <summary>The request is not exactly one move to another repository or one
        /// drop.</summary>
        public static readonly Error Invalid = Error.Validation(
            "repository.refile_invalid",
            "Name the repository and either the repository to move its open tasks to, or drop them.");
    }

    /// <summary>Moves or drops the open tasks and answers how many it changed, for the
    /// settings screen's status line, as the rename does.</summary>
    public sealed class Handler(ITaskRepository entries, TimeProvider time)
        : ICommandHandler<Command, Result<int>>
    {
        public async Task<Result<int>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (!IsValid(command)) return Command.Invalid;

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

            return changed;
        }

        /// <summary>Exactly one of a move to a different repository and a drop.</summary>
        private static bool IsValid(Command command)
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
}
