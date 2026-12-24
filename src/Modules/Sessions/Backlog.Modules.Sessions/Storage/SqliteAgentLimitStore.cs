using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Globalization;

using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Sessions.Storage;

/// <summary>
/// The Sessions context's <see cref="IAgentLimitStore"/> (local ADR 0094 §18–§20): the
/// <c>agent_limits</c> row — the daily budget, the per-item cap and the kill switch — and one
/// <c>agent_limit_resumes</c> row per repository the person resumed, in the same
/// <c>backlog.db</c> the session requests live in. This machine's; nothing replicates it.
/// <para>
/// The tables are this context's, created by idempotent <c>IF NOT EXISTS</c> DDL on any open
/// the file is not yet stamped for (local ADR 0086 §4). No row reads as nothing set.
/// </para>
/// </summary>
public sealed class SqliteAgentLimitStore : IAgentLimitStore
{
    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A store over the database in the given workspace folder.</summary>
    /// <param name="rootDir">The workspace folder holding <c>backlog.db</c>.</param>
    /// <param name="clock">Where "now" comes from; the system clock when null.</param>
    public SqliteAgentLimitStore(string rootDir, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);

        _databasePath = SqliteDatabaseFile.PathFor(rootDir);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The database file this store reads and writes.</summary>
    public string DatabasePath => _databasePath;

    public async Task<AgentLimitSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        long? budget = null, cap = null;
        var killSwitch = false;
        DateTimeOffset? killSwitchAt = null;

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT daily_budget_tokens, item_cap_tokens, kill_switch, kill_switch_at FROM agent_limits WHERE id = 1;";

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                budget = reader.IsDBNull(0) ? null : reader.GetInt64(0);
                cap = reader.IsDBNull(1) ? null : reader.GetInt64(1);
                killSwitch = reader.GetInt64(2) != 0;
                killSwitchAt = reader.IsDBNull(3) ? null : Instant(reader.GetString(3));
            }
        }

        var resumed = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT repository, resumed_at FROM agent_limit_resumes;";

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                resumed[reader.GetString(0)] = Instant(reader.GetString(1));
            }
        }

        return new AgentLimitSettings(budget, cap, killSwitch, killSwitchAt, resumed);
    }

    public async Task SetBudgetAsync(long? dailyBudgetTokens, long? itemCapTokens, CancellationToken cancellationToken = default)
    {
        if (AgentLimits.Refusal(dailyBudgetTokens, "The daily budget") is { } budgetRefusal) throw new ArgumentOutOfRangeException(nameof(dailyBudgetTokens), budgetRefusal);
        if (AgentLimits.Refusal(itemCapTokens, "The per-item cap") is { } capRefusal) throw new ArgumentOutOfRangeException(nameof(itemCapTokens), capRefusal);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = joined.Transaction;
        command.CommandText =
            """
            INSERT INTO agent_limits (id, daily_budget_tokens, item_cap_tokens, kill_switch) VALUES (1, $budget, $cap, 0)
            ON CONFLICT(id) DO UPDATE SET daily_budget_tokens = excluded.daily_budget_tokens, item_cap_tokens = excluded.item_cap_tokens;
            """;
        command.Parameters.AddWithValue("$budget", (object?)dailyBudgetTokens ?? DBNull.Value);
        command.Parameters.AddWithValue("$cap", (object?)itemCapTokens ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetKillSwitchAsync(bool on, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = joined.Transaction;
        command.CommandText =
            """
            INSERT INTO agent_limits (id, kill_switch, kill_switch_at) VALUES (1, $on, $at)
            ON CONFLICT(id) DO UPDATE SET kill_switch = excluded.kill_switch, kill_switch_at = excluded.kill_switch_at;
            """;
        command.Parameters.AddWithValue("$on", on ? 1 : 0);
        command.Parameters.AddWithValue("$at", on ? Text(_clock.GetUtcNow()) : (object)DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ResumeRepositoryAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = joined.Transaction;
        command.CommandText =
            """
            INSERT INTO agent_limit_resumes (repository, resumed_at) VALUES ($repository, $at)
            ON CONFLICT(repository) DO UPDATE SET resumed_at = excluded.resumed_at;
            """;
        command.Parameters.AddWithValue("$repository", repository.Trim());
        command.Parameters.AddWithValue("$at", Text(_clock.GetUtcNow()));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Text(DateTimeOffset instant) =>
        instant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Instant(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteSchema.OpenAsync(databasePath, Schema, cancellationToken);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "agent_limits",
        ddl: """
            CREATE TABLE IF NOT EXISTS agent_limits (
                id                  INTEGER PRIMARY KEY NOT NULL CHECK (id = 1),
                daily_budget_tokens INTEGER NULL,
                item_cap_tokens     INTEGER NULL,
                kill_switch         INTEGER NOT NULL DEFAULT 0,
                kill_switch_at      TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS agent_limit_resumes (
                repository TEXT PRIMARY KEY NOT NULL COLLATE NOCASE,
                resumed_at TEXT NOT NULL
            );
            """);
}

/// <summary>
/// A <see cref="SqliteAgentLimitStore"/> that follows a workspace root somebody can move while
/// the app is open — the arrangement <see cref="RootedSqliteSessionRequestStore"/> uses.
/// </summary>
public sealed class RootedSqliteAgentLimitStore(Func<string> currentRootDirectory, TimeProvider? clock = null) : IAgentLimitStore
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _gate = new();
    private string? _rootDirectory;
    private SqliteAgentLimitStore? _store;

    private SqliteAgentLimitStore Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_gate)
            {
                if (_store is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _store = new SqliteAgentLimitStore(root, clock);
                }

                return _store;
            }
        }
    }

    public Task<AgentLimitSettings> GetAsync(CancellationToken cancellationToken = default) =>
        Current.GetAsync(cancellationToken);

    public Task SetBudgetAsync(long? dailyBudgetTokens, long? itemCapTokens, CancellationToken cancellationToken = default) =>
        Current.SetBudgetAsync(dailyBudgetTokens, itemCapTokens, cancellationToken);

    public Task SetKillSwitchAsync(bool on, CancellationToken cancellationToken = default) =>
        Current.SetKillSwitchAsync(on, cancellationToken);

    public Task ResumeRepositoryAsync(string repository, CancellationToken cancellationToken = default) =>
        Current.ResumeRepositoryAsync(repository, cancellationToken);
}
