using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>ChangeTaskStatus</c> use case, one file (local ADR 0085 §6).</summary>
public static class ChangeTaskStatus
{
    /// <summary>
    /// Moves one task to <paramref name="To"/> along its lifecycle — an agent's move, which the task
    /// refuses with <c>work.task.status-lifecycle</c> when the lifecycle does not draw it. The
    /// person's free edit of the status token goes through the text save instead.
    /// </summary>
    /// <param name="ExpectedUpdatedAt">The version the caller read the task at, or null to move
    /// whatever the store holds. Another version refuses the move (<see cref="Domain.TaskItem.RequireLoadedAt"/>).</param>
    /// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle</remarks>
    public sealed record Command(
        Guid TaskId,
        EntryStatus To,
        DateTimeOffset? ExpectedUpdatedAt = null) : IChangeTaskStatusSpec;

    /// <param name="writeBack">Where a move that finishes a linked task asks for its item to be
    /// finished at the source too, or null in a composition that registers no linked-task sync.</param>
    public sealed class Handler(
        ITaskRepository entries,
        ILinkedTaskWriteBack? writeBack = null,
        TimeProvider? clock = null)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var entry = await entries.GetAsync(command.TaskId, cancellationToken);
            if (entry is null) return NotFound;

            _ = entry.RequireLoadedAt(command.ExpectedUpdatedAt) switch
            {
                Ok => true,
                Failure => throw new StaleTaskWriteException(entry.Id),
            };

            // Already there: an answer, not a write. Saving would restamp the task and push an
            // edit nobody made to every other device.
            if (entry.Status == command.To) return entry.ToDto();

            var previousStatus = entry.Status;

            if (entry.ChangeStatus(command, TaskEntryFields.LocalToday(_clock)) is Failure refused) return refused;

            // As the text save does: reopening a task takes back the write-back refusal it carried,
            // and a task finished again is asked afresh.
            if (previousStatus == EntryStatus.Done && entry.SourceRef is { WriteBackRefusal: not null } held)
            {
                entry.SetSourceRef(held with { WriteBackRefusal = null });
            }

            await entries.SaveAsync(entry, cancellationToken);

            // After the save, so the write-back reads the task as finished; asked, never awaited.
            if (entry.Status == EntryStatus.Done && entry.SourceRef is not null)
            {
                writeBack?.Request(entry.Id);
            }

            return entry.ToDto();
        }
    }
}
