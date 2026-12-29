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
/// The <see cref="ILoopRegister"/>: one row per loop session in the <c>loop_check_ins</c> table
/// of <c>backlog.db</c>, its latest check-in and the command the person last set. Each write is
/// one immediate transaction, so a check-in racing a command keeps the command. A dispatch wait
/// writes only the check-in time and, the first time, the time of the full check-in it moved it
/// from.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#loop-register</remarks>
public sealed class SqliteLoopRegister : ILoopRegister
{
    private const string Columns =
        "session_id, kind, activity, heartbeat_minutes, held_requests, held_deliveries, held_sessions, held_notes, "
        + "checked_in_at, command, command_set_at, "
        + "limit_sessions, limit_usage_percent, limit_cpu_percent, limit_min_free_gb, "
        + "reading_taken, reading_working_sessions, reading_plan_usage_percent, reading_cpu_percent, reading_free_memory_gb, "
        + "work_waiting, reported_at, repository, account_folder, answers_questions, decides_gates";

    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A register over the database in the given workspace folder.</summary>
    /// <param name="rootDir">The workspace folder holding <c>backlog.db</c>.</param>
    /// <param name="clock">Where "now" comes from, for when a command is set; the system clock when null.</param>
    public SqliteLoopRegister(string rootDir, TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);

        _databasePath = SqliteDatabaseFile.PathFor(rootDir);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The database file this register reads and writes.</summary>
    public string DatabasePath => _databasePath;

    public async Task<LoopSession> CheckInAsync(LoopCheckIn checkIn, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkIn);

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        var transaction = joined.Transaction!;

        var earlier = await ReadAsync(connection, transaction, checkIn.SessionId, cancellationToken).ConfigureAwait(false);
        var recorded = LoopSessions.Record(earlier, checkIn);

