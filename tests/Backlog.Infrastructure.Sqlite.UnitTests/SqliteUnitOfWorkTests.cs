using Backlog.Modules.Events.Adapters.Sqlite;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Adapters.Sqlite;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Features.RouteToBacklog;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.Sqlite;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.Adapters.Sqlite;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// One command, one connection to <c>backlog.db</c> and one transaction (local ADR 0086 §5 and §8):
/// every store of Work, Inbox, Events, Notifications and Sessions writes through the
/// <see cref="SqliteUnitOfWork"/> current on its flow, so its writes commit together or not at all.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteUnitOfWorkTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.NewGuid();

    private readonly TemporaryDirectory _temp = new("backlog-unit-of-work");
    private readonly SqliteTaskRepository _tasks;
    private readonly SqliteInboxRepository _inbox;
    private readonly SqliteKnowledgeEventRepository _events;
    private readonly SqliteNotificationRepository _notifications;
    private readonly SqliteModelPriceStore _prices;

    public SqliteUnitOfWorkTests()
    {
        _tasks = new SqliteTaskRepository(_temp.Path);
        _inbox = new SqliteInboxRepository(_temp.Path);
        _events = new SqliteKnowledgeEventRepository(_temp.Path);
        _notifications = new SqliteNotificationRepository(_temp.Path);
        _prices = new SqliteModelPriceStore(_temp.Path);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// While a unit of work is current no store opens a connection of its own: each reads back what
    /// the others wrote and not yet committed, which only the one connection can see, and a
    /// connection outside it sees none of it until the commit.
    /// </summary>
    [Fact]
    public async Task No_store_opens_its_own_connection_while_a_unit_of_work_is_current()
    {
        await WarmUpAsync();

        var task = new TaskItem("Book the venue", string.Empty, EntryType.Task);
        var item = Capture("Call the plumber");
        var knowledgeEvent = Assert.IsType<Ok<KnowledgeEvent>>(KnowledgeEvent.Create(Guid.CreateVersion7(), "DotNext 2026").Value).Value;
        var notification = Alert();

        var work = new SqliteUnitOfWork(_tasks.DatabasePath);
        await using (work)
        {
            await _tasks.SaveAsync(task, Token);
            await _inbox.SaveAsync(item, Token);
            await _events.SaveAsync(knowledgeEvent, Token);
            await _notifications.SaveAsync(notification, Token);
            await _prices.SaveAsync(new ModelPriceTable([new ModelPrice("claude-opus-5-5", 5m, 25m, null, null)]), Token);

            Assert.True(work.HasBegun);
            Assert.Equal(0, await CountOutsideAsync());

            Assert.NotNull(await _tasks.GetAsync(task.Id, Token));
            Assert.NotNull(await _inbox.GetAsync(item.Id, Token));
            Assert.NotNull(await _events.GetAsync(knowledgeEvent.Id, Token));
            Assert.NotNull(await _notifications.GetAsync(notification.Id, Token));
            Assert.Single((await _prices.GetAsync(Token)).Prices);

            await work.CommitAsync(Token);
        }

        Assert.Equal(5, await CountOutsideAsync());
        Assert.Equal(
            ["task", "inbox-item", "knowledge-event", "notification"],
            work.Tracked.Select(aggregate => aggregate.Kind));
    }

    [Fact]
    public async Task A_unit_of_work_disposed_without_its_commit_leaves_none_of_its_writes()
    {
        await WarmUpAsync();

        await using (new SqliteUnitOfWork(_tasks.DatabasePath))
        {
            await _tasks.SaveAsync(new TaskItem("Book the venue", string.Empty, EntryType.Task), Token);
            await _inbox.SaveAsync(Capture("Call the plumber"), Token);
            await _notifications.SaveAsync(Alert(), Token);
            await _prices.SaveAsync(new ModelPriceTable([new ModelPrice("claude-opus-5-5", 5m, 25m, null, null)]), Token);
        }

        Assert.Equal(0, await CountOutsideAsync());
        Assert.Empty(await _tasks.ListAsync(Token));
    }

    /// <summary>A command's change set is recorded in its one transaction, so a rolled-back command
    /// leaves no change set behind (local ADR 0086 §7 and §8).</summary>
    [Fact]
    public async Task A_rolled_back_command_leaves_no_change_set()
    {
        await WarmUpAsync();

        await using (new SqliteUnitOfWork(_tasks.DatabasePath))
        using (ChangeContext.Begin(ChangeActor.Person, "Never committed"))
        {
            await _tasks.SaveAsync(new TaskItem("Book the venue", string.Empty, EntryType.Task), Token);
        }

        Assert.Equal(0, await ScalarOutsideAsync("SELECT COUNT(*) FROM change_sets WHERE label = 'Never committed';"));
    }

    /// <summary>
    /// The task the route writes first and the item it saves second are one unit of work, so a
    /// refused second write leaves neither the task nor a routed item. Run through the handler
    /// pipeline: its unit-of-work step rolls back before the errors step answers the failure.
    /// </summary>
    [Fact]
    public async Task RouteToBacklog_leaves_neither_tasks_nor_a_routed_item_when_its_second_write_fails()
    {
        var item = Capture("Call the plumber");
        await _inbox.SaveAsync(item, Token);
        await RefuseItemUpdatesAsync();

        var services = new ServiceCollection()
            .AddSingleton<IUnitOfWorkFactory>(new SqliteUnitOfWorkFactory(() => _tasks.DatabasePath))
            .AddHandlers(handlers => handlers.AddScoped<ICommandHandler<RouteToBacklogCommand, Result<InboxRoutedDto>>>(
                _ => new RouteToBacklogCommandHandler(_inbox, new TaskTarget(_tasks), TimeProvider.System)));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var routed = await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<RouteToBacklogCommand, Result<InboxRoutedDto>>>()
            .Handle(new RouteToBacklogCommand(item.Id), Token);

        Assert.Equal(HandlerTelemetry.Unexpected, Assert.IsType<Failure>(routed.Value).Error);
        Assert.Empty(await _tasks.ListAsync(Token));
        var kept = Assert.IsType<InboxItem>(await _inbox.GetAsync(item.Id, Token));
        Assert.False(kept.IsRouted);
        Assert.Equal(InboxStatus.Unprocessed, kept.Status);
    }

    /// <summary>The same refusal with no unit of work current: the first write had committed on its
    /// own, which is what the test above proves the unit of work prevents.</summary>
    [Fact]
    public async Task Without_a_unit_of_work_the_same_refusal_leaves_the_task_behind()
    {
        var item = Capture("Call the plumber");
        await _inbox.SaveAsync(item, Token);
        await RefuseItemUpdatesAsync();

        var router = new RouteToBacklogCommandHandler(_inbox, new TaskTarget(_tasks), TimeProvider.System);

        await Assert.ThrowsAsync<SqliteException>(() => router.Handle(new RouteToBacklogCommand(item.Id), Token));

        Assert.Single(await _tasks.ListAsync(Token));
    }

    /// <summary>A follow-up task saved with the close of the notification it answers commits as one,
    /// or neither does.</summary>
    [Fact]
    public async Task A_task_save_with_its_notification_close_is_atomic()
    {
        var notification = Alert();
        await _notifications.SaveAsync(notification, Token);

        // The close, the second write, is refused by the database; the task written first goes with it.
        await RefuseAsync("CREATE TRIGGER refuse_close BEFORE UPDATE ON notifications BEGIN SELECT RAISE(ABORT, 'refused'); END;");
        var refused = FollowUp(notification.Id);
        await using (new SqliteUnitOfWork(_tasks.DatabasePath))
        {
            await _tasks.SaveAsync(refused, Token);
            Assert.IsType<Ok>(notification.Close(Owner, "Filed", Noon).Value);
            await Assert.ThrowsAsync<SqliteException>(() => _notifications.SaveAsync(notification, Token));
        }

        Assert.Null(await _tasks.GetAsync(refused.Id, Token));
        Assert.True((await _notifications.GetAsync(notification.Id, Token))!.IsOpen);
        await RefuseAsync("DROP TRIGGER refuse_close;");

        var filed = FollowUp(notification.Id);
        var reopened = (await _notifications.GetAsync(notification.Id, Token))!;
        await using (var work = new SqliteUnitOfWork(_tasks.DatabasePath))
        {
            await _tasks.SaveAsync(filed, Token);
            Assert.IsType<Ok>(reopened.Close(Owner, "Filed", Noon).Value);
            await _notifications.SaveAsync(reopened, Token);
            await work.CommitAsync(Token);
        }

        Assert.NotNull(await _tasks.GetAsync(filed.Id, Token));
        Assert.Equal(NotificationState.Closed, (await _notifications.GetAsync(notification.Id, Token))!.State);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    /// <summary>Creates every store's tables first, so the counts below read tables that exist.</summary>
    private async Task WarmUpAsync()
    {
        await _tasks.ListAsync(Token);
        await _inbox.GetAsync(Guid.Empty, Token);
        await _events.GetAsync(Guid.Empty, Token);
        await _notifications.GetAsync(Guid.Empty, Token);
        await _prices.GetAsync(Token);
        await ScalarOutsideAsync("SELECT 0;");
    }

    private Task<long> CountOutsideAsync() => ScalarOutsideAsync(
        """
        SELECT (SELECT COUNT(*) FROM tasks)
             + (SELECT COUNT(*) FROM inbox_items)
             + (SELECT COUNT(*) FROM events_knowledge_events)
             + (SELECT COUNT(*) FROM notifications)
             + (SELECT COUNT(*) FROM model_prices);
        """);

    /// <summary>Reads on a connection of its own, made here and not through any store, so it sees
    /// only what is committed.</summary>
    private async Task<long> ScalarOutsideAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_tasks.DatabasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Token), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Makes the database refuse every update of an inbox item: the route's second write.</summary>
    private Task RefuseItemUpdatesAsync() =>
        RefuseAsync("CREATE TRIGGER refuse_item_update BEFORE UPDATE ON inbox_items BEGIN SELECT RAISE(ABORT, 'refused'); END;");

    /// <summary>Runs <paramref name="sql"/> on a connection of its own: a trigger that refuses a write, or its removal.</summary>
    private async Task RefuseAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_tasks.DatabasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    private static TaskItem FollowUp(Guid notificationId) => new(
        Guid.NewGuid(), "Follow-up: book the venue", string.Empty, EntryType.Prompt, EntryStatus.Ready, Priority.Medium,
        null, null, sourceInboxId: null, createdAt: Noon, sourceNotificationId: notificationId);

    private static InboxItem Capture(string title) =>
        InboxItem.Capture(title, new InboxSource("web", null), null, ContentKind.Text, Noon, Noon, replicaBacked: false);

    private static Notification Alert() => Assert.IsType<Ok<Notification>>(Notification.Publish(
        Guid.NewGuid(),
        Owner,
        new NotificationDraft(new NotificationSource("devbook", "remark-1"), null, NotificationKind.Alert, NotificationSeverity.Info, "Remark left", "", ""),
        Noon).Value).Value;

    private sealed class TaskTarget(SqliteTaskRepository tasks) : IInboxBacklogTarget
    {
        public async Task<Result<IReadOnlyList<Guid>>> CreateTasksAsync(InboxRouteRequestDto request, CancellationToken cancellationToken = default)
        {
            var task = new TaskItem(request.Title, request.BodyMd, EntryType.Task);
            await tasks.SaveAsync(task, cancellationToken);
            return Result.Success<IReadOnlyList<Guid>>([task.Id]);
        }

        public Task<InboxBatchTargetResultDto> CreateBatchTasksAsync(InboxBatchRouteRequestDto request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> DeleteRoutedTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
