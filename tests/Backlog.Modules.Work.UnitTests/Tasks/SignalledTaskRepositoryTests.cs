using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;

namespace Backlog.Modules.Work.UnitTests.Tasks;

/// <summary>
/// The module raises the task change signal after the save, over whichever store the host composed, and the store
/// raises nothing (local ADR 0085 §8). Every head registers its store behind this repository, which is what makes it
/// the one place every task write is announced.
/// </summary>
public sealed class SignalledTaskRepositoryTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A save is announced after it has landed, so a listener that reads the store on the signal finds the
    /// row.</summary>
    [Fact]
    public async Task A_save_raises_the_change_signal_once_the_row_is_there()
    {
        var signal = new TaskChangeSignal();
        var repository = new SignalledTaskRepository(new Store(), signal);
        var task = new TaskItem("Announced", string.Empty, EntryType.Task);

        TaskItem? seenOnSignal = null;
        signal.Changed += () => seenOnSignal = repository.GetAsync(task.Id, Cancel).GetAwaiter().GetResult();

        await repository.SaveAsync(task, Cancel);

        Assert.NotNull(seenOnSignal);
        Assert.Equal("Announced", seenOnSignal.Title);
    }

    /// <summary>Several tasks saved together are one write and one signal, so a drag that re-ranks a dozen rows
    /// reloads the list once — and the signal still comes after every row has landed.</summary>
    [Fact]
    public async Task Saving_several_raises_the_change_signal_once_after_all_of_them()
    {
        var signal = new TaskChangeSignal();
        var repository = new SignalledTaskRepository(new Store(), signal);
        TaskItem[] tasks =
        [
            new("One", string.Empty, EntryType.Task),
            new("Two", string.Empty, EntryType.Task),
            new("Three", string.Empty, EntryType.Task),
        ];

        var raised = 0;
        var seenOnSignal = 0;
        signal.Changed += () =>
        {
            raised++;
            seenOnSignal = repository.ListAsync(Cancel).GetAwaiter().GetResult().Count;
        };

        await repository.SaveManyAsync(tasks, Cancel);

        Assert.Equal(1, raised);
        Assert.Equal(3, seenOnSignal);
    }

    [Fact]
    public async Task Saving_none_raises_nothing()
    {
        var signal = new TaskChangeSignal();
        var repository = new SignalledTaskRepository(new Store(), signal);
        var raised = 0;
        signal.Changed += () => raised++;

        await repository.SaveManyAsync([], Cancel);

        Assert.Equal(0, raised);
    }

    /// <summary>A write the store refuses did not land, so nothing is announced.</summary>
    [Fact]
    public async Task A_refused_write_raises_nothing()
    {
        var signal = new TaskChangeSignal();
        var repository = new SignalledTaskRepository(new Store { Refuses = true }, signal);
        var raised = 0;
        signal.Changed += () => raised++;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.SaveAsync(new TaskItem("Refused", string.Empty, EntryType.Task), Cancel));

        Assert.Equal(0, raised);
    }

    /// <summary>The pull's writes run inside <see cref="TaskChangeSignal.Suppress"/>, so a merged replica is not
    /// heard as a local edit and starts no further sync cycle.</summary>
    [Fact]
    public async Task A_write_inside_a_suppression_raises_nothing()
    {
        var signal = new TaskChangeSignal();
        var repository = new SignalledTaskRepository(new Store(), signal);
        var raised = 0;
        signal.Changed += () => raised++;

        using (signal.Suppress())
        {
            await repository.SaveAsync(new TaskItem("Pulled", string.Empty, EntryType.Task), Cancel);
        }

        Assert.Equal(0, raised);
    }

    /// <summary>Without a signal — a head or a test that composed none — a save is just a save.</summary>
    [Fact]
    public async Task A_repository_without_a_signal_saves_as_before()
    {
        var repository = new SignalledTaskRepository(new Store());

        await repository.SaveAsync(new TaskItem("Quiet", string.Empty, EntryType.Task), Cancel);

        Assert.Single(await repository.ListAsync(Cancel));
    }

    [Fact]
    public void It_will_not_be_built_without_a_store()
    {
        Assert.Throws<ArgumentNullException>(() => new SignalledTaskRepository(null!));
    }

    /// <summary>A store that keeps tasks in memory and raises nothing, or refuses every write.</summary>
    // Differs from InMemoryTaskRepository: can refuse every write, to show a refused write announces nothing.
    private sealed class Store : ITaskRepository
    {
        private readonly Dictionary<Guid, TaskItem> _tasks = [];

        public bool Refuses { get; init; }

        public Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
        {
            if (Refuses) throw new InvalidOperationException("The store refused the write.");

            _tasks[task.Id] = task;
            return Task.CompletedTask;
        }

        public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_tasks.GetValueOrDefault(id));

        public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
            GetAsync(id, cancellationToken);

        public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TaskItem>>([.. _tasks.Values]);

        public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
            ListAsync(cancellationToken);
    }
}
