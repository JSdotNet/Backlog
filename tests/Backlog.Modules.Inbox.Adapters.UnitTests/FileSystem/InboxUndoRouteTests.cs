using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem;

/// <summary>
/// Undoing "Move to backlog", carried through Tasks' real delete into a real
/// store: the entries a route made go, all of them — unless one has started, in
/// which case none does and the refusal names it.
/// </summary>
public sealed class InboxUndoRouteTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-inbox-undo");

    private string _root => _temp.Path;

    private readonly ServiceProvider _provider;

    public InboxUndoRouteTests()
    {
        _provider = new ServiceCollection()
            .AddSingleton<ITaskRepository>(new RootedSqliteTaskRepository(() => _root))
            .AddSingleton<ITaskReads>(new SqliteTaskReads(() => _root))
            .AddSingleton<IRepositoryDirectory, NoRepositories>()
            .AddTasksModule()
            .BuildServiceProvider();
    }

    private TaskHandlersDouble Tasks => new ModuleTasks(_provider);

    private InboxBacklogTarget Target => new(Tasks, Tasks, Tasks, Tasks, new NoRepositories());

    [Fact]
    public async Task Draft_and_ready_entries_are_deleted_and_an_entry_already_gone_is_no_reason_to_refuse()
    {
        var draft = await TaskAsync("# Call the dentist\n`task` `!draft`\n");
        var ready = await TaskAsync("# Book the follow-up\n`task` `!ready`\n");
        var kept = await TaskAsync("# Something else\n`task` `!ready`\n");

        var result = await Target.DeleteRoutedTasksAsync([draft.Id, ready.Id, Guid.CreateVersion7()], TestContext.Current.CancellationToken);

        Assert.IsType<Ok>(result.Value);
        var left = await Tasks.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([kept.Id], left.Select(task => task.Id));
    }

    [Fact]
    public async Task One_started_entry_refuses_the_lot_by_its_title_and_deletes_nothing()
    {
        var draft = await TaskAsync("# Call the dentist\n`task` `!draft`\n");
        var started = await TaskAsync("# Book the follow-up\n`task` `!in-progress`\n");

        var result = await Target.DeleteRoutedTasksAsync([draft.Id, started.Id], TestContext.Current.CancellationToken);

        var error = Assert.IsType<Failure>(result.Value).Error;
        Assert.Equal(InboxErrors.UndoTaskStartedCode, error.Code);
        Assert.Equal("Can't undo — Book the follow-up has started", error.Message);
        var left = await Tasks.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, left.Count);
    }

    [Theory]
    [InlineData("!done")]
    [InlineData("!archived")]
    public async Task A_finished_entry_counts_as_started(string status)
    {
        var finished = await TaskAsync($"# Call the dentist\n`task` `{status}`\n");

        var result = await Target.DeleteRoutedTasksAsync([finished.Id], TestContext.Current.CancellationToken);

        Assert.Equal(InboxErrors.UndoTaskStartedCode, Assert.IsType<Failure>(result.Value).Error.Code);
    }

    /// <summary>Done now's undo: the entry it made was born Done and ticked, so
    /// Done is no reason to refuse — archived still is.</summary>
    [Fact]
    public async Task Done_nows_undo_deletes_the_done_entry_it_made_but_not_an_archived_one()
    {
        var done = await TaskAsync("# Reply to Sam\n`task` `!done` `completed:2026-11-11`\n");
        var archived = await TaskAsync("# Reply to Ann\n`task` `!archived` `completed:2026-11-11`\n");

        var refused = await Target.DeleteRoutedTasksAsync([archived.Id], madeDone: true, TestContext.Current.CancellationToken);
        var deleted = await Target.DeleteRoutedTasksAsync([done.Id], madeDone: true, TestContext.Current.CancellationToken);

        Assert.Equal(InboxErrors.UndoTaskStartedCode, Assert.IsType<Failure>(refused.Value).Error.Code);
        Assert.IsType<Ok>(deleted.Value);
        var left = await Tasks.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([archived.Id], left.Select(task => task.Id));
    }

    private async Task<TaskView> TaskAsync(string text)
    {
        var saved = await Tasks.SaveFromTextAsync(null, text, 0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(saved is Ok<SaveTaskFromText.Response>, saved is Failure failure ? failure.Error.Message : null);
        return Assert.IsType<Ok<SaveTaskFromText.Response>>(saved.Value).Value.Entry;
    }

    public void Dispose()
    {
        _provider.Dispose();
        _temp.Dispose();
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories => [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new InvalidOperationException("An undo never registers a repository.");
    }
}
