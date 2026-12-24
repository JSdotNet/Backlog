using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Contracts;

/// <summary>
/// Move a task's due date to the day its chip is dropped on (local ADR 0085 §6, §7): the
/// Calendar's Tasks layer sends it. The module's <c>MoveTaskDueHandler</c> runs it through
/// Work's own due-date command, so the task notice is raised; a caller injects
/// <c>ICommandHandler&lt;MoveTaskDue.Command, Result&gt;</c>.
/// </summary>
public static class MoveTaskDue
{
    /// <summary>Move task <paramref name="TaskId"/> to fall due on <paramref name="DueOn"/>.</summary>
    [OutsideUnitOfWork(CalendarWrites.WorksOwnCommand)]
    public sealed record Command(Guid TaskId, DateOnly DueOn);
}
