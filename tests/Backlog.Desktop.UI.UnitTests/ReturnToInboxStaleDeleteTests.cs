using Backlog.Modules.Inbox.Adapters;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;
using Backlog.Modules.Inbox.Features.ReturnToInbox;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Tests;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Taking a route back when the backlog refuses one of its entries' deletes as stale
/// (<c>tasks.stale_write</c>: somebody saved it since the undo's check): the undo answers
/// that refusal as it came and the item stays routed to its entries, so nothing reads as
/// taken back that was not. The Inbox command runs over the real backlog target and the
/// real inbox store; only the Tasks port is a double, the one that can be told to refuse.
/// </summary>
public sealed class ReturnToInboxStaleDeleteTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _temp = new("return-to-inbox-stale-delete");

    public void Dispose()
    {
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    [Fact]
    public async Task A_stale_task_delete_is_answered_as_it_came_and_the_item_stays_routed()
    {
        var tasks = new RecordingTaskItems { RefuseDeletesWith = StaleTaskWrites.StaleWrite };
        var entry = Guid.NewGuid();
        tasks.Held.Add((entry, "Routed entry"));
        var store = new SqliteInboxRepository(_temp.Path);
        var item = await RoutedAsync(store, "Routed thought", entry);

        using var services = Target(tasks);
        using var scope = services.CreateScope();
        var target = scope.ServiceProvider.GetRequiredService<IInboxBacklogTarget>();

        var result = await new ReturnToInboxCommandHandler(store, target, TimeProvider.System)
            .Handle(new ReturnToInboxCommand(item.Id, DeleteTasks: true), Ct);

        var refusal = Assert.IsType<Error>(result.Value);
        Assert.Equal(TaskEntryErrorCodes.StaleWrite, refusal.Code);
        Assert.Equal([entry], tasks.Deletes);
        await AssertStillRoutedAsync(store, item.Id, [entry]);
    }

    /// <summary>An item routed to <paramref name="entries"/>, stored.</summary>
    private static async Task<InboxItem> RoutedAsync(SqliteInboxRepository store, string title, params Guid[] entries)
    {
        var item = InboxItem.Capture(
            title,
            new InboxSource(InboxEnumMap.ManualChannel, null),
            sourceUrl: null,
            ContentKind.Text,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            replicaBacked: false);
        item.RouteToBacklog(entries, [], DateTimeOffset.UtcNow);
        await store.SaveAsync(item, Ct);

        return item;
    }

    private static async Task AssertStillRoutedAsync(SqliteInboxRepository store, Guid id, IReadOnlyList<Guid> entries)
    {
        var stored = await store.GetAsync(id, Ct);
        Assert.NotNull(stored);
        Assert.True(stored.IsRouted);
        Assert.Equal(entries, stored.Routing!.TaskIds);
    }

    /// <summary>The backlog target as the hosts compose it, over the given Tasks port.</summary>
    private static ServiceProvider Target(ITaskItems tasks)
    {
        var services = new ServiceCollection();
        services.AddSingleton(tasks);
        services.AddSingleton<IRepositoryDirectory>(new NoRepositories());

        services.AddInboxAdapters(ServiceLifetime.Scoped);
        // The Foundry transcriber AddInboxAdapters brings needs a client this test composes none of.
        services.RemoveAll<IInboxRecordingTranscriber>();

        return services.BuildServiceProvider();
    }

    private sealed class NoRepositories : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories { get; } = [];

        public TasksRepositoryRef? Resolve(string name) => null;

        public Result<TasksRepositoryRef> Register(string name) => throw new NotSupportedException();
    }
}
