using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarTaskReads"/> (local ADR 0099 §2) from Work's published
/// task handlers: the live tasks due in the window, and every block of planned hours in it,
/// dated task or not.
/// </summary>
/// <remarks>
/// Reads the whole list, acceptable at today's backlog sizes. The writes are the module's
/// <see cref="MoveTaskDueHandler"/> and <see cref="SetDayHoursHandler"/>, over Work's commands so
/// the task notice is raised; a racing pane write is not gated, a known low-risk gap.
/// </remarks>
public sealed class TasksCalendarTasks : ICalendarTaskReads, ICalendarTaskChanges, IDisposable
{
    private readonly IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> _list;
    private readonly ITaskChangeNotice? _notice;
    private readonly ITaskStore? _store;

    public TasksCalendarTasks(
        IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> list,
        ITaskChangeNotice? notice = null,
        ITaskStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(list);

        _list = list;
        _notice = notice;
        _store = store;
        if (_notice is not null) _notice.Changed += OnChanged;
        if (_store is not null) _store.RootChanged += OnChanged;
    }

    public event Action? Changed;

    public async Task<CalendarTasksDto> ReadAsync(CalendarWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);

        var live = (await _list.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false))
            .Where(task => task.Status != EntryStatus.Archived)
            .ToList();

        return new CalendarTasksDto(
            [
                .. live
                    .Where(task => task.DueOn is { } due && window.Contains(due))
                    .Select(task => new CalendarTaskDto(
                        task.Id,
                        task.Title,
                        task.DueOn!.Value,
                        StatusOf(task),
                        Repeats: task.Recurrence is not null,
                        task.RepoIds ?? []))
            ],
            [
                .. live.SelectMany(task => task.PlannedHours
                    .Where(block => window.Contains(block.On))
                    .Select(block => new CalendarHoursBlockDto(task.Id, task.Title, block.On, block.Hours, task.RepoIds ?? [])))
            ]);
    }

    private static CalendarTaskStatus StatusOf(TaskView task) =>
        task.CompletedOn is not null
            ? CalendarTaskStatus.Done
            : task.Status switch
            {
                EntryStatus.Ready => CalendarTaskStatus.Ready,
                EntryStatus.InProgress => CalendarTaskStatus.InProgress,
                EntryStatus.Done => CalendarTaskStatus.Done,
                _ => CalendarTaskStatus.Draft,
            };

    private void OnChanged() => Changed?.Invoke();

    public void Dispose()
    {
        if (_notice is not null) _notice.Changed -= OnChanged;
        if (_store is not null) _store.RootChanged -= OnChanged;
    }
}
