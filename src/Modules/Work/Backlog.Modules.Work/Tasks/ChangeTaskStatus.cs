using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <param name="writeBack">Where a move that finishes a linked task asks for its item to be
/// finished at the source too, or null in a composition that registers no linked-task sync.</param>
public sealed class ChangeTaskStatusHandler(
    ITaskRepository entries,
    ILinkedTaskWriteBack? writeBack = null,
    TimeProvider? clock = null)
    : ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<ChangeTaskStatus.Response>> Handle(ChangeTaskStatus.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<ChangeTaskStatus.Response>> HandleCore(ChangeTaskStatus.Command command, CancellationToken cancellationToken)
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
        if (entry.Status == command.To) return new ChangeTaskStatus.Response(entry.ToView());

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

        return new ChangeTaskStatus.Response(entry.ToView());
    }
}
