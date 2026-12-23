using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Contracts;

/// <summary>
/// Set or remove the hours a task is planned for on one day (local ADR 0085 §6, §7): the
/// Calendar's Tasks layer sends it from a day's hours editor. The module's
/// <c>SetDayHoursHandler</c> merges the day into the task's blocks by the rule the Tasks pane
/// writes by, and writes nothing when the day already reads so; a caller injects
/// <c>ICommandHandler&lt;SetDayHours.Command, Result&gt;</c>.
/// </summary>
public static class SetDayHours
{
    /// <summary>Plan <paramref name="Hours"/> on <paramref name="On"/> for task
    /// <paramref name="TaskId"/>, or remove that day's block when <paramref name="Hours"/> is null.</summary>
    [OutsideUnitOfWork(CalendarWrites.WorksOwnCommand)]
    public sealed record Command(Guid TaskId, DateOnly On, decimal? Hours);
}
