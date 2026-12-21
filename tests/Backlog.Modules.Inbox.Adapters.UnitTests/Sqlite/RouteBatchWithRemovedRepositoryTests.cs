using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Adapters.FileSystem;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Features.RouteBatchToBacklog;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Inbox.Adapters.UnitTests.Sqlite;

/// <summary>
/// A batch route as the desktop runs it: the command over the SQLite store in a
/// temporary folder and the real backlog target, with only the Tasks facade and
/// the workspace's repository registry standing in. What it pins is that an item
/// assigned to a repository removed since is named and left in the Inbox, the
/// rest still go, and the registry is never asked to bring the repository back.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class RouteBatchWithRemovedRepositoryTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-inbox-batch-tests");

    [Fact]
    public async Task A_repository_removed_since_the_item_was_assigned()
    {
        // Given one item assigned to a repository since removed, beside one whose repository is still there
        var store = new SqliteInboxRepository(_temp.Path);
        var stale = Captured("Assigned before the repository went");
        stale.SetRepoIds(["gone/away"]);
        var other = Captured("Still has its repository");
        other.SetRepoIds(["JSdotNet/Backlog"]);
        await store.SaveAsync(stale, TestContext.Current.CancellationToken);
        await store.SaveAsync(other, TestContext.Current.CancellationToken);
        var workspace = new Workspace("JSdotNet/Backlog");
        var tasks = new RecordingTaskItems(existing: 0);
        var handler = new RouteBatchToBacklogCommandHandler(
            store, store, new InboxBacklogTarget(tasks, tasks, tasks, tasks, workspace), new FakeTimeProvider(Noon));

        // When both are routed to the backlog in one batch
        var result = await handler.Handle(new RouteBatchToBacklogCommand([stale.Id, other.Id]), TestContext.Current.CancellationToken);

        // Then the other is routed, the stale one fails naming its repository, and no repository is registered
        var batch = Assert.IsType<Ok<InboxBatchRoutedDto>>(result.Value).Value;
        Assert.Equal([other.Id], batch.Routed.Select(routed => routed.InboxItemId));
        var named = Assert.Single(batch.Failed);
        Assert.Equal((stale.Id, "inbox.batch.unknown_repository"), (named.Id, named.Error.Code));
        Assert.Contains("gone/away", named.Error.Message, StringComparison.Ordinal);

        Assert.Equal(InboxStatus.Triaged, (await store.GetAsync(other.Id, TestContext.Current.CancellationToken))!.Status);
        Assert.Null((await store.GetAsync(stale.Id, TestContext.Current.CancellationToken))!.Routing);
        Assert.Empty(workspace.Registered);
        Assert.Null(workspace.Resolve("gone/away"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    private static InboxItem Captured(string title) =>
        InboxItem.FromCapture(
            Guid.CreateVersion7(),
            title,
            new InboxSource("mobile", Person: null),
            sourceUrl: null,
            ContentKind.Text,
            capturedAt: Noon,
            receivedAt: Noon.AddMinutes(5));

    /// <summary>The workspace's repository registry: a fixed set, and a record of
    /// anything a caller asked it to register — which a batch never may.</summary>
    private sealed class Workspace(params string[] ids) : IRepositoryDirectory
    {
        private readonly List<TasksRepositoryRef> _repositories =
            [.. ids.Select(id => new TasksRepositoryRef(id.Split('/')[1], id.Split('/')[0], id.Split('/')[1]))];

        public List<string> Registered { get; } = [];

        public IReadOnlyList<TasksRepositoryRef> Repositories => _repositories;

        public TasksRepositoryRef? Resolve(string name) =>
            _repositories.FirstOrDefault(repository => string.Equals(repository.Id, name, StringComparison.OrdinalIgnoreCase));

        public Result<TasksRepositoryRef> Register(string name)
        {
            Registered.Add(name);
            var registered = new TasksRepositoryRef(name.Split('/')[^1], name.Split('/')[0], name.Split('/')[^1]);
            _repositories.Add(registered);
            return registered;
        }
    }
}
