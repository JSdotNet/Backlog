using System.Globalization;

using Backlog.Modules.Sessions.Abstractions;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Sessions.Adapters.Sqlite;

/// <summary>
/// The Sessions context's <see cref="ISessionRequestStore"/> (local ADR 0038): one row
/// per session request in the <c>session_requests</c> table of the same
/// <c>backlog.db</c> the <c>claude_api_requests</c> live in. The queue is this
/// machine's — a request names a clone folder here — and nothing replicates it.
/// <para>
/// The table is this context's, created by idempotent <c>IF NOT EXISTS</c> DDL on any
/// open the file is not yet stamped for (local ADR 0003).
/// </para>
/// <para>
/// <b>Every operation is one transaction</b> that reads the rows it decides on,
/// applies the pure transition from <see cref="SessionRequests"/> and writes the
/// result. The transaction is SQLite's immediate kind, so it holds the write lock from
/// its first read: two dispatchers claiming one request are serialized, and the second
/// reads the first's claim and is refused.
/// </para>
/// <para>
/// The state is stored as written; a lapsed lease is not rewritten when it lapses.
/// Every read answers through <see cref="SessionRequest.StateAt"/>, so a lapsed claim
/// reads as Requested everywhere without a sweeper. Instants are round-trip text in
/// UTC, the format the tasks use.
/// </para>
/// </summary>
public sealed class SqliteSessionRequestStore : ISessionRequestStore
{
    private const string Columns =
        "id, kind, entry_id, plan_tag, repository, clone_folder, state, claimed_by, lease_ends_at, session_id, created_at, rank, "
        + "ship_block, ship_pull_request, ship_head";

    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A store over the database in the given workspace folder.</summary>
    /// <param name="rootDir">The workspace folder holding <c>backlog.db</c>.</param>
    /// <param name="clock">Where "now" comes from, for the lease; the system clock when null.</param>
    public SqliteSessionRequestStore(string rootDir, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);

        _databasePath = SqliteDatabaseFile.PathFor(rootDir);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The database file this store reads and writes.</summary>
    public string DatabasePath => _databasePath;

    public async Task<SessionRequest> RequestAsync(SessionRequest candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);

        var held = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

