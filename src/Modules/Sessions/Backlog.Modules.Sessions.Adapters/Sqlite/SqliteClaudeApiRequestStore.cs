using System.Globalization;
using System.Runtime.CompilerServices;

using Backlog.Modules.Sessions.Abstractions;

using JSdotNet.Domain.Rules;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Sessions.Adapters.Sqlite;

/// <summary>
/// The Sessions context's <see cref="IClaudeApiRequestStore"/>: one row per
/// <c>claude_code.api_request</c> event in the <c>claude_api_requests</c> table of the
/// same <c>backlog.db</c> the tasks live in.
/// <para>
/// The table is this context's and no other adapter reads or creates it (inherited ADR
/// 0014); it is created by idempotent <c>IF NOT EXISTS</c> DDL on any open the file is not yet
/// stamped for (local ADR 0003), and a column added later goes through local ADR 0006's additive step.
/// </para>
/// <para>
/// <b>Idempotent by <c>request_id</c></b>, the primary key, through
/// <c>INSERT OR IGNORE</c>: the first copy of an event is the one kept, so an exporter
/// retrying a batch it never saw acknowledged changes nothing.
/// </para>
/// <para>
/// The cost is whole micro-dollars and the instant is round-trip text, the format the
/// tasks use, so a sum is exact and an instant reads back unchanged on any machine.
/// </para>
/// </summary>
public sealed class SqliteClaudeApiRequestStore : IClaudeApiRequestStore
{
    /// <summary>
    /// A request is identified by its <c>request_id</c>, and the first copy to arrive is the
    /// one kept (<c>.devbook/domain/sessions/domain.invariants.md#claude-api-request-log</c>,
    /// local ADR 0079). The effect is the <c>OR IGNORE</c> of the insert in
    /// <see cref="AddAsync"/>; without it a later copy would replace the first.
    /// </summary>
    internal static readonly Effect ARequestIsStoredOnce =
        Rule.Effect("sessions.claude-api-request-log.a-request-is-stored-once");

    /// <summary>A figure the event did not carry is stored as absent, never as zero. The
    /// effect is that writing, per figure, in <see cref="AddAsync"/>.</summary>
    internal static readonly Effect AnUnknownFigureStaysUnknown =
        Rule.Effect("sessions.claude-api-request-log.an-unknown-figure-stays-unknown");

    private const string Columns =
        "request_id, session_id, event_timestamp, model, effort, cost_usd_micros, input_tokens, output_tokens, " +
        "cache_read_tokens, cache_creation_tokens, duration_ms, query_source, agent_name, skill_name, prompt_id";

    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A store over the database in the given workspace folder — the same
    /// file <see cref="SqliteTaskRepository"/> uses.</summary>
    /// <param name="clock">The clock a batch's <c>received_at</c> is read from (app-defaults
    /// ADR 0005); the system's when not given.</param>
    public SqliteClaudeApiRequestStore(string rootDir, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);

        _databasePath = SqliteDatabaseFile.PathFor(rootDir);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>A figure as it is written: absent stays absent, by
    /// <see cref="AnUnknownFigureStaysUnknown"/>.</summary>
    private static object Figure(long? value)
    {
        var written = new StrongBox<object>(value ?? 0L);
        AnUnknownFigureStaysUnknown.Apply(written, value, static (figure, carried) =>
        {
            if (carried is null) figure.Value = DBNull.Value;
        });

        return written.Value!;
    }

    /// <summary>The database file this store reads and writes.</summary>
    public string DatabasePath => _databasePath;

    public async Task<int> AddAsync(IReadOnlyList<ClaudeApiRequest> requests, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);

        if (requests.Count == 0) return 0;

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        // One transaction per batch: an export request is one delivery, and either all
        // of its rows are in or the exporter is told to send it again.
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        var conflict = new StrongBox<string>("REPLACE");
        ARequestIsStoredOnce.Apply(conflict, 0, static (onConflict, _) => onConflict.Value = "IGNORE");

        command.CommandText =
            $"""
            INSERT OR {conflict.Value} INTO claude_api_requests ({Columns}, received_at)
            VALUES ($request_id, $session_id, $event_timestamp, $model, $effort, $cost_usd_micros, $input_tokens,
                    $output_tokens, $cache_read_tokens, $cache_creation_tokens, $duration_ms, $query_source,
                    $agent_name, $skill_name, $prompt_id, $received_at);
            """;