        // An upsert of the check-in's columns only: a row a later build wrote, which this
        // build reads as null, keeps the command the person set on it.
        await WriteAsync(connection, transaction, recorded, keepCommand: true, cancellationToken).ConfigureAwait(false);
        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);

        return recorded;
    }

    public async Task<LoopSession?> RecordWaitAsync(string sessionId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        var transaction = joined.Transaction!;

        if (await ReadAsync(connection, transaction, sessionId.Trim(), cancellationToken).ConfigureAwait(false) is not { } loop)
        {
            await joined.CommitAsync(cancellationToken).ConfigureAwait(false);

            return null;
        }

        var waited = LoopSessions.RecordWait(loop, at);

        // The check-in time and the full check-in's own alone: a column a later build added
        // keeps what that build wrote.
        if (waited != loop)
        {
            await using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText =
                "UPDATE loop_check_ins SET checked_in_at = $checked_in_at, reported_at = $reported_at WHERE session_id = $session_id;";
            update.Parameters.AddWithValue("$checked_in_at", Text(waited.CheckIn.At)!);
            update.Parameters.AddWithValue("$reported_at", (object?)Text(waited.CheckIn.ReportedAt) ?? DBNull.Value);
            update.Parameters.AddWithValue("$session_id", waited.SessionId);

            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);

        return waited;
    }

    public async Task<LoopSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        return await ReadAsync(connection, null, sessionId.Trim(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LoopSession>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM loop_check_ins;";

        var loops = new List<LoopSession>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Row(reader) is { } loop) loops.Add(loop);
        }

        return [.. loops.OrderByDescending(loop => loop.CheckIn.At).ThenBy(loop => loop.SessionId, StringComparer.Ordinal)];
    }

    public async Task<LoopSession?> SetCommandAsync(string sessionId, LoopCommand command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return null;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var joined = await ChangeSetTransaction.BeginUnjournalledAsync(connection, cancellationToken).ConfigureAwait(false);
        var transaction = joined.Transaction!;

        if (await ReadAsync(connection, transaction, sessionId.Trim(), cancellationToken).ConfigureAwait(false) is not { } loop)
        {
            await joined.CommitAsync(cancellationToken).ConfigureAwait(false);

            return null;
        }

        var changed = LoopSessions.Command(loop, command, _clock.GetUtcNow());

        await WriteAsync(connection, transaction, changed, keepCommand: false, cancellationToken).ConfigureAwait(false);
        await joined.CommitAsync(cancellationToken).ConfigureAwait(false);

        return changed;
    }

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteSchema.OpenAsync(_databasePath, Schema, cancellationToken);

    private static async Task<LoopSession?> ReadAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string sessionId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {Columns} FROM loop_check_ins WHERE session_id = $session_id;";
        command.Parameters.AddWithValue("$session_id", sessionId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Row(reader) : null;
    }

    /// <summary>A row this build can read, or null: a kind, activity or command a later
    /// build added is left out rather than failing the register.</summary>
    private static LoopSession? Row(SqliteDataReader reader)
    {
        if (!Named<LoopKind>(reader.GetString(1), out var kind)) return null;
        if (!Named<LoopActivity>(reader.GetString(2), out var activity)) return null;
        if (!Named<LoopCommand>(reader.GetString(9), out var command)) return null;

        // A null limit is one a row from before the limits were stored never had: its default.
        var limits = CapacityLimits.OrDefault(IntOrNull(reader, 11), RealOrNull(reader, 12), RealOrNull(reader, 13), RealOrNull(reader, 14));

        // The marker tells a reading with every figure unavailable from no reading at all.
        var reading = IntOrNull(reader, 15) is 1
            ? new CapacityReading(IntOrNull(reader, 16), RealOrNull(reader, 17), RealOrNull(reader, 18), RealOrNull(reader, 19), limits)
            : null;

        var checkIn = new LoopCheckIn(
            reader.GetString(0),
            kind,
            activity,
            reader.GetInt32(3),
            new LoopHeldWork(reader.GetInt32(4), reader.GetInt32(5), reader.GetInt32(6), reader.GetInt32(7)),
            Instant(reader.GetString(8))!.Value)
        {
            Limits = limits,
            Reading = reading,
            WorkWaiting = IntOrNull(reader, 20),
            // A row from before the column, or one no wait has moved since its check-in, holds none.
            ReportedAt = Instant(reader.IsDBNull(21) ? null : reader.GetString(21)),
            // A row from before the column, or a loop that serves every repository, names none.
            Repository = reader.IsDBNull(22) ? null : reader.GetString(22),
            AccountFolder = reader.IsDBNull(23) ? null : reader.GetString(23),
            // A row from before the columns took both.
            AnswersQuestions = reader.IsDBNull(24) || reader.GetBoolean(24),
            DecidesGates = reader.IsDBNull(25) || reader.GetBoolean(25)
        };

        return new LoopSession(checkIn, command, Instant(reader.IsDBNull(10) ? null : reader.GetString(10)));
    }

    private static int? IntOrNull(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);

    private static double? RealOrNull(SqliteDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : reader.GetDouble(ordinal);

    private static object Value(int? value) => value is { } some ? some : DBNull.Value;

    private static object Value(double? value) => value is { } some ? some : DBNull.Value;

    private static async Task WriteAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        LoopSession loop,
        bool keepCommand,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        var commandColumns = keepCommand
            ? string.Empty
            : ", command = excluded.command, command_set_at = excluded.command_set_at";

        command.CommandText =
            $"""
            INSERT INTO loop_check_ins ({Columns})
            VALUES ($session_id, $kind, $activity, $heartbeat_minutes, $held_requests, $held_deliveries,
                    $held_sessions, $held_notes, $checked_in_at, $command, $command_set_at,
                    $limit_sessions, $limit_usage_percent, $limit_cpu_percent, $limit_min_free_gb,
                    $reading_taken, $reading_working_sessions, $reading_plan_usage_percent, $reading_cpu_percent,
                    $reading_free_memory_gb, $work_waiting, $reported_at, $repository, $account_folder,
                    $answers_questions, $decides_gates)
            ON CONFLICT (session_id) DO UPDATE SET
                kind = excluded.kind, activity = excluded.activity, heartbeat_minutes = excluded.heartbeat_minutes,
                held_requests = excluded.held_requests, held_deliveries = excluded.held_deliveries,
                held_sessions = excluded.held_sessions, held_notes = excluded.held_notes,
                checked_in_at = excluded.checked_in_at,
                limit_sessions = excluded.limit_sessions, limit_usage_percent = excluded.limit_usage_percent,
                limit_cpu_percent = excluded.limit_cpu_percent, limit_min_free_gb = excluded.limit_min_free_gb,
                reading_taken = excluded.reading_taken, reading_working_sessions = excluded.reading_working_sessions,
                reading_plan_usage_percent = excluded.reading_plan_usage_percent,
                reading_cpu_percent = excluded.reading_cpu_percent, reading_free_memory_gb = excluded.reading_free_memory_gb,
                work_waiting = excluded.work_waiting, reported_at = excluded.reported_at,
                repository = excluded.repository, account_folder = excluded.account_folder,
                answers_questions = excluded.answers_questions, decides_gates = excluded.decides_gates{commandColumns};
            """;

        var checkIn = loop.CheckIn;
        var reading = checkIn.Reading;

        command.Parameters.AddWithValue("$session_id", checkIn.SessionId);
        command.Parameters.AddWithValue("$kind", checkIn.Kind.ToString());
        command.Parameters.AddWithValue("$activity", checkIn.Activity.ToString());
        command.Parameters.AddWithValue("$heartbeat_minutes", checkIn.HeartbeatMinutes);
        command.Parameters.AddWithValue("$held_requests", checkIn.Held.Requests);
        command.Parameters.AddWithValue("$held_deliveries", checkIn.Held.Deliveries);
        command.Parameters.AddWithValue("$held_sessions", checkIn.Held.Sessions);
        command.Parameters.AddWithValue("$held_notes", checkIn.Held.Notes);
        command.Parameters.AddWithValue("$checked_in_at", Text(checkIn.At)!);
        command.Parameters.AddWithValue("$command", loop.Command.ToString());
        command.Parameters.AddWithValue("$command_set_at", (object?)Text(loop.CommandSetAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$limit_sessions", checkIn.Limits.Sessions);
        command.Parameters.AddWithValue("$limit_usage_percent", checkIn.Limits.UsagePercent);
        command.Parameters.AddWithValue("$limit_cpu_percent", checkIn.Limits.CpuPercent);
        command.Parameters.AddWithValue("$limit_min_free_gb", checkIn.Limits.MinFreeGb);
        command.Parameters.AddWithValue("$reading_taken", Value(reading is null ? null : 1));
        command.Parameters.AddWithValue("$reading_working_sessions", Value(reading?.WorkingSessions));
        command.Parameters.AddWithValue("$reading_plan_usage_percent", Value(reading?.PlanUsagePercent));
        command.Parameters.AddWithValue("$reading_cpu_percent", Value(reading?.CpuPercent));
        command.Parameters.AddWithValue("$reading_free_memory_gb", Value(reading?.FreeMemoryGb));
        command.Parameters.AddWithValue("$work_waiting", Value(checkIn.WorkWaiting));
        command.Parameters.AddWithValue("$reported_at", (object?)Text(checkIn.ReportedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$repository", (object?)checkIn.Repository ?? DBNull.Value);
        command.Parameters.AddWithValue("$account_folder", (object?)checkIn.AccountFolder ?? DBNull.Value);
        command.Parameters.AddWithValue("$answers_questions", checkIn.AnswersQuestions);
        command.Parameters.AddWithValue("$decides_gates", checkIn.DecidesGates);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A member written by name; numeric text is no name this register writes.</summary>
    private static bool Named<TEnum>(string text, out TEnum value) where TEnum : struct, Enum =>
        Enum.TryParse(text, ignoreCase: false, out value) && Enum.IsDefined(value) && !char.IsAsciiDigit(text.FirstOrDefault());

    private static string? Text(DateTimeOffset? instant) =>
        instant?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset? Instant(string? text) =>
        text is null ? null : DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "loop_check_ins",
        ddl: """
            CREATE TABLE IF NOT EXISTS loop_check_ins (
                session_id        TEXT PRIMARY KEY NOT NULL,
                kind              TEXT NOT NULL,
                activity          TEXT NOT NULL,
                heartbeat_minutes INTEGER NOT NULL,
                held_requests     INTEGER NOT NULL,
                held_deliveries   INTEGER NOT NULL,
                held_sessions     INTEGER NOT NULL,
                held_notes        INTEGER NOT NULL,
                checked_in_at     TEXT NOT NULL,
                command           TEXT NOT NULL,
                command_set_at    TEXT NULL
            );
            """,
        columns:
        [
            // The check-in's limits, the reading the app took at it and the work waiting then
            // (local ADR 0094 §13), added after the table shipped. A null limit reads as its
            // default; no reading_taken marker reads as no reading; a null work_waiting is unknown.
            new("loop_check_ins", "limit_sessions", "INTEGER NULL"),
            new("loop_check_ins", "limit_usage_percent", "REAL NULL"),
            new("loop_check_ins", "limit_cpu_percent", "REAL NULL"),
            new("loop_check_ins", "limit_min_free_gb", "REAL NULL"),
            new("loop_check_ins", "reading_taken", "INTEGER NULL"),
            new("loop_check_ins", "reading_working_sessions", "INTEGER NULL"),
            new("loop_check_ins", "reading_plan_usage_percent", "REAL NULL"),
            new("loop_check_ins", "reading_cpu_percent", "REAL NULL"),
            new("loop_check_ins", "reading_free_memory_gb", "REAL NULL"),
            new("loop_check_ins", "work_waiting", "INTEGER NULL"),
            // The full check-in's own time once a dispatch wait moved checked_in_at past it
            // (local ADR 0094 §12); null reads as checked_in_at, which a row from before it is.
            new("loop_check_ins", "reported_at", "TEXT NULL"),
            // The repository a project manager checks in for (local ADR 0094 §16); null for a
            // loop that serves every repository, which every row from before it is.
            new("loop_check_ins", "repository", "TEXT NULL"),
            // The account folder a dispatcher named (local ADR 0094 §13); null when it named none.
            new("loop_check_ins", "account_folder", "TEXT NULL"),
            // Which work a project manager takes (local ADR 0094 §17); null reads true.
            new("loop_check_ins", "answers_questions", "INTEGER NULL"),
            new("loop_check_ins", "decides_gates", "INTEGER NULL")
        ]);
}

/// <summary>
/// A <see cref="SqliteLoopRegister"/> that follows a workspace root somebody can move while
/// the app is open — the arrangement <see cref="RootedSqliteSessionRequestStore"/> uses, over
/// the same file.
/// </summary>
public sealed class RootedSqliteLoopRegister(Func<string> currentRootDirectory, TimeProvider? clock = null) : ILoopRegister
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _gate = new();
    private string? _rootDirectory;
    private SqliteLoopRegister? _register;

    private SqliteLoopRegister Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_gate)
            {
                if (_register is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _register = new SqliteLoopRegister(root, clock);
                }

                return _register;
            }
        }
    }

    public Task<LoopSession> CheckInAsync(LoopCheckIn checkIn, CancellationToken cancellationToken = default) =>
        Current.CheckInAsync(checkIn, cancellationToken);

    public Task<LoopSession?> RecordWaitAsync(string sessionId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Current.RecordWaitAsync(sessionId, at, cancellationToken);

    public Task<LoopSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default) =>
        Current.GetAsync(sessionId, cancellationToken);

    public Task<IReadOnlyList<LoopSession>> ListAsync(CancellationToken cancellationToken = default) =>
        Current.ListAsync(cancellationToken);

    public Task<LoopSession?> SetCommandAsync(string sessionId, LoopCommand command, CancellationToken cancellationToken = default) =>
        Current.SetCommandAsync(sessionId, command, cancellationToken);
}
