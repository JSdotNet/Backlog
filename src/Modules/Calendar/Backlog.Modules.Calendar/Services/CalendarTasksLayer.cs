using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Services;

/// <summary>
/// The Tasks layer's read policy (local ADR 0099 §2): the last read, through
/// <see cref="GetCalendarTasks"/>, of <see cref="ICalendarTaskReads"/>, and when the next one is
/// owed; a write is sent as <see cref="MoveTaskDue"/> or <see cref="SetDayHours"/>. Without a
/// port nothing is offered or read, and every write is refused.
/// </summary>
/// <remarks>
/// A read lists the backlog: taken on arriving, after the port's <c>Changed</c>, on a new day
/// and for a day the last read did not cover, never per render. Each arrival is Off until its
/// own read lands, because the layer outlives the Calendar it arrives at.
/// </remarks>
internal sealed class CalendarTasksLayer : ICalendarTasksLayer, IDisposable
{
    private readonly ICalendarTaskChanges? _tasks;
    private readonly IQueryHandler<GetCalendarTasks.Query, CalendarTasksDto>? _read;
    private readonly ICommandHandler<MoveTaskDue.Command, Result>? _moveDue;
    private readonly ICommandHandler<SetDayHours.Command, Result>? _setHours;
    private bool _owed = true;
    private DateOnly? _readOn;
    private CalendarWindow? _readWindow;
    private int _reads;

    /// <param name="tasks">The read port's changes, whose <c>Changed</c> owes a read; null in a host
    /// composed without the read port.</param>
    /// <param name="read">The query a read is sent as; given with <paramref name="tasks"/>.</param>
    /// <param name="moveDue">The command a due-date move is sent as; given with <paramref name="tasks"/>.</param>
    /// <param name="setHours">The command a day's hours are sent as; given with <paramref name="tasks"/>.</param>
    public CalendarTasksLayer(
        ICalendarTaskChanges? tasks,
        IQueryHandler<GetCalendarTasks.Query, CalendarTasksDto>? read,
        ICommandHandler<MoveTaskDue.Command, Result>? moveDue,
        ICommandHandler<SetDayHours.Command, Result>? setHours)
    {
        if (tasks is not null)
        {
            ArgumentNullException.ThrowIfNull(read);
            ArgumentNullException.ThrowIfNull(moveDue);
            ArgumentNullException.ThrowIfNull(setHours);
        }

        _tasks = tasks;
        _read = read;
        _moveDue = moveDue;
        _setHours = setHours;
        if (_tasks is not null) _tasks.Changed += OnOwed;
    }

    public event Action? Changed;

    public bool Offered => _tasks is not null;

    public CalendarTasksDto Tasks { get; private set; } = CalendarTasksDto.Off;

    public bool Available => Offered && Tasks.Available;

    public void Arrive()
    {
        _owed = true;
        Tasks = CalendarTasksDto.Off;

        // A read still out from the last visit is not this arrival's own.
        _reads++;
    }

    public Task ReadIfOwedAsync(DateOnly today, CalendarWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);

        var known = !_owed && _readOn == today && _readWindow is { } read && read.Covers(window);
        return _tasks is null || known ? Task.CompletedTask : ReadAsync(today, window, cancellationToken);
    }

    public async Task ReadAsync(DateOnly today, CalendarWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_tasks is null || _read is null) return;

        // Settled before the await, so a second caller arriving while this read is out
        // does not read again. Each read is numbered: paging on while one is out starts
        // another, and only the latest may say what the grid's window holds.
        _owed = false;
        _readOn = today;
        _readWindow = window;
        var read = ++_reads;

        try
        {
            var tasks = await _read.Handle(new GetCalendarTasks.Query(window), cancellationToken);
            if (read == _reads) Tasks = tasks;
        }
        catch (OperationCanceledException)
        {
            // Nothing landed for this window, so it is still owed.
            if (read == _reads) _owed = true;
            throw;
        }
        catch (Exception)
        {
            // A layer that cannot be read leaves the others: the chips go missing, not
            // the grid. Empty still says the tasks are there, so the box stays.
            if (read == _reads) Tasks = CalendarTasksDto.Empty;
        }
    }

    public async Task<string?> SetDueDateAsync(Guid taskId, DateOnly dueOn, CancellationToken cancellationToken = default) =>
        _tasks is null || _moveDue is null
            ? CalendarErrors.NoTasks.Message
            : RefusalOf(await _moveDue.Handle(new MoveTaskDue.Command(taskId, dueOn), cancellationToken));

    public async Task<string?> SetPlannedHoursAsync(Guid taskId, DateOnly on, decimal? hours, CancellationToken cancellationToken = default) =>
        _tasks is null || _setHours is null
            ? CalendarErrors.NoTasks.Message
            : RefusalOf(await _setHours.Handle(new SetDayHours.Command(taskId, on, hours), cancellationToken));

    /// <summary>The refusal in words, or null for a write that landed.</summary>
    private static string? RefusalOf(Result result) => result switch { Failure { Error: var error } => error.Message, _ => null };

    private void OnOwed()
    {
        _owed = true;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_tasks is not null) _tasks.Changed -= OnOwed;
    }
}