        if (SessionRequests.OpenDuplicateOf(candidate, held, Now) is { } open)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return open;
        }

        var queued = SessionRequests.RankedLast(candidate, held);

        await WriteAsync(connection, transaction, queued, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return queued;
    }

    public async Task<SessionRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var all = await ListAsync(null, cancellationToken).ConfigureAwait(false);

        return all.FirstOrDefault(request => request.Id == id);
    }

    public async Task<IReadOnlyList<SessionRequest>> ListAsync(SessionRequestState? state = null, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        var held = await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);
        var now = Now;

        return SessionRequests.InQueueOrder(held.Where(request => state is null || request.StateAt(now) == state));
    }

    public async Task<SessionRequest?> NextAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        if (await PausedAsync(connection, null, cancellationToken).ConfigureAwait(false)) return null;

        var held = await ReadAsync(connection, null, cancellationToken).ConfigureAwait(false);

        return SessionRequests.Waiting(held, Now).FirstOrDefault();
    }

    /// <summary>The move and every rank it changes are one immediate transaction, the
    /// write lock taken before the read, so a claim racing it either lands first — and
    /// the move reads the request as Claimed and is refused — or reads the new order.</summary>
    public async Task<SessionRequestOutcome> MoveAsync(Guid id, int toIndex, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);

        var held = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var move = SessionRequests.Move(held, id, toIndex, Now);

        foreach (var request in move.Queue)
        {
            await WriteAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return move.Outcome;
    }

    public async Task<SessionRequestOutcome> ClaimAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);

        // Read inside the immediate transaction that writes the claim: a pause committed
        // before this claim took the write lock refuses it.
        var paused = await PausedAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

        return await ChangeAsync(
            connection,
            transaction,
            id,
            (request, now) => SessionRequests.Claim(request, dispatcher, now, paused),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> IsPausedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        return await PausedAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO session_request_queue (id, paused, paused_at) VALUES (1, $paused, $paused_at)
            ON CONFLICT(id) DO UPDATE SET paused = excluded.paused, paused_at = excluded.paused_at;
            """;
        command.Parameters.AddWithValue("$paused", paused ? 1 : 0);
        command.Parameters.AddWithValue("$paused_at", paused ? Text(Now)! : (object)DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<SessionRequestOutcome> ReleaseAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, (request, now) => SessionRequests.Release(request, dispatcher, now), cancellationToken);

    public Task<SessionRequestOutcome> ReportStartedAsync(Guid id, string dispatcher, string sessionId, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, (request, now) => SessionRequests.Report(request, dispatcher, sessionId, now), cancellationToken);

    public Task<SessionRequestOutcome> CancelAsync(Guid id, CancellationToken cancellationToken = default) =>
        ChangeAsync(id, SessionRequests.Cancel, cancellationToken);

    public async Task<IReadOnlyList<SessionRequest>> LinkAsync(
        Guid entryId,
        IReadOnlyCollection<string> planTags,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(planTags);

        if (string.IsNullOrWhiteSpace(sessionId)) return [];

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);

        var now = Now;
        var linked = new List<SessionRequest>();

        foreach (var request in await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false))
        {
            if (SessionRequests.Link(request, entryId, planTags, sessionId, now) is not { } changed) continue;

            await WriteAsync(connection, transaction, changed, cancellationToken).ConfigureAwait(false);
            linked.Add(changed);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return linked;
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    private async Task<SessionRequestOutcome> ChangeAsync(
        Guid id,
        Func<SessionRequest, DateTimeOffset, SessionRequestOutcome> transition,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var transaction = await BeginAsync(connection, cancellationToken).ConfigureAwait(false);

        return await ChangeAsync(connection, transaction, id, transition, cancellationToken).ConfigureAwait(false);
    }

    private async Task<SessionRequestOutcome> ChangeAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        Guid id,
        Func<SessionRequest, DateTimeOffset, SessionRequestOutcome> transition,
        CancellationToken cancellationToken)
    {
        var held = await ReadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);

        if (held.FirstOrDefault(request => request.Id == id) is not { } request)
        {
            return SessionRequestOutcome.Refused(null, $"No session request has the id '{id}'.");
        }

        var outcome = transition(request, Now);

        if (outcome is { Succeeded: true, Request: { } changed })
        {
            await WriteAsync(connection, transaction, changed, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    private static Task<SqliteTransaction> BeginAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Not deferred: BEGIN IMMEDIATE takes the write lock before the read, so the
        // read a transition decides on cannot be overtaken by another writer.
        return Task.FromResult(connection.BeginTransaction(deferred: false));
    }

    /// <summary>Whether the queue's one row says paused. No row — a queue nobody ever
    /// paused, or a database from before the pause — reads as running.</summary>
    private static async Task<bool> PausedAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT paused FROM session_request_queue WHERE id = 1;";

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is long paused && paused != 0;
    }

    private static async Task<IReadOnlyList<SessionRequest>> ReadAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM session_requests ORDER BY created_at, id;";

        var requests = new List<SessionRequest>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // A row this build cannot read — a kind or state a later build added — is
            // left out rather than failing the queue; nothing here rewrites it.
            if (!Named<SessionRequestKind>(reader.GetString(1), out var kind)) continue;
            if (!Named<SessionRequestState>(reader.GetString(6), out var state)) continue;
            if (!Guid.TryParse(reader.GetString(0), out var id)) continue;

            requests.Add(new SessionRequest(
                id,
                kind,
                Text(reader, 2) is { } entry && Guid.TryParse(entry, out var entryId) ? entryId : null,
                Text(reader, 3),
                reader.GetString(4),
                reader.GetString(5),
                state,
                Text(reader, 7),
                Instant(Text(reader, 8)),
                Text(reader, 9),
                Instant(reader.GetString(10))!.Value,
                reader.IsDBNull(11) ? null : reader.GetInt32(11),
                Text(reader, 12) is { } block && !reader.IsDBNull(13) && Text(reader, 14) is { } head
                    ? new ShipRequestTarget(block, reader.GetInt32(13), head)
                    : null));
        }

        return requests;
    }

    private static async Task WriteAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        SessionRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
            INSERT OR REPLACE INTO session_requests ({Columns})
            VALUES ($id, $kind, $entry_id, $plan_tag, $repository, $clone_folder, $state, $claimed_by,
                    $lease_ends_at, $session_id, $created_at, $rank, $ship_block, $ship_pull_request, $ship_head);
            """;

        command.Parameters.AddWithValue("$id", request.Id.ToString("D"));
        command.Parameters.AddWithValue("$kind", request.Kind.ToString());
        command.Parameters.AddWithValue("$entry_id", (object?)request.EntryId?.ToString("D") ?? DBNull.Value);
        command.Parameters.AddWithValue("$plan_tag", (object?)request.PlanTag ?? DBNull.Value);
        command.Parameters.AddWithValue("$repository", request.Repository);
        command.Parameters.AddWithValue("$clone_folder", request.CloneFolder);
        command.Parameters.AddWithValue("$state", request.State.ToString());
        command.Parameters.AddWithValue("$claimed_by", (object?)request.ClaimedBy ?? DBNull.Value);
        command.Parameters.AddWithValue("$lease_ends_at", (object?)Text(request.LeaseEndsAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$session_id", (object?)request.SessionId ?? DBNull.Value);
        command.Parameters.AddWithValue("$created_at", Text(request.CreatedAt)!);
        command.Parameters.AddWithValue("$rank", (object?)request.Rank ?? DBNull.Value);
        command.Parameters.AddWithValue("$ship_block", (object?)request.Ship?.Block ?? DBNull.Value);
        command.Parameters.AddWithValue("$ship_pull_request", (object?)request.Ship?.PullRequest ?? DBNull.Value);
        command.Parameters.AddWithValue("$ship_head", (object?)request.Ship?.Head ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A member written by name. Numeric text, which <see cref="Enum.TryParse{TEnum}(string, out TEnum)"/>
    /// would also accept, is no name this store writes.</summary>
    private static bool Named<TEnum>(string text, out TEnum value) where TEnum : struct, Enum =>
        Enum.TryParse(text, ignoreCase: false, out value) && Enum.IsDefined(value) && !char.IsAsciiDigit(text.FirstOrDefault());

    private static string? Text(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static string? Text(DateTimeOffset? instant) =>
        instant?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset? Instant(string? text) =>
        text is null ? null : DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteSchema.OpenAsync(databasePath, Schema, cancellationToken);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "session_requests",
        ddl: """
            CREATE TABLE IF NOT EXISTS session_requests (
                id            TEXT PRIMARY KEY NOT NULL,
                kind          TEXT NOT NULL,
                entry_id      TEXT NULL,
                plan_tag      TEXT NULL,
                repository    TEXT NOT NULL,
                clone_folder  TEXT NOT NULL,
                state         TEXT NOT NULL,
                claimed_by    TEXT NULL,
                lease_ends_at TEXT NULL,
                session_id    TEXT NULL,
                created_at    TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_session_requests_created ON session_requests (created_at, id);
            CREATE TABLE IF NOT EXISTS session_request_queue (
                id        INTEGER PRIMARY KEY NOT NULL CHECK (id = 1),
                paused    INTEGER NOT NULL,
                paused_at TEXT NULL
            );
            """,

        // The place the person set in the queue (local ADR 0038 §4, amended). Nullable
        // and never backfilled: a row from before the column was never moved, and an
        // unranked row reads oldest first after the ranked ones (local ADR 0006).
        columns:
        [
            new("session_requests", "rank", "INTEGER NULL"),
            // What a ship request names (local ADR 0079 §6): its block, pull request and head.
            // Null on every other kind; a build from before them leaves a Ship row out, as it
            // does any kind it cannot read.
            new("session_requests", "ship_block", "TEXT NULL"),
            new("session_requests", "ship_pull_request", "INTEGER NULL"),
            new("session_requests", "ship_head", "TEXT NULL"),
        ],
        afterColumns:
        [
            // After the column rather than in the DDL: on a database from before it, rank
            // does not exist until the step above adds it.
            "CREATE INDEX IF NOT EXISTS ix_session_requests_rank ON session_requests (rank, created_at, id);",
        ]);
}

/// <summary>
/// A <see cref="SqliteSessionRequestStore"/> that follows a workspace root somebody can
/// move while the app is open — the arrangement <c>RootedSqliteClaudeApiRequestStore</c>
/// uses, over the same file.
/// </summary>
public sealed class RootedSqliteSessionRequestStore(Func<string> currentRootDirectory, TimeProvider? clock = null) : ISessionRequestStore
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _gate = new();
    private string? _rootDirectory;
    private SqliteSessionRequestStore? _store;

    /// <summary>The database the store is pointed at right now.</summary>
    public string DatabasePath => Current.DatabasePath;

    private SqliteSessionRequestStore Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_gate)
            {
                if (_store is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _store = new SqliteSessionRequestStore(root, clock);
                }

                return _store;
            }
        }
    }

    public Task<SessionRequest> RequestAsync(SessionRequest candidate, CancellationToken cancellationToken = default) =>
        Current.RequestAsync(candidate, cancellationToken);

    public Task<SessionRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.GetAsync(id, cancellationToken);

    public Task<IReadOnlyList<SessionRequest>> ListAsync(SessionRequestState? state = null, CancellationToken cancellationToken = default) =>
        Current.ListAsync(state, cancellationToken);

    public Task<SessionRequest?> NextAsync(CancellationToken cancellationToken = default) =>
        Current.NextAsync(cancellationToken);

    public Task<SessionRequestOutcome> MoveAsync(Guid id, int toIndex, CancellationToken cancellationToken = default) =>
        Current.MoveAsync(id, toIndex, cancellationToken);

    public Task<SessionRequestOutcome> ClaimAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) =>
        Current.ClaimAsync(id, dispatcher, cancellationToken);

    public Task<bool> IsPausedAsync(CancellationToken cancellationToken = default) =>
        Current.IsPausedAsync(cancellationToken);

    public Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default) =>
        Current.SetPausedAsync(paused, cancellationToken);

    public Task<SessionRequestOutcome> ReleaseAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) =>
        Current.ReleaseAsync(id, dispatcher, cancellationToken);

    public Task<SessionRequestOutcome> ReportStartedAsync(Guid id, string dispatcher, string sessionId, CancellationToken cancellationToken = default) =>
        Current.ReportStartedAsync(id, dispatcher, sessionId, cancellationToken);

    public Task<SessionRequestOutcome> CancelAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.CancelAsync(id, cancellationToken);

    public Task<IReadOnlyList<SessionRequest>> LinkAsync(
        Guid entryId,
        IReadOnlyCollection<string> planTags,
        string sessionId,
        CancellationToken cancellationToken = default) =>
        Current.LinkAsync(entryId, planTags, sessionId, cancellationToken);
}
