using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;

namespace Backlog.Modules.Sessions.UnitTests.Storage;

/// <summary>
/// The Claude Code api_request events in <c>backlog.db</c> (local ADR 0093 §9): every
/// field comes back as it went in, an unknown figure stays unknown, and storing the
/// same request twice stores it once.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteClaudeApiRequestStoreTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("backlog-sqlite-api-requests");
    private string _root => _temp.Path;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClaudeApiRequest Request(string id, string? session = "session-a", DateTimeOffset? at = null) =>
        new(id, session, at ?? Noon, "claude-opus-5-5", "high", 193755, 3, 1420, 40211, 15876, 9120,
            "agent:custom", "Explore", "delivery:phase-review", "prompt-1");

    [Fact]
    public async Task A_stored_request_comes_back_whole()
    {
        var store = new SqliteClaudeApiRequestStore(_root);
        var request = Request("req_1");

        Assert.Equal(1, await store.AddAsync([request], Ct));

        Assert.Equal([request], await store.ListAsync(cancellationToken: Ct));
        Assert.Equal(Path.Combine(_root, "backlog.db"), store.DatabasePath);
    }

    /// <summary>When a batch arrived is read from the injected clock (app-defaults ADR 0006),
    /// not taken from the event, which carries its own moment.</summary>
    [Fact]
    public async Task A_batch_is_stamped_received_from_the_injected_clock()
    {
        var received = Noon.AddMinutes(3);
        var store = new SqliteClaudeApiRequestStore(_root, new FakeTimeProvider(received));

        await store.AddAsync([Request("req_1")], Ct);

        await using var connection = new SqliteConnection($"Data Source={store.DatabasePath}");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT received_at FROM claude_api_requests;";
        var stored = (string)(await command.ExecuteScalarAsync(Ct))!;
        Assert.Equal(received, DateTimeOffset.Parse(stored, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task An_unknown_figure_is_kept_unknown_rather_than_zero()
    {
        var store = new SqliteClaudeApiRequestStore(_root);
        var request = new ClaudeApiRequest("req_bare", null, Noon, null, null, null, null, null, null, null, null, null, null, null, null);

        await store.AddAsync([request], Ct);

        Assert.Equal([request], await store.ListAsync(cancellationToken: Ct));
    }

    /// <summary>Claude Code attaches the account, the organization and the e-mail address
    /// to every event it exports. Neither the request nor the table it is stored in has a
    /// place for any of them, so nothing that arrives can keep them.</summary>
    [Fact]
    public async Task Who_made_a_request_is_neither_a_field_of_the_request_nor_a_column_of_its_table()
    {
        string[] identity = ["account", "organization", "email", "user"];
        var store = new SqliteClaudeApiRequestStore(_root);
        await store.AddAsync([Request("req_1")], Ct);

        var fields = typeof(ClaudeApiRequest).GetProperties().Select(property => property.Name);
        var columns = new List<string>();
        await using (var connection = new SqliteConnection($"Data Source={store.DatabasePath}"))
        {
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM pragma_table_info('claude_api_requests');";
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                columns.Add(reader.GetString(0));
            }
        }

        Assert.NotEmpty(columns);
        Assert.DoesNotContain(fields.Concat(columns), name =>
            identity.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task The_same_request_twice_is_stored_once_and_the_first_copy_wins()
    {
        var store = new SqliteClaudeApiRequestStore(_root);
        var first = Request("req_1");

        Assert.Equal(1, await store.AddAsync([first], Ct));
        Assert.Equal(1, await store.AddAsync([first with { Model = "something else" }, Request("req_2")], Ct));
        Assert.Equal(0, await store.AddAsync([first, first], Ct));

        var stored = await store.ListAsync(cancellationToken: Ct);
        Assert.Equal(["req_1", "req_2"], stored.Select(r => r.RequestId));
        Assert.Equal("claude-opus-5-5", stored[0].Model);
    }

    [Fact]
    public async Task One_session_s_requests_are_listed_oldest_first()
    {
        var store = new SqliteClaudeApiRequestStore(_root);

        await store.AddAsync(
        [
            Request("req_late", at: Noon.AddMinutes(5)),
            Request("req_other", session: "session-b"),
            Request("req_early", at: Noon.AddMinutes(-5))
        ], Ct);

        var session = await store.ListAsync("session-a", Ct);

        Assert.Equal(["req_early", "req_late"], session.Select(r => r.RequestId));
    }

    /// <summary>The bounded read answers the requests at or after the time, every session's,
    /// oldest first — a time given in another offset bounds the same instant.</summary>
    [Fact]
    public async Task Requests_since_a_time_are_those_at_or_after_it_oldest_first()
    {
        var store = new SqliteClaudeApiRequestStore(_root);

        await store.AddAsync(
        [
            Request("req_late", at: Noon.AddDays(2)),
            Request("req_before", at: Noon.AddTicks(-1)),
            Request("req_at", session: "session-b", at: Noon),
            Request("req_long_ago", at: Noon.AddDays(-40))
        ], Ct);

        var since = await store.ListSinceAsync(Noon.ToOffset(TimeSpan.FromHours(2)), Ct);

        Assert.Equal(["req_at", "req_late"], since.Select(r => r.RequestId));
    }

    [Fact]
    public async Task The_table_shares_the_file_with_the_tasks_without_touching_them()
    {
        var tasks = new SqliteTaskRepository(_root);
        var store = new SqliteClaudeApiRequestStore(_root);

        await store.AddAsync([Request("req_1")], Ct);

        Assert.Empty(await tasks.ListAsync(Ct));
        Assert.Single(await store.ListAsync(cancellationToken: Ct));
    }

    [Fact]
    public void AddSessionsSqlite_registers_a_rooted_store_as_a_singleton()
    {
        var services = new ServiceCollection();
        services.AddSessionsSqlite(_ => _root);

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IClaudeApiRequestStore));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var store = Assert.IsType<RootedSqliteClaudeApiRequestStore>(provider.GetRequiredService<IClaudeApiRequestStore>());
        Assert.Equal(Path.Combine(_root, "backlog.db"), store.DatabasePath);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        _temp.Dispose();
    }
}
