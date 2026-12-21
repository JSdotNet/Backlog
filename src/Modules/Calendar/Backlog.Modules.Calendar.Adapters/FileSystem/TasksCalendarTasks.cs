using Backlog.Modules.Calendar.Abstractions.DataTransferObjects;
using Backlog.Modules.Calendar.Abstractions.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers <see cref="ICalendarTasks"/> (local ADR 0099 §2) from Work's published
/// Work's task handlers: the live tasks due in the window, and every block of planned
/// hours in it, dated task or not.
/// </summary>
/// <remarks>
/// Reads the whole list, acceptable at today's backlog sizes. Writes go through the module's
/// port so the task signal fires; a racing pane write is not gated, a known low-risk gap.
/// </remarks>
public sealed class TasksCalendarTasks : ICalendarTasks, IDisposable
{
    private const string Gone = "That task no longer exists.";

    private readonly IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> _list;
    private readonly IQueryHandler<GetTask.Query, TaskView?> _get;
    private readonly ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>> _setDue;
    private readonly ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>> _setPlannedHours;
    private readonly ITaskChangeSignal? _signal;
    private readonly ITaskStore? _store;
    private readonly SemaphoreSlim _hoursWrites = new(1, 1);

    public TasksCalendarTasks(
        IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> list,
        IQueryHandler<GetTask.Query, TaskView?> get,
        ICommandHandler<SetTaskDue.Command, Result<SetTaskDue.Response>> setDue,
        ICommandHandler<SetPlannedHours.Command, Result<SetPlannedHours.Response>> setPlannedHours,
        ITaskChangeSignal? signal = null,
        ITaskStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(setDue);
        ArgumentNullException.ThrowIfNull(setPlannedHours);

        _list = list;
        _get = get;
        _setDue = setDue;
        _setPlannedHours = setPlannedHours;
        _signal = signal;
        _store = store;
        if (_signal is not null) _signal.Changed += OnChanged;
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

    public async Task<string?> SetDueDateAsync(Guid taskId, DateOnly dueOn, CancellationToken cancellationToken = default)
    {
        var saved = await _setDue.Handle(new SetTaskDue.Command(taskId, dueOn), cancellationToken).ConfigureAwait(false);
        return saved switch { Failure { Error: var error } => error.Message, _ => null };
    }

    /// <summary>Merges the one day into the task's blocks by <see cref="PlannedHoursMerge"/>,
    /// the rule the Tasks pane writes by, and writes nothing when the day already reads so.
    /// <para>
    /// A day edit loads and saves the whole list of blocks, so two in flight — Monday, then
    /// Tuesday, in quick succession — would each save the other's day as it was before.
    /// They take turns: the adapter is one per window, as the Calendar's edits are.
    /// </para></summary>
    public async Task<string?> SetPlannedHoursAsync(Guid taskId, DateOnly on, decimal? hours, CancellationToken cancellationToken = default)
    {
        await _hoursWrites.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await _get.Handle(new GetTask.Query(taskId), cancellationToken).ConfigureAwait(false) is not { } task) return Gone;
            if (PlannedHoursMerge.WithDay(task.PlannedHours, on, hours) is not { } next) return null;

            var saved = await _setPlannedHours.Handle(new SetPlannedHours.Command(taskId, next), cancellationToken).ConfigureAwait(false);
            return saved switch { Failure { Error: var error } => error.Message, _ => null };
        }
        finally
        {
            _hoursWrites.Release();
        }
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
        if (_signal is not null) _signal.Changed -= OnChanged;
        if (_store is not null) _store.RootChanged -= OnChanged;
        // _hoursWrites is left undisposed: a write still holding it as the window closes
        // would throw from its Release, and a SemaphoreSlim whose AvailableWaitHandle is
        // never read holds nothing unmanaged.
    }
}
