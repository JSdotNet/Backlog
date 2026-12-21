using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.UnitTests.Plans.Storage;
using Backlog.Modules.Work.UnitTests.Storage;

namespace Backlog.Modules.Work.UnitTests.Tasks.Storage;

/// <summary>
/// Somebody can point the app at a different folder while it is open, so the
/// repository reads the root per call. These assert that it actually follows —
/// and, just as importantly, that it does not carry the old folder's tasks over.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class RootedSqliteTaskRepositoryTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-rooted-sqlite");
    private readonly string _first;
    private readonly string _second;
    private string _root;

    public RootedSqliteTaskRepositoryTests()
    {
        _first = _temp.Combine("first");
        _second = _temp.Combine("second");
        _root = _first;
    }

    [Fact]
    public async Task It_writes_into_the_root_that_is_current_when_it_is_called()
    {
        var repository = new RootedSqliteTaskRepository(() => _root);

        await repository.SaveAsync(new TaskItem("In the first folder", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        Assert.True(File.Exists(Path.Combine(_first, "backlog.db")));
        Assert.False(File.Exists(Path.Combine(_second, "backlog.db")));
    }

    /// <summary>The adapter only stores: the module's <c>SignalledTaskRepository</c> over it raises the change signal
    /// (local ADR 0085 §8), so a save here is just a save.</summary>
    [Fact]
    public async Task A_save_is_just_a_save()
    {
        var repository = new RootedSqliteTaskRepository(() => _root);

        await repository.SaveAsync(new TaskItem("Quiet", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        Assert.Single(await repository.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Moving_the_root_changes_which_database_is_read()
    {
        var repository = new RootedSqliteTaskRepository(() => _root);
        await repository.SaveAsync(new TaskItem("In the first folder", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        _root = _second;

        Assert.Empty(await repository.ListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(Path.Combine(_second, "backlog.db"), repository.DatabasePath);
    }

    [Fact]
    public async Task Moving_back_finds_the_tasks_again()
    {
        var repository = new RootedSqliteTaskRepository(() => _root);
        var task = new TaskItem("Still there", string.Empty, EntryType.Task);
        await repository.SaveAsync(task, TestContext.Current.CancellationToken);

        _root = _second;
        await repository.SaveAsync(new TaskItem("Somewhere else", string.Empty, EntryType.Task), TestContext.Current.CancellationToken);

        _root = _first;

        var only = Assert.Single(await repository.ListAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Still there", only.Title);
        Assert.NotNull(await repository.GetAsync(task.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void It_will_not_be_built_without_a_way_to_read_the_root()
    {
        Assert.Throws<ArgumentNullException>(() => new RootedSqliteTaskRepository(null!));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
