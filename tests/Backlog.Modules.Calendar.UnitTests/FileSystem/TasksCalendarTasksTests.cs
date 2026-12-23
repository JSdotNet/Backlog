using Backlog.Modules.Calendar.Extensions;
using Backlog.Modules.Calendar.FileSystem;
using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Calendar.UnitTests.FileSystem;

/// <summary>
/// The Calendar's Tasks layer port, answered over Tasks' published port (local ADR 0099
/// §2, <c>.devbook/domain/calendar/requirements.md</c>): the dated tasks due in the window
/// and every block of planned hours in it, in the Calendar's words; the due date and the
/// hours written back through <see cref="TaskHandlersDouble"/>; and, in a host composed without
/// Tasks, a port that reads Off and refuses every write.
/// </summary>
public sealed class TasksCalendarTasksTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);
    private static readonly CalendarWindow TheWeek = new(Monday, Monday.AddDays(6));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- The read -------------------------------------------------------------------------

    [Fact]
    public async Task Only_the_tasks_due_in_the_window_are_read_and_the_tasks_are_available()
    {
        var inside = Entry("Inside", dueOn: Monday.AddDays(2));
        var items = new FakeTaskItems(
            Entry("Before", dueOn: Monday.AddDays(-1)),
            inside,
            Entry("After", dueOn: Monday.AddDays(7)),
            Entry("Undated"));
        using var calendar = Calendar(items);

        var read = await calendar.ReadAsync(TheWeek, Ct);

        Assert.True(read.Available);
        var task = Assert.Single(read.Tasks);
        Assert.Equal(inside.Id, task.Id);
        Assert.Equal("Inside", task.Title);
        Assert.Equal(Monday.AddDays(2), task.DueOn);
    }

    [Fact]
    public async Task The_first_and_last_days_of_the_window_are_in_it()
    {
        var items = new FakeTaskItems(Entry("First", dueOn: TheWeek.First), Entry("Last", dueOn: TheWeek.Last));
        using var calendar = Calendar(items);

        var read = await calendar.ReadAsync(TheWeek, Ct);

        Assert.Equal(["First", "Last"], read.Tasks.Select(task => task.Title));
    }

    /// <summary>Requirement "An archived task is not on the Calendar",
    /// .devbook/domain/work/requirements.task.md: an archived task leaves the Calendar,
    /// its hours with it (local ADR 0102).</summary>
    [Fact]
    public async Task An_archived_task()
    {
        // Given an archived task due today, with hours planned today
        var items = new FakeTaskItems(Entry(
            "Archived",
            dueOn: Monday,
            status: EntryStatus.Archived,
            hours: [new PlannedHoursDto(Monday, 2m)]));
        using var calendar = Calendar(items);

        // When the Calendar shows today
        var read = await calendar.ReadAsync(new CalendarWindow(Monday, Monday), Ct);

        // Then the task is not drawn
        Assert.Empty(read.Tasks);
        Assert.Empty(read.Hours);
    }

    /// <summary>Requirement "A recurring task shows on its due date only",
    /// .devbook/domain/work/requirements.task.md: no later occurrence is drawn before it is
    /// spawned.</summary>
    [Fact]
    public async Task A_weekly_task()
    {
        // Given a weekly task due Monday 16 November
        var weekly = Entry("Weekly review", dueOn: Monday, recurrence: new Recurrence(1, RecurrenceUnit.Week));
        using var calendar = Calendar(new FakeTaskItems(weekly));

        // When the Calendar shows the month
        var read = await calendar.ReadAsync(new CalendarWindow(new DateOnly(2026, 10, 26), new DateOnly(2026, 12, 6)), Ct);

        // Then the task is drawn on that Monday only
        var drawn = Assert.Single(read.Tasks);
        Assert.Equal((weekly.Id, Monday, true), (drawn.Id, drawn.DueOn, drawn.Repeats));
    }

    [Theory]
    [InlineData(EntryStatus.Draft, false, CalendarTaskStatus.Draft)]
    [InlineData(EntryStatus.Ready, false, CalendarTaskStatus.Ready)]
    [InlineData(EntryStatus.InProgress, false, CalendarTaskStatus.InProgress)]
    [InlineData(EntryStatus.Done, false, CalendarTaskStatus.Done)]
    [InlineData(EntryStatus.Ready, true, CalendarTaskStatus.Done)]
    public async Task A_ticked_task_or_one_done_is_done(EntryStatus status, bool ticked, CalendarTaskStatus expected)
    {
        var items = new FakeTaskItems(Entry("One", dueOn: Monday, status: status, completedOn: ticked ? Monday : null));
        using var calendar = Calendar(items);

        var read = await calendar.ReadAsync(TheWeek, Ct);

        Assert.Equal(expected, Assert.Single(read.Tasks).Status);
    }

    [Fact]
    public async Task A_repeating_task_says_it_repeats_and_its_repositories_are_passed_through()
    {
        var items = new FakeTaskItems(
            Entry("Weekly", dueOn: Monday, recurrence: new Recurrence(1, RecurrenceUnit.Week), repoIds: ["acme/app", "acme/api"]),
            Entry("Once", dueOn: Monday));
        using var calendar = Calendar(items);

        var read = await calendar.ReadAsync(TheWeek, Ct);

        Assert.Equal(
            [("Weekly", true, "acme/app,acme/api"), ("Once", false, "")],
            read.Tasks.Select(task => (task.Title, task.Repeats, string.Join(',', task.RepositoryIds))));
    }

    /// <summary>The tray went with ADR 0099, but an undated task's hours still draw: they
    /// are why the hours are a list of their own.</summary>
    [Fact]
    public async Task The_hours_in_the_window_are_read_from_dated_and_undated_tasks_alike()
    {
        var dated = Entry("Dated", dueOn: Monday.AddDays(20), repoIds: ["acme/app"], hours:
        [
            new PlannedHoursDto(Monday.AddDays(-1), 1m),
            new PlannedHoursDto(Monday.AddDays(1), 2m),
        ]);
        var undated = Entry("Undated", hours: [new PlannedHoursDto(Monday.AddDays(3), 1.5m)]);
        using var calendar = Calendar(new FakeTaskItems(dated, undated));

        var read = await calendar.ReadAsync(TheWeek, Ct);

        Assert.Empty(read.Tasks);
        Assert.Equal(
            [
                (dated.Id, "Dated", Monday.AddDays(1), 2m, "acme/app"),
                (undated.Id, "Undated", Monday.AddDays(3), 1.5m, ""),
            ],
            read.Hours.Select(block => (block.TaskId, block.Title, block.On, block.Hours, string.Join(',', block.RepositoryIds))));
    }

    // --- Changed --------------------------------------------------------------------------

    [Fact]
    public void A_task_written_or_the_store_moving_says_the_tasks_changed()
    {
        var notice = new TaskChangeNotice();
        var store = new FakeTaskStore();
        using var calendar = Calendar(new FakeTaskItems(), notice, store);
        var said = 0;
        calendar.Changed += () => said++;

        notice.Raise();
        store.Move();

        Assert.Equal(2, said);
    }

    [Fact]
    public void Disposing_stops_listening()
    {
        var notice = new TaskChangeNotice();
        var store = new FakeTaskStore();
        var calendar = Calendar(new FakeTaskItems(), notice, store);
        var said = 0;
        calendar.Changed += () => said++;

        calendar.Dispose();
        notice.Raise();
        store.Move();

        Assert.Equal(0, said);
    }

    // --- No Tasks -------------------------------------------------------------------------

    [Fact]
    public async Task Without_tasks_the_calendar_reads_off_and_never_changes()
    {
        var none = new NoCalendarTasks();
        ICalendarTaskReads calendar = none;
        var said = 0;
        ((ICalendarTaskChanges)none).Changed += () => said++;

        Assert.Same(CalendarTasksDto.Off, await calendar.ReadAsync(TheWeek, Ct));
        Assert.Equal(0, said);
    }

    // --- The registration -----------------------------------------------------------------

    [Fact]
    public void AddCalendarAdapters_answers_the_calendars_tasks_over_the_tasks_port_one_per_scope()
    {
        var services = new FakeTaskItems().RegisterIn(new ServiceCollection())
            .AddSingleton<ITaskChangeNotice, TaskChangeNotice>()
            .AddCalendarAdapters()
            .AddCalendarAdapters();
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ICalendarTaskReads));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        var port = first.ServiceProvider.GetRequiredService<ICalendarTaskReads>();

        Assert.IsType<TasksCalendarTasks>(port);
        Assert.Same(port, first.ServiceProvider.GetRequiredService<ICalendarTaskReads>());
        Assert.NotSame(port, second.ServiceProvider.GetRequiredService<ICalendarTaskReads>());
    }

    [Fact]
    public async Task AddCalendarAdapters_without_the_tasks_module_offers_the_calendar_no_tasks()
    {
        using var provider = new ServiceCollection()
            .AddCalendarAdapters()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var port = scope.ServiceProvider.GetRequiredService<ICalendarTaskReads>();

        Assert.IsType<NoCalendarTasks>(port);
        Assert.False((await port.ReadAsync(TheWeek, Ct)).Available);
    }

    private static TaskView Entry(
        string title,
        DateOnly? dueOn = null,
        EntryStatus status = EntryStatus.Ready,
        DateOnly? completedOn = null,
        Recurrence? recurrence = null,
        IReadOnlyList<string>? repoIds = null,
        IReadOnlyList<PlannedHoursDto>? hours = null) =>
        FakeTaskItems.Entry(title, dueOn, status, completedOn, recurrence, repoIds, hours);

    private sealed class FakeTaskStore : ITaskStore
    {
        public event Action? RootChanged;

        public string DefaultRootDirectory => "default";

        public string RootDirectory => "root";

        public bool IsDefaultRoot => true;

        public string DatabasePath => "backlog.db";

        public void Move() => RootChanged?.Invoke();

        public string? TryUseRoot(string? path) => null;

        public string? ResetToDefault() => null;
    }

    /// <summary>The adapter over <paramref name="tasks"/>, which answers the list it reads.</summary>
    private static TasksCalendarTasks Calendar(TaskHandlersDouble tasks, ITaskChangeNotice? notice = null, ITaskStore? store = null) =>
        new(tasks, notice, store);
}
