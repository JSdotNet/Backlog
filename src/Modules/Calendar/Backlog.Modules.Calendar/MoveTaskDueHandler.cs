using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Moves a task's due date (local ADR 0099 §2) through Work's own command, so the task notice
/// is raised and Work's refusal reaches the Calendar in Work's words. A host composed without Tasks
/// has none to move.
/// </summary>
public sealed class MoveTaskDueHandler(
    ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>>? setDue = null)
    : ICommandHandler<MoveTaskDue.Command, Result>
{
    public async Task<Result> Handle(MoveTaskDue.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (setDue is null) return Result.Failure(CalendarErrors.NoTasks);

        var saved = await setDue.Handle(new SetTaskDue.Command(command.TaskId, command.DueOn), cancellationToken).ConfigureAwait(false);
        return saved switch { Failure { Error: var error } => Result.Failure(error), _ => Result.Success() };
    }
}
