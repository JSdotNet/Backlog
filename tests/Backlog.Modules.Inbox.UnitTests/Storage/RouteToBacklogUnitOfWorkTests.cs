using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Extensions;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Inbox.Storage;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.UnitTests.Storage;

/// <summary>
/// A route that Work refuses part-way, by its answer and not by an exception, sent through the registered
/// handlers over one <c>backlog.db</c>: the unit of work takes back the entries made before it (local ADR 0086 §5).
/// </summary>
public sealed class RouteToBacklogUnitOfWorkTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly Error Refusal = Error.Validation("entry.refused", "Work refused the entry.");

    private readonly TemporaryDirectory _temp = new("backlog-inbox-route-unit-of-work");
    private readonly RefuseTheSecondSave _refusal = new();
    private readonly ServiceProvider _provider;

    public RouteToBacklogUnitOfWorkTests()
    {
        var inbox = new SqliteInboxRepository(_temp.Path);
        var services = new ServiceCollection()
            .AddSingleton<IUnitOfWorkFactory>(new SqliteUnitOfWorkFactory(() => inbox.DatabasePath))
            .AddSingleton<ITaskRepository>(new SqliteTaskRepository(_temp.Path))
            .AddSingleton<ITaskReads>(new SqliteTaskReads(() => _temp.Path))
            .AddSingleton<IRepositoryDirectory, NoRepositories>()
            .AddTasksModule()
            .AddSingleton<IInboxItemRepository>(inbox)
            .AddSingleton<IInboxOrganizerRepository>(inbox)
            .AddInboxModule()
            .AddScoped<IInboxBacklogTarget, InboxBacklogTarget>();

        var save = services.Single(descriptor => descriptor.ServiceType == typeof(ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>));
        services.AddScoped<ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>>(
            provider => _refusal.Over((ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>)save.ImplementationFactory!(provider)));
        _provider = services.BuildServiceProvider();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_route_refused_part_way_leaves_no_task_and_an_unrouted_item()
    {
        var items = _provider.GetRequiredService<IInboxItemRepository>();
        var item = InboxItem.Capture("Ship it", new InboxSource("web", null), null, ContentKind.Text, Noon, Noon, replicaBacked: false);
        item.SetRepoIds(["a/one", "a/two"]);
        await items.SaveAsync(item, Token);

        await using var scope = _provider.CreateAsyncScope();
        var routed = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<RouteToBacklog.Command, Result<InboxRoutedDto>>>()
            .Handle(new RouteToBacklog.Command(item.Id), Token);

        Assert.Equal(Refusal, Assert.IsType<Failure>(routed.Value).Error);
        Assert.Equal(1, _refusal.Saved);
        Assert.Empty(await _provider.GetRequiredService<ITaskRepository>().ListAsync(Token));
        Assert.False((await items.GetAsync(item.Id, Token))!.IsRouted);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _temp.Dispose();
    }

    /// <summary>Work's own save for the first entry, a refusal for the second.</summary>
    // Differs from ModuleTasks: wraps the one registered save and refuses its second call, so Work's own handler makes the first.
    private sealed class RefuseTheSecondSave : ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>
    {
        private ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>>? _inner;

        /// <summary>How many entries Work saved.</summary>
        public int Saved { get; private set; }

        public RefuseTheSecondSave Over(ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> inner)
        {
            _inner = inner;
            return this;
        }

        public async Task<Result<SaveTaskFromText.Response>> Handle(SaveTaskFromText.Command command, CancellationToken cancellationToken = default)
        {
            if (Saved == 1) return Refusal;

            var saved = await _inner!.Handle(command, cancellationToken);
            Assert.IsType<Ok<SaveTaskFromText.Response>>(saved.Value);
            Saved++;
            return saved;
        }
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories => [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }
}
