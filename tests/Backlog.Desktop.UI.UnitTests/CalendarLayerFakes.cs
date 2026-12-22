using Backlog.Modules.Calendar;
using Backlog.Modules.Calendar.Contracts;
using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Calendar.UI;
using Backlog.UI.Components.Tasks;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>A roadmap with one plan through today, a milestone today, and one plan on the
/// shelf that a start moves onto the plan — what the Calendar's Plans read port answers, and
/// the start command's handler, which <see cref="CalendarSurfaceTestHost"/> hands the layer.</summary>
internal sealed class FakeCalendarPlans(DateOnly today) : ICalendarPlanReads, ICalendarPlanChanges, ICommandHandler<StartShelfPlan.Command, Result>
{
    public static readonly Guid PlanId = Guid.Parse("6fc104a3-c9cb-47c7-96a8-64cf629121f7");

    public static readonly Guid StartedId = Guid.Parse("5122f5d7-743a-4deb-a9c3-77cbf0cac5b8");

    private bool _started;

    public event Action? Changed;

    public int Reads { get; private set; }

    public string? Refusal { get; init; }

    /// <summary>When given, every read throws it — as a plan that cannot be read does.</summary>
    public Exception? Failure { get; init; }

    public List<(string Tag, DateOnly Start)> Started { get; } = [];

    public void RaiseChanged() => Changed?.Invoke();

    public Task<CalendarPlansDto> ReadAsync(DateOnly day, CancellationToken cancellationToken = default)
    {
        Reads++;
        if (Failure is not null) return Task.FromException<CalendarPlansDto>(Failure);

        List<CalendarPlanWindowDto> windows =
            [new(PlanId, "Calendar plans", "task-views", today.AddDays(-1), today.AddDays(1), ["backlog"], 3, 8)];
        List<CalendarShelfPlanDto> shelf = [];

        if (_started) windows.Add(new(StartedId, "Release q4", "release-q4", Started[0].Start, Started[0].Start, [], 0, 5));
        else shelf.Add(new("release-q4", "Release q4", [], 3, 5, 0));

        return Task.FromResult(new CalendarPlansDto(windows, [new(Guid.NewGuid(), "Release", today)], shelf));
    }

    public Task<Result> Handle(StartShelfPlan.Command command, CancellationToken cancellationToken = default)
    {
        Started.Add((command.Tag, command.Start));
        if (Refusal is not null) return Task.FromResult(CalendarFakeWrites.Refused(Refusal));

        _started = true;
        Changed?.Invoke();
        return Task.FromResult(Result.Success());
    }
}

/// <summary>A Going event across yesterday to tomorrow, a Considering one today, and an
/// early-bird key date today. What the join answers: Spotted and Skipped never reach the
/// port, so the fake hands none in. Whether they are shown is the Calendar's view choice,
/// not the port's.</summary>
internal sealed class FakeCalendarEvents(DateOnly today) : ICalendarEventReads
{
    public bool Available { get; set; } = true;

    public bool Fails { get; init; }

    /// <summary>When given, a read does not answer until it is released — as a read over
    /// the database does not.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public int Reads { get; private set; }

    public async Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        if (Gate is not null) await Gate.Task;
        if (Fails) throw new IOException("The events could not be read.");
        if (!Available) return CalendarEventsDto.Off;

        return new CalendarEventsDto(
            [
                new("Techorama", "Going", "Antwerp", today.AddDays(-1), today.AddDays(1), Tentative: false),
                new("NDC Oslo", "Considering", "Online", today, today, Tentative: true)
            ],
            [new("Early bird ends", "Techorama", today)]);
    }
}

