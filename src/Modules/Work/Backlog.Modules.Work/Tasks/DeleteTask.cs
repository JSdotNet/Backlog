using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>DeleteTask</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class DeleteTaskHandler(ITaskRepository entries)
    : ICommandHandler<DeleteTask.Command, Result>
{
    public Task<Result> Handle(DeleteTask.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result> HandleCore(DeleteTask.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entry = await entries.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);

        // An entry that is not there is success, not a failure to report. Deleting
        // something already gone is the caller's intent either way, and this runs
        // behind a confirmation the person has already given — so there is nothing
        // for them to do about a missing entry. Said out loud because a bare
        // early return is otherwise indistinguishable from a swallowed bug, and
        // because the two neighbouring handlers that load-then-save do return
        // Error.NotFound here; they differ in that their caller still has an edit
        // to place somewhere.
        //
        // Note this is also the second-delete path: GetAsync hides a tombstone, so
        // deleting an already-deleted entry lands here rather than restamping it.
        if (entry is null) return Result.Success();

        // Stamped by the aggregate rather than by the adapter. When the same task
        // is edited on two machines the later edit wins whole, and "later" is a
        // question only the task can answer — so the instant is a domain decision,
        // not a persistence detail.
        entry.MarkDeleted();

        await entries.SaveAsync(entry, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
