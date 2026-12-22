using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Events.Storage;
using Backlog.Modules.Work.Goals.Storage;
using Backlog.Modules.Inbox.Storage;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.Storage;
using Backlog.Modules.Sessions.Adapters.Sqlite;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// The bootstrap runner (local ADR 0086 §4): every owner the hosts register sets
/// its tables up in the order the stores were registered in before they left this
/// project, the shared journal's tables first, and a second run changes nothing.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteBootstrapTests : IDisposable
{
    /// <summary>Today's order: the change journal's tables, then the stores in the order
    /// <c>AddSqlite</c> registered them — tasks, the roadmap plan, goals, impediments, the
    /// inbox, notifications, knowledge events, event series, and the Sessions context's
    /// eight — each table before the triggers that journal it.</summary>
    private static readonly string[] TodaysOrder =
    [
        "change_sets", "journal",
        "tasks", "journal:tasks", "work_plan", "journal:work_plan",
        "work_goal", "journal:work_goal", "work_impediment", "journal:work_impediment",
        "inbox", "journal:inbox_items",
        "notifications",
        "events_knowledge_events", "journal:events_knowledge_events", "events_series",
        "claude_api_requests", "model_prices", "session_requests", "waiting_questions", "schedules", "loop_check_ins", "agent_limits",
        "project_manager_digest",
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "backlog-bootstrap-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void The_registered_bootstraps_run_in_todays_table_order()
    {
        using var provider = new ServiceCollection().AddBacklogSqlite(_ => _root).BuildServiceProvider();

        Assert.Equal(TodaysOrder, provider.GetRequiredService<SqliteBootstrapRunner>().Owners);
    }

    [Fact]
    public void The_order_does_not_depend_on_the_order_the_contexts_are_registered_in()
    {
        var services = new ServiceCollection();
        services.AddSessionsSqlite(_ => _root)
            .AddEventsSqlite(_ => _root)
            .AddNotificationsSqlite(_ => _root)
            .AddInboxSqlite(_ => _root)
            .AddGoalsSqlite(_ => _root)
            .AddWorkSqlite(_ => _root)
            .AddSqlite(_ => _root);
        using var provider = services.BuildServiceProvider();

        Assert.Equal(TodaysOrder, provider.GetRequiredService<SqliteBootstrapRunner>().Owners);
    }

    [Fact]
    public async Task A_run_sets_every_owner_up_and_a_second_run_changes_nothing()
    {
        using var provider = new ServiceCollection().AddBacklogSqlite(_ => _root).BuildServiceProvider();
        var runner = provider.GetRequiredService<SqliteBootstrapRunner>();
        var database = SqliteDatabaseFile.PathFor(_root);

        await runner.RunAsync(database, TestContext.Current.CancellationToken);
        var first = await SchemaAsync(database);
        await runner.RunAsync(database, TestContext.Current.CancellationToken);

        Assert.Equal(first, await SchemaAsync(database));
        Assert.Equal(TodaysOrder.Order(StringComparer.Ordinal), (await StampsAsync(database)).Order(StringComparer.Ordinal));
        foreach (var table in new[] { "tasks", "work_plan", "work_goal", "work_impediment", "inbox_items", "notifications",
                     "events_knowledge_events", "events_series", "claude_api_requests", "session_requests", "change_sets", "revisions" })
        {
            Assert.Contains(first, entry => entry.StartsWith($"table:{table}:", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task The_worker_runs_the_bootstrap_over_the_workspace_root()
    {
        using var provider = new ServiceCollection().AddBacklogSqlite(_ => _root).BuildServiceProvider();

        await provider.GetRequiredService<SqliteBootstrapWorker>().Completion;

        Assert.Equal(TodaysOrder.Length, (await StampsAsync(SqliteDatabaseFile.PathFor(_root))).Count);
    }

    /// <summary>
    /// A host disposed while its bootstrap is still on its way writes nothing after it is
    /// gone. A run that went on opened a connection after the host's databases had been let
    /// go, and the pooled handle it left kept <c>backlog.db</c> from being deleted until the
    /// process ended (nightly run 49664216439, <c>HarnessDatabasesTests</c>).
    /// </summary>
    [Fact]
    public async Task A_worker_disposed_before_its_run_reaches_the_file_sets_nothing_up()
    {
        using var reached = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        var provider = new ServiceCollection().AddBacklogSqlite(_ =>
        {
            reached.Set();
            go.Wait(TimeSpan.FromSeconds(30));
            return _root;
        }).BuildServiceProvider();
        var worker = provider.GetRequiredService<SqliteBootstrapWorker>();
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));

        // The root comes back only once the host is on its way out, as a slow start's does.
        var disposing = provider.DisposeAsync();
        go.Set();
        await disposing;
        await worker.Completion.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.False(File.Exists(SqliteDatabaseFile.PathFor(_root)));
    }

    [Fact]
    public void Every_journalled_kind_the_hosts_register_has_one_owner()
    {
        using var provider = new ServiceCollection().AddBacklogSqlite(_ => _root).BuildServiceProvider();

        var kinds = provider.GetServices<SqliteJournalledKind>().SelectMany(owner => owner.Kinds).ToList();

        Assert.Equal(
            ["goal", "impediment", "inbox-item", "knowledge-event", "roadmap-plan", "task", "work-plan"],
            kinds.Order(StringComparer.Ordinal));
    }

    /// <summary>Every object in the file and the text it was created with.</summary>
    private static async Task<IReadOnlyList<string>> SchemaAsync(string database)
    {
        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT type || ':' || name || ':' || COALESCE(sql, '') FROM sqlite_master ORDER BY type, name;";
        var objects = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken)) objects.Add(reader.GetString(0));
        return objects;
    }

    private static async Task<IReadOnlyList<string>> StampsAsync(string database)
    {
        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT owner FROM schema_stamps;";
        var owners = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken)) owners.Add(reader.GetString(0));
        return owners;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a temp folder left behind is harmless.
        }
    }
}

/// <summary>What the desktop composition registers for <c>backlog.db</c>: the shared file
/// and every context's stores in it.</summary>
internal static class BacklogSqliteRegistration
{
    public static IServiceCollection AddBacklogSqlite(this IServiceCollection services, Func<IServiceProvider, string> root) =>
        services.AddSqlite(root)
            .AddWorkSqlite(root)
            .AddGoalsSqlite(root)
            .AddInboxSqlite(root)
            .AddNotificationsSqlite(root)
            .AddEventsSqlite(root)
            .AddSessionsSqlite(root);
}