        var receivedAt = _clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture);
        var added = 0;

        foreach (var request in requests)
        {
            ArgumentNullException.ThrowIfNull(request);

            command.Parameters.Clear();
            command.Parameters.AddWithValue("$request_id", request.RequestId);
            command.Parameters.AddWithValue("$session_id", (object?)request.SessionId ?? DBNull.Value);
            command.Parameters.AddWithValue("$event_timestamp", request.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$model", (object?)request.Model ?? DBNull.Value);
            command.Parameters.AddWithValue("$effort", (object?)request.Effort ?? DBNull.Value);
            command.Parameters.AddWithValue("$cost_usd_micros", Figure(request.CostUsdMicros));
            command.Parameters.AddWithValue("$input_tokens", Figure(request.InputTokens));
            command.Parameters.AddWithValue("$output_tokens", Figure(request.OutputTokens));
            command.Parameters.AddWithValue("$cache_read_tokens", Figure(request.CacheReadTokens));
            command.Parameters.AddWithValue("$cache_creation_tokens", Figure(request.CacheCreationTokens));
            command.Parameters.AddWithValue("$duration_ms", Figure(request.DurationMs));
            command.Parameters.AddWithValue("$query_source", (object?)request.QuerySource ?? DBNull.Value);
            command.Parameters.AddWithValue("$agent_name", (object?)request.AgentName ?? DBNull.Value);
            command.Parameters.AddWithValue("$skill_name", (object?)request.SkillName ?? DBNull.Value);
            command.Parameters.AddWithValue("$prompt_id", (object?)request.PromptId ?? DBNull.Value);
            command.Parameters.AddWithValue("$received_at", receivedAt);

            added += await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return added;
    }

    public Task<IReadOnlyList<ClaudeApiRequest>> ListAsync(string? sessionId = null, CancellationToken cancellationToken = default) =>
        sessionId is null
            ? ReadAsync(where: null, parameter: null, cancellationToken)
            : ReadAsync("session_id = $value", sessionId, cancellationToken);

    /// <summary>The bound answered in SQL over the timestamp index. Timestamps are stored as
    /// UTC round-trip text, so a text comparison against the bound written the same way
    /// orders as the instants do.</summary>
    public Task<IReadOnlyList<ClaudeApiRequest>> ListSinceAsync(DateTimeOffset from, CancellationToken cancellationToken = default) =>
        ReadAsync("event_timestamp >= $value", from.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), cancellationToken);

    private async Task<IReadOnlyList<ClaudeApiRequest>> ReadAsync(string? where, string? parameter, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = where is null
            ? $"SELECT {Columns} FROM claude_api_requests ORDER BY event_timestamp, request_id;"
            : $"SELECT {Columns} FROM claude_api_requests WHERE {where} ORDER BY event_timestamp, request_id;";

        if (parameter is not null) command.Parameters.AddWithValue("$value", parameter);

        var requests = new List<ClaudeApiRequest>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            requests.Add(new ClaudeApiRequest(
                reader.GetString(0),
                Text(reader, 1),
                DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                Text(reader, 3),
                Text(reader, 4),
                Number(reader, 5),
                Number(reader, 6),
                Number(reader, 7),
                Number(reader, 8),
                Number(reader, 9),
                Number(reader, 10),
                Text(reader, 11),
                Text(reader, 12),
                Text(reader, 13),
                Text(reader, 14)));
        }

        return requests;
    }

    private static string? Text(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static long? Number(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt64(ordinal);

    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteSchema.OpenAsync(databasePath, Schema, cancellationToken);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "claude_api_requests",
        ddl: """
            CREATE TABLE IF NOT EXISTS claude_api_requests (
                request_id            TEXT PRIMARY KEY NOT NULL,
                session_id            TEXT NULL,
                event_timestamp       TEXT NOT NULL,
                model                 TEXT NULL,
                effort                TEXT NULL,
                cost_usd_micros       INTEGER NULL,
                input_tokens          INTEGER NULL,
                output_tokens         INTEGER NULL,
                cache_read_tokens     INTEGER NULL,
                cache_creation_tokens INTEGER NULL,
                duration_ms           INTEGER NULL,
                query_source          TEXT NULL,
                agent_name            TEXT NULL,
                skill_name            TEXT NULL,
                prompt_id             TEXT NULL,
                received_at           TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_claude_api_requests_session ON claude_api_requests (session_id, event_timestamp);
            CREATE INDEX IF NOT EXISTS ix_claude_api_requests_timestamp ON claude_api_requests (event_timestamp);
            """);
}

/// <summary>
/// A <see cref="SqliteClaudeApiRequestStore"/> that follows a workspace root somebody
/// can move while the app is open — the arrangement
/// <c>RootedSqliteInboxRepository</c> uses, over the same file.
/// </summary>
public sealed class RootedSqliteClaudeApiRequestStore(Func<string> currentRootDirectory, TimeProvider? clock = null) : IClaudeApiRequestStore
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _gate = new();
    private string? _rootDirectory;
    private SqliteClaudeApiRequestStore? _store;

    /// <summary>The database the store is pointed at right now.</summary>
    public string DatabasePath => Current.DatabasePath;

    private SqliteClaudeApiRequestStore Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_gate)
            {
                if (_store is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _store = new SqliteClaudeApiRequestStore(root, clock);
                }

                return _store;
            }
        }
    }

    public Task<int> AddAsync(IReadOnlyList<ClaudeApiRequest> requests, CancellationToken cancellationToken = default) =>
        Current.AddAsync(requests, cancellationToken);

    public Task<IReadOnlyList<ClaudeApiRequest>> ListAsync(string? sessionId = null, CancellationToken cancellationToken = default) =>
        Current.ListAsync(sessionId, cancellationToken);

    public Task<IReadOnlyList<ClaudeApiRequest>> ListSinceAsync(DateTimeOffset from, CancellationToken cancellationToken = default) =>
        Current.ListSinceAsync(from, cancellationToken);
}
