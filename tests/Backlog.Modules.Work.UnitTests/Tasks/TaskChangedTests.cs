using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.SharedKernel.Handlers;
using Backlog.Tests;

using JSdotNet.Domain.Entities;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// The events a task raises (<c>.devbook/domain/work/domain.md#taskchanged</c>, local ADR 0086 §6):
/// one <see cref="TaskChanged"/> per save, a <see cref="TaskStatusChanged"/> where the status moves
/// and none for a task read back. The command that saved it hands them on inside its unit of work,
/// and the screens and the sync loop hear of it once, after the commit.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class TaskChangedTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private readonly TemporaryDirectory _temp = new("backlog-task-changed");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    // --- The aggregate ------------------------------------------------------

    [Fact]
    public void A_task_raises_one_TaskChanged_however_many_behaviours_ran()
    {
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        Assert.Equal([new TaskChanged(task.Id)], Drain(task));

        task.Rename("Book the big venue");
        task.SetOrder(3);
        task.MarkDeleted();

        Assert.Equal([new TaskChanged(task.Id)], Drain(task));
    }

    [Fact]
    public void A_status_move_raises_TaskStatusChanged_and_no_TaskChanged_beside_it()
    {
        var task = Stored();

        task.OverrideStatus(EntryStatus.InProgress, Today);
        task.Rename("Moved, then renamed");

        Assert.Equal([new TaskStatusChanged(task.Id, EntryStatus.Draft, EntryStatus.InProgress)], Drain(task));
    }

    [Fact]
    public void A_status_set_to_the_one_it_has_is_a_change_but_no_move()
    {
        var task = Stored();

        task.OverrideStatus(task.Status, Today);

        Assert.Equal([new TaskChanged(task.Id)], Drain(task));
    }

    /// <summary>A usage record moves no stamp, and the count on screen still follows it.</summary>
    [Fact]
    public void Recording_usage_raises_TaskChanged()
    {
        var task = Stored();

        task.RecordUsage("copied");

        Assert.Equal([new TaskChanged(task.Id)], Drain(task));
    }

    [Fact]
    public void A_refused_change_raises_nothing()
    {
        var task = Stored();

        Assert.IsType<Failure>(task.SetEffort(-1).Value);

        Assert.Empty(task.DomainEvents);
    }

    [Fact]
    public async Task A_task_read_from_the_store_carries_no_event()
    {
        var store = new SqliteTaskRepository(_temp.Path);
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        task.OverrideStatus(EntryStatus.Done, Today);
        await store.SaveAsync(task, Cancellation);

        Assert.Empty((await store.GetAsync(task.Id, Cancellation))!.DomainEvents);
        Assert.Empty(Assert.Single(await store.ListAsync(Cancellation)).DomainEvents);
    }

    // --- The save -----------------------------------------------------------

    [Fact]
    public async Task A_task_save_hands_its_event_on_inside_the_unit_of_work_and_is_heard_after_the_commit()
    {
        await using var host = new Host(_temp.Path);

        var saved = await host.Tasks.SaveFromTextAsync(null, "# Book the venue\n`task`\n", 0, cancellationToken: Cancellation);

        var id = Assert.IsType<Ok<SaveTaskFromText.Response>>(saved.Value).Value.Entry.Id;
        Assert.Contains((new TaskChanged(id), true), host.Probe.Handled);
        Assert.All(host.Probe.Handled, handled => Assert.True(handled.InUnitOfWork));
        Assert.Equal(["screens, unit of work open: False", "sync, unit of work open: False"], host.Heard);
    }

    /// <summary>The proof that the event is handed on before the commit: a handler's refusal takes
    /// the save with it, and nobody hears of a task that was never stored.</summary>
    [Fact]
    public async Task A_handler_that_refuses_the_event_takes_the_save_back_and_nothing_is_heard()
    {
        await using var host = new Host(_temp.Path);
        host.Probe.Refuse = true;

        var saved = await host.Tasks.SaveFromTextAsync(null, "# Book the venue\n`task`\n", 0, cancellationToken: Cancellation);

        Assert.IsType<Failure>(saved.Value);
        Assert.Empty(await host.Store.ListAsync(Cancellation));
        Assert.Empty(host.Heard);
    }

    [Fact]
    public async Task A_status_command_hands_on_the_move()
    {
        await using var host = new Host(_temp.Path);
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        await host.Store.SaveAsync(task, Cancellation);

        var moved = await host.Tasks.Handler<ICommandHandler<ChangeTaskStatus.Command, Result<ChangeTaskStatus.Response>>>()
            .Handle(new ChangeTaskStatus.Command(task.Id, EntryStatus.Ready), Cancellation);

        Assert.IsType<Ok<ChangeTaskStatus.Response>>(moved.Value);
        Assert.Equal([(new TaskStatusChanged(task.Id, EntryStatus.Draft, EntryStatus.Ready), true)], host.Probe.Handled);
        Assert.Equal(2, host.Heard.Count);
    }

    [Fact]
    public async Task A_command_that_saves_two_tasks_is_heard_once_by_each_listener()
    {
        await using var host = new Host(_temp.Path);
        TaskItem[] tasks = [.. new[] { "First", "Second", "Third" }.Select(title => new TaskItem(title, string.Empty, EntryType.Task))];
        foreach (var task in tasks) await host.Store.SaveAsync(task, Cancellation);

        // The one already at the top keeps its order and is not saved.
        Assert.IsType<Ok>((await host.Tasks.ReorderAsync([.. tasks.Select(task => task.Id)], Cancellation)).Value);

        Assert.Equal(2, host.Probe.Handled.Count);
        Assert.Equal(["screens, unit of work open: False", "sync, unit of work open: False"], host.Heard);
    }

    [Fact]
    public async Task A_usage_record_and_a_delete_are_heard_too()
    {
        await using var host = new Host(_temp.Path);
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        await host.Store.SaveAsync(task, Cancellation);

        await host.Tasks.RecordUsageAsync(task.Id, "copied", Cancellation);
        Assert.Equal(2, host.Heard.Count);

        Assert.IsType<Ok>((await host.Tasks.DeleteAsync(task.Id, Cancellation)).Value);
        Assert.Equal(4, host.Heard.Count);
    }

    [Fact]
    public async Task A_save_refused_as_stale_is_not_heard()
    {
        await using var host = new Host(_temp.Path);
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        await host.Store.SaveAsync(task, Cancellation);

        var stale = await host.Tasks.SaveFromTextAsync(
            task.Id, "# Overwritten\n`task`\n", 0, task.UpdatedAt.AddMinutes(-1), Cancellation);

        Assert.IsType<Failure>(stale.Value);
        Assert.Empty(host.Heard);
    }

    /// <summary>A task as the store hands it out: stored before, carrying no event.</summary>
    private static TaskItem Stored()
    {
        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        task.LoadStamps(task.UpdatedAt, null);
        return task;
    }

    private static IReadOnlyCollection<IDomainEvent> Drain(TaskItem task) =>
        ((IVersionedAggregateRoot)task).DequeueEvents().Events;

    /// <summary>The module over the real store and its unit of work, with one more handler that
    /// records where each event reached it.</summary>
    private sealed class Host : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        public Host(string root)
        {
            var store = new RootedSqliteTaskRepository(() => root);
            Store = store;
            _provider = new ServiceCollection()
                .AddSingleton<ITaskRepository>(store)
                .AddSingleton<ITaskReads>(new SqliteTaskReads(() => root))
                .AddSingleton<IRepositoryDirectory>(new FakeRepositoryDirectory())
                .AddSingleton<IUnitOfWorkFactory>(new SqliteUnitOfWorkFactory(() => store.DatabasePath))
                .AddSingleton(Probe)
                .AddTasksModule()
                .AddEventHandlers(handlers => handlers
                    .AddScoped<IDomainEventHandler<TaskChanged>, Probing>()
                    .AddScoped<IDomainEventHandler<TaskStatusChanged>, Probing>())
                .BuildServiceProvider();
            Tasks = new ModuleTasks(_provider);
            _provider.GetRequiredService<ITaskChangeNotice>().Changed += () => Hear("screens");
            _provider.GetRequiredService<LocalTaskChanges>().Changed += () => Hear("sync");
        }

        public ITaskRepository Store { get; }

        public ModuleTasks Tasks { get; }

        public Probe Probe { get; } = new();

        public List<string> Heard { get; } = [];

        public ValueTask DisposeAsync() => _provider.DisposeAsync();

        private void Hear(string who) => Heard.Add($"{who}, unit of work open: {UnitOfWork.Current is not null}");
    }

    private sealed class Probe
    {
        public List<(IDomainEvent Event, bool InUnitOfWork)> Handled { get; } = [];

        public bool Refuse { get; set; }
    }

    private sealed class Probing(Probe probe) : IDomainEventHandler<TaskChanged>, IDomainEventHandler<TaskStatusChanged>
    {
        public Task<Result> Handle(TaskChanged domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

        public Task<Result> Handle(TaskStatusChanged domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

        Task<Result> IDomainEventHandler.Handle(IDomainEvent domainEvent, CancellationToken cancellationToken) => Record(domainEvent);

        private Task<Result> Record(IDomainEvent domainEvent)
        {
            probe.Handled.Add((domainEvent, UnitOfWork.Current is not null));
            return Task.FromResult<Result>(probe.Refuse ? Result.Failure(Error.Validation("test.refused", "Refused.")) : Result.Success());
        }
    }
}