/// <summary>
/// The Calendar's Tasks read port over a list kept in memory: what it reads is what the test put
/// in, narrowed to the window as the join narrows it; and the two write commands' handler, which
/// <see cref="CalendarSurfaceTestHost"/> hands the layer: a write is recorded, applied and
/// signalled — or refused when <see cref="Refusal"/> is set, which changes nothing.
/// </summary>
internal sealed class FakeCalendarTasks :
    ICalendarTaskReads,
    ICalendarTaskChanges,
    ICommandHandler<MoveTaskDue.Command, Result>,
    ICommandHandler<SetDayHours.Command, Result>
{
    public event Action? Changed;

    public List<CalendarTaskDto> Tasks { get; } = [];

    public List<CalendarHoursBlockDto> Hours { get; } = [];

    /// <summary>The refusal every write answers with, or null to accept them.</summary>
    public string? Refusal { get; set; }

    /// <summary>When given, every read throws it — as a task list that cannot be read does.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Answers <see cref="CalendarTasksDto.Off"/>, as the adapter for a host
    /// composed without Tasks does.</summary>
    public bool Off { get; init; }

    public List<CalendarWindow> Reads { get; } = [];

    public List<(Guid Id, DateOnly DueOn)> DueWrites { get; } = [];

    public List<(Guid Id, DateOnly On, decimal? Hours)> HoursWrites { get; } = [];

    public void RaiseChanged() => Changed?.Invoke();

    public Task<CalendarTasksDto> ReadAsync(CalendarWindow window, CancellationToken cancellationToken = default)
    {
        Reads.Add(window);
        if (Failure is not null) return Task.FromException<CalendarTasksDto>(Failure);
        if (Off) return Task.FromResult(CalendarTasksDto.Off);

        return Task.FromResult(new CalendarTasksDto(
            [.. Tasks.Where(task => window.Contains(task.DueOn))],
            [.. Hours.Where(block => window.Contains(block.On))]));
    }

    public Task<Result> Handle(MoveTaskDue.Command command, CancellationToken cancellationToken = default)
    {
        var (taskId, dueOn) = (command.TaskId, command.DueOn);
        DueWrites.Add((taskId, dueOn));
        if (Refusal is not null) return Task.FromResult(CalendarFakeWrites.Refused(Refusal));

        var index = Tasks.FindIndex(task => task.Id == taskId);
        if (index >= 0) Tasks[index] = Tasks[index] with { DueOn = dueOn };
        Changed?.Invoke();
        return Task.FromResult(Result.Success());
    }

    public Task<Result> Handle(SetDayHours.Command command, CancellationToken cancellationToken = default)
    {
        var (taskId, on, hours) = (command.TaskId, command.On, command.Hours);
        HoursWrites.Add((taskId, on, hours));
        if (Refusal is not null) return Task.FromResult(CalendarFakeWrites.Refused(Refusal));

        var existing = Hours.FindIndex(block => block.TaskId == taskId && block.On == on);
        var title = Tasks.FirstOrDefault(task => task.Id == taskId)?.Title
            ?? (existing >= 0 ? Hours[existing].Title : string.Empty);
        var repositories = Tasks.FirstOrDefault(task => task.Id == taskId)?.RepositoryIds
            ?? (existing >= 0 ? Hours[existing].RepositoryIds : []);
        if (existing >= 0) Hours.RemoveAt(existing);
        if (hours is { } figure) Hours.Add(new CalendarHoursBlockDto(taskId, title, on, figure, repositories));
        Changed?.Invoke();
        return Task.FromResult(Result.Success());
    }
}

/// <summary>What the fakes' write handlers share.</summary>
internal static class CalendarFakeWrites
{
    /// <summary>A refusal in <paramref name="words"/>, as a write's handler answers one.</summary>
    public static Result Refused(string words) => Result.Failure(Error.Conflict("calendar.test.refused", words));
}

/// <summary>The window's scope and colours, set by the test: every repository in scope
/// and no colour until told otherwise.</summary>
internal sealed class FakeCalendarWindowScope : ICalendarWindowScope
{
    public event Action? Changed;

    /// <summary>The repositories in scope; empty takes every task.</summary>
    public HashSet<string> Scope { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether a task filed under no repository is in scope while
    /// <see cref="Scope"/> holds some — the Brain pressed.</summary>
    public bool Brain { get; set; }

    /// <summary>The band each repository wears; empty while the colours are hidden.</summary>
    public Dictionary<string, int> Bands { get; } = new(StringComparer.Ordinal);

    public void RaiseChanged() => Changed?.Invoke();

    public bool InScope(IReadOnlyList<string> repositoryIds) =>
        Scope.Count == 0
        || (Brain && repositoryIds.Count == 0)
        || repositoryIds.Any(Scope.Contains);

    public int? BandFor(IReadOnlyList<string> repositories) =>
        repositories.Select(repository => Bands.TryGetValue(repository, out var band) ? band : (int?)null)
            .FirstOrDefault(band => band is not null);
}

/// <summary>The working week at a fixed number of hours every day.</summary>
internal sealed class FakeCalendarCapacity(decimal hours) : ICalendarCapacity
{
    public event Action? Changed;

    public decimal Hours { get; set; } = hours;

    public decimal HoursOn(DateOnly day) => Hours;

    public void RaiseChanged() => Changed?.Invoke();
}

/// <summary>The Calendar's view choices, kept in memory. Show tasks starts ticked, as on
/// every device; Show plans starts ticked, so a test about the plans sees them drawn
/// without ticking the box first; Show events starts off, as on a device that never
/// chose.</summary>
internal sealed class FakeCalendarViewPreferences : ICalendarViewPreferences
{
    public CalendarRange Range { get; set; } = CalendarRange.Month;

    public bool TasksShown { get; set; } = true;

    public bool PlansShown { get; set; } = true;

    public bool EventsShown { get; set; }

    public void SetRange(CalendarRange range) => Range = range;

    public void SetTasksShown(bool shown) => TasksShown = shown;

    public void SetPlansShown(bool shown) => PlansShown = shown;

    public void SetEventsShown(bool shown) => EventsShown = shown;
}

/// <summary>A shell navigation file path of its own, removed again afterwards.</summary>
internal sealed class TempShellNavigationFile : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-calendar-plans-tests");

    public string Path => _temp.Combine("shell-navigation.json");

    public void Dispose() => _temp.Dispose();
}
