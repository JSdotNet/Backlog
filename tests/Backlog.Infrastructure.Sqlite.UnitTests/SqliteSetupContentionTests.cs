using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.UnitTests;

/// <summary>
/// Two owners setting their tables up in one file at once, as every store and the
/// bootstrap do on a host's first start over a fresh <c>backlog.db</c>.
/// <para>
/// Microsoft.Data.Sqlite meets a held write lock by retrying the statement every 150 ms on
/// the calling thread, for up to the 30 s command timeout, and a cancellation does not stop
/// it. Setups racing each other for the write lock therefore held a pool thread each and
/// failed with 'database is locked' after 30 s on a loaded runner — every lock error in
/// nightly runs 49664216439 and 49672076138 began in a setup. One setup in a file at a
/// time, the others waiting without a thread, is what this holds.
/// </para>
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class SqliteSetupContentionTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_setup_meeting_another_in_the_same_file_waits_for_it_without_holding_its_caller()
    {
        using var temp = new TemporaryDirectory("sqlite-setup-contention");
        var path = Path.Combine(temp.Path, "backlog.db");
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        await using var first = new SqliteConnection(SqliteSchema.ConnectionString(path));
        await first.OpenAsync(Token);
        await SqliteSchema.EnsureAsync(first, "PRAGMA journal_mode = WAL;", Token);
        first.CreateFunction("hold", () =>
        {
            holding.Set();
            release.Wait(Patience);
            return 1L;
        });

        // An INSERT … SELECT takes the write lock as it starts, so the first setup holds
        // it for as long as hold() does.
        var slow = new SqliteSchemaDefinition(
            "slow",
            "CREATE TABLE IF NOT EXISTS slow (n INTEGER);",
            afterColumns: ["INSERT INTO slow (n) SELECT hold();"]);
        var firstSetUp = Task.Run(() => SqliteSchema.EnsureSetUpAsync(first, slow, Token), Token);
        Assert.True(holding.Wait(Patience, Token));

        // Called on this thread while the first still holds the lock. Racing for it, the call
        // came back only once its statement had given up - 30 s on - with the task faulted.
        var second = SqliteSchema.OpenAsync(
            path,
            new SqliteSchemaDefinition("second", "CREATE TABLE IF NOT EXISTS second (n INTEGER);"),
            Token);

        Assert.False(second.IsCompleted, "The second open finished, or failed, behind the first setup's write lock.");

        release.Set();
        await firstSetUp.WaitAsync(Patience, Token);
        await using var opened = await second.WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task Setups_waiting_on_one_another_all_finish_and_stamp_the_file()
    {
        using var temp = new TemporaryDirectory("sqlite-setup-contention");
        var path = Path.Combine(temp.Path, "backlog.db");

        var opens = Enumerable.Range(0, 16).Select(index => Task.Run(async () =>
        {
            await using var connection = await SqliteSchema.OpenAsync(
                path,
                new SqliteSchemaDefinition($"owner{index}", $"CREATE TABLE IF NOT EXISTS owner{index} (n INTEGER);"),
                Token);
        }, Token));

        await Task.WhenAll(opens).WaitAsync(Patience, Token);

        await using var connection = new SqliteConnection(SqliteSchema.ConnectionString(path));
        await connection.OpenAsync(Token);
        await using var count = connection.CreateCommand();
        count.CommandText = "SELECT count(*) FROM schema_stamps;";
        Assert.Equal(16L, await count.ExecuteScalarAsync(Token));
    }
}
