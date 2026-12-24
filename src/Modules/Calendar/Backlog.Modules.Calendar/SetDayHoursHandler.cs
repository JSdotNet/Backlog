using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Sets or removes one day of a task's planned hours (local ADR 0099 §2): merges the day into
/// the task's blocks by <see cref="PlannedHoursMerge"/>, the rule the Tasks pane writes by, and
/// writes nothing when the day already reads so. A host composed without Tasks has none to plan.
/// </summary>
/// <remarks>
/// A day edit loads and saves the whole list of blocks, so two in flight — Monday, then
/// Tuesday, in quick succession — would each save the other's day as it was before. They take
/// turns: the handler is one per window, as the Calendar's edits are. Its gate is left
/// undisposed: a write still holding it as the window closes would throw from its Release, and
/// a <see cref="SemaphoreSlim"/> whose AvailableWaitHandle is never read holds nothing unmanaged.
/// </remarks>
public sealed class SetDayHoursHandler(
    IQueryHandler<GetTask.Query, TaskView?>? getTask = null,
    ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>>? setPlannedHours = null)
    : ICommandHandler<SetDayHours.Command, Result>
{
    private readonly SemaphoreSlim _hoursWrites = new(1, 1);

    public async Task<Result> Handle(SetDayHours.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (getTask is null || setPlannedHours is null) return Result.Failure(CalendarErrors.NoTasks);

        await _hoursWrites.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await getTask.Handle(new GetTask.Query(command.TaskId), cancellationToken).ConfigureAwait(false) is not { } task)
                return Result.Failure(CalendarErrors.TaskGone);
            if (PlannedHoursMerge.WithDay(task.PlannedHours, command.On, command.Hours) is not { } next) return Result.Success();

            var saved = await setPlannedHours.Handle(new SetPlannedHours.Command(command.TaskId, next), cancellationToken).ConfigureAwait(false);
            return saved switch { Failure { Error: var error } => Result.Failure(error), _ => Result.Success() };
        }
        finally
        {
            _hoursWrites.Release();
        }
    }
}
