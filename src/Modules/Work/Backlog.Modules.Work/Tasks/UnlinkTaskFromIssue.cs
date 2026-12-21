using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>UnlinkTaskFromIssue</c> use case, one file (local ADR 0085 §6).</summary>
public static class UnlinkTaskFromIssue
{
    /// <summary>
    /// Forgets that an entry became something outside this system — the counterpart of
    /// <see cref="LinkTaskToIssue.LinkTaskToIssue.Command"/>. Idempotent: a link the entry does not
    /// hold leaves it as it was and still succeeds.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-unlinking-leaves-the-tasks-repositories-as-they-are</remarks>
    public sealed record Command(Guid Id, string RepoId, string ExternalId, string TargetType);

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var entry = await entries.GetAsync(command.Id, cancellationToken);
            if (entry is null) return NotFound;

            // A session is one link whatever repository it was recorded under — the way
            // link_session and the task list decide it is already linked — so every ref
            // to it goes, and none is left behind to keep the card on screen.
            var anyRepository = string.Equals(command.TargetType, EntryProjectionDto.SessionTargetType, StringComparison.OrdinalIgnoreCase);

            var saving = entry.RemoveProjectionRef(new ProjectionRef(command.RepoId, command.ExternalId, command.TargetType), anyRepository) switch
            {
                Ok => entries.SaveAsync(entry, cancellationToken),
                // Nothing was linked (work.task.unlink-of-nothing-changes-nothing): the entry is
                // as it was, so there is nothing to save and the unlink still succeeds.
                Failure => Task.CompletedTask,
            };
            await saving;

            return entry.ToDto();
        }
    }
}
