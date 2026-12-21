using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>SetTaskDue</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class SetTaskDueHandler(ITaskRepository entries)
    : ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>>
{
    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<SetTaskDue.Response>> Handle(SetTaskDue.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<SetTaskDue.Response>> HandleCore(SetTaskDue.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entry = await entries.GetAsync(command.Id, cancellationToken);
        if (entry is null) return NotFound;

        entry.SetDueOn(command.DueOn);

        await entries.SaveAsync(entry, cancellationToken);
        return new SetTaskDue.Response(entry.ToView());
    }
}
