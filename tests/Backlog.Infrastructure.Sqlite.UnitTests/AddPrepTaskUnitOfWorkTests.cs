using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Extensions;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.SharedKernel.Handlers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// A prep task and the event's link to it are one unit of work (local ADR 0086 §5), sent through the
/// registered handlers of Events and Work over one <c>backlog.db</c>.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class AddPrepTaskUnitOfWorkTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-prep-task");
    private readonly ServiceProvider _provider;

    public AddPrepTaskUnitOfWorkTests()
    {
        _provider = new ServiceCollection()
            .AddLogging()
            .AddBacklogSqlite(_ => _temp.Path)
            .AddSingleton<IRepositoryDirectory, NoRepositories>()
            .AddTasksModule()
            .AddEventsModule()
            .AddEventsAdapters()
            .BuildServiceProvider();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ITaskRepository Tasks => _provider.GetRequiredService<ITaskRepository>();

    private IKnowledgeEventRepository Events => _provider.GetRequiredService<IKnowledgeEventRepository>();

    [Fact]
    public async Task A_prep_task_whose_link_cannot_be_saved_is_not_filed()
    {
        var id = await AddEventAsync();
        await RefuseEventUpdatesAsync();

        var added = await AddPrepTaskAsync(id, "Book hotel in Antwerp");

        Assert.Equal(HandlerTelemetry.Unexpected, Assert.IsType<Failure>(added.Value).Error);
        Assert.Empty(await Tasks.ListAsync(Token));
        Assert.Empty((await Events.GetAsync(id, Token))!.Tasks);
    }

    [Fact]
    public async Task A_prep_task_is_filed_and_linked_together()
    {
        var id = await AddEventAsync();

        var added = await AddPrepTaskAsync(id, "Book hotel in Antwerp");

        var listed = Assert.Single(Assert.IsType<Ok<KnowledgeEventDto>>(added.Value).Value.Tasks);
        Assert.Equal((TaskPurpose.Prep, "Book hotel in Antwerp", true), (listed.Purpose, listed.Title, listed.InBacklog));
        var filed = Assert.Single(await Tasks.ListAsync(Token));
        Assert.Equal(filed.Id.ToString("D"), Assert.Single((await Events.GetAsync(id, Token))!.Tasks).TaskId);
    }

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private async Task<Guid> AddEventAsync()
    {
        var techorama = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.CreateVersion7(), "Techorama Belgium").Value).Value;
        await Events.SaveAsync(techorama, Token);
        return techorama.Id;
    }

    private async Task<Result<KnowledgeEventDto>> AddPrepTaskAsync(Guid id, string title)
    {
        await using var scope = _provider.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<AddPrepTask.Command, Result<KnowledgeEventDto>>>()
            .Handle(new AddPrepTask.Command(id, title), Token);
    }

    /// <summary>Makes the database refuse every update of an event: the link's save, after the task's.</summary>
    private async Task RefuseEventUpdatesAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(_temp.Path, "backlog.db")};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TRIGGER refuse_event_update BEFORE UPDATE ON events_knowledge_events BEGIN SELECT RAISE(ABORT, 'refused'); END;";
        await command.ExecuteNonQueryAsync(Token);
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories => [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }
}
