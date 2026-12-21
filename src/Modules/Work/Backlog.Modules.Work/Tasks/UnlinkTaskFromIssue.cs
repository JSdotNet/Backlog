using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>UnlinkTaskFromIssue</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class UnlinkTaskFromIssueHandler(ITaskRepository entries)
    : ICommandHandler<UnlinkTaskFromIssue.Command, Result<UnlinkTaskFromIssue.Response>>
{
    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<UnlinkTaskFromIssue.Response>> Handle(UnlinkTaskFromIssue.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<UnlinkTaskFromIssue.Response>> HandleCore(UnlinkTaskFromIssue.Command command, CancellationToken cancellationToken)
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

        return new UnlinkTaskFromIssue.Response(entry.ToView());
    }
}
