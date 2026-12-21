using System.Globalization;
using System.Text.Json;

using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Abstractions.Goals;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals;
using Backlog.Modules.Work.Goals.Domain;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;

namespace Backlog.Modules.Work.Adapters.Goals.Sqlite;

/// <summary>
/// Local-first <see cref="IGoalRepository"/>: one row per goal in <c>work_goal</c>, each the
/// whole goal as one JSON document, since the goal is the consistency boundary for its
/// attachments. The row is also the travelling <c>goal</c> document (local ADR 0097 §8),
/// kept verbatim at the stamp it arrived with; a deleted goal leaves a tombstone row. The row's
/// <c>version</c>, which the document does not carry, moves on with every write of this store,
/// and a save writes only over the version its goal was loaded at (inherited ADR 0015, rule 8).
/// A change-journal restore writes the journalled columns alone and leaves the version as it is
/// (local ADR 0086 §12).
/// </summary>
/// <remarks>Creates only its own table (inherited ADR 0005). A document that will not parse
/// is skipped rather than rewritten, so a bad write never becomes data loss.</remarks>
public sealed class SqliteGoalRepository : IGoalRepository, IGoalReplicaStore
{
    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A repository over the database in the given folder, or in the default
    /// per-user app-data folder when null — the same file the tasks use.</summary>
    /// <param name="clock">The clock a write is stamped from (app-defaults ADR 0006); the
    /// system's when not given.</param>
    public SqliteGoalRepository(string? rootDir = null, TimeProvider? clock = null)
    {
        var root = rootDir ?? SqliteDatabaseFile.DefaultRoot;

        _databasePath = SqliteDatabaseFile.PathFor(root);
        _clock = clock ?? TimeProvider.System;
    }

    public string DatabasePath => _databasePath;

    public async Task<IReadOnlyList<Goal>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document, created_at, version FROM work_goal;";

        var all = new List<Goal>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Parse(reader.GetString(0), reader.GetString(1), RowVersion(reader.GetInt64(2))) is { } goal) all.Add(goal);
        }

        return [.. GoalOrder.Sort(all, goal => goal.Rank, goal => goal.CreatedAt, goal => goal.Id.Value)];
    }

    private static DateTimeOffset? Moment(string stored) =>
        DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) ? moment : null;

    public async Task<Goal?> GetAsync(GoalId id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document, created_at, version FROM work_goal WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id.Value));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? Parse(reader.GetString(0), reader.GetString(1), RowVersion(reader.GetInt64(2)))
            : null;
    }

    public async Task<bool> SaveAsync(Goal goal, uint expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(goal);

        var id = goal.Id.Value;
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        // What a newer build wrote into the stored goal and this one does not know is
        // written back with it, so an edit here does not strip it.
        var extra = await StoredExtraAsync(connection, id, cancellationToken).ConfigureAwait(false);
        var document = JsonSerializer.Serialize(GoalDocument.From(goal) with { Extra = extra }, GoalDocument.JsonOptions);

        var stamp = await NextStampAsync(connection, id, cancellationToken).ConfigureAwait(false);

        return await UpsertAsync(connection, id, document, stamp, goal.CreatedAt ?? stamp, expectedVersion, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Dictionary<string, JsonElement>?> StoredExtraAsync(SqliteConnection connection, Guid id, CancellationToken cancellationToken)
    {
        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT document FROM work_goal WHERE id = $id;";
        read.Parameters.AddWithValue("$id", Key(id));

        return await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string stored
               && ParseDocument(stored) is { IsTombstone: false, Extra: { Count: > 0 } extra }
            ? extra
            : null;
    }

    /// <summary>
    /// Replaces the goal's row with its tombstone: <see cref="ListAsync"/> and
    /// <see cref="GetAsync"/> skip it, and the row is stamped later than it was, as a save
    /// is — so the next push carries the deletion, and an older copy of the goal is refused
    /// on its stamp. An id with no row writes nothing.
    /// </summary>
    public Task DeleteAsync(GoalId id, CancellationToken cancellationToken = default) =>
        TombstoneAsync(id.Value, held: null, cancellationToken);

    /// <summary>
    /// Tombstones the goal as <see cref="DeleteAsync"/> does, but only while its row
    /// still holds the stamp <paramref name="held"/>, or whatever it holds when that is
    /// null — how a restore takes back a goal a change set created without deleting an
    /// edit made since (local ADR 0086 §9). True when a row was written.
    /// </summary>
    internal async Task<bool> TombstoneAsync(Guid id, string? held, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        string title;
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT document FROM work_goal WHERE id = $id;";
            read.Parameters.AddWithValue("$id", Key(id));
            if (await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string stored) return false;

            title = ParseDocument(stored)?.Title ?? string.Empty;
        }

        var stamp = await NextStampAsync(connection, id, cancellationToken).ConfigureAwait(false);
        var tombstone = JsonSerializer.Serialize(GoalDocument.Tombstone(id, title, stamp), GoalDocument.JsonOptions);

        // Under the current change set (local ADR 0086 §7), so the revision the
        // trigger writes keeps the goal as it was before the tombstone.
        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;
        command.CommandText = "UPDATE work_goal SET document = $document, updated_at = $updated_at, version = version + 1 WHERE id = $id AND ($held IS NULL OR updated_at = $held);";
        command.Parameters.AddWithValue("$id", Key(id));
        command.Parameters.AddWithValue("$document", tombstone);
        command.Parameters.AddWithValue("$updated_at", Stamp(stamp));
        command.Parameters.AddWithValue("$held", (object?)held ?? DBNull.Value);

        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return false;

        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    // --- The replicated documents -------------------------------------------

    /// <summary>Every row's document and stamp exactly as stored, tombstones included, in
    /// the person's order; a tombstone, which holds no place, by when its row was set.</summary>
    public async Task<IReadOnlyList<GoalReplicaCopyDto>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT id, document, updated_at, created_at FROM work_goal;";

        var all = new List<(GoalReplicaCopyDto Copy, long? Rank, DateTimeOffset? CreatedAt)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Copy(reader.GetString(0), reader.GetString(1), reader.GetString(2)) is not { } copy) continue;

            var document = ParseDocument(copy.Content);
            all.Add((copy, document?.Rank, document?.CreatedAt ?? Moment(reader.GetString(3))));
        }

        return [.. GoalOrder.Sort(all, entry => entry.Rank, entry => entry.CreatedAt, entry => entry.Copy.Id).Select(entry => entry.Copy)];
    }

    public async Task<GoalReplicaCopyDto?> ReadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT id, document, updated_at FROM work_goal WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? Copy(reader.GetString(0), reader.GetString(1), reader.GetString(2))
            : null;
    }

    /// <summary>Stores another device's goal verbatim, at the stamp it arrived with, and moves the
    /// row's version on, so a save of the goal as loaded before it is refused.
    /// Refused, with nothing written, when the text is not a goal this build can read or
    /// names another goal than the copy claims. A tombstone is a copy like any other:
    /// written here, it deletes the goal here.</summary>
    public async Task<bool> TryWriteAsync(GoalReplicaCopyDto copy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(copy);

        if (ParseDocument(copy.Content) is not { } document || document.Id != copy.Id) return false;

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        // A goal this device never held is placed by when it was set, as the document
        // says, not by the stamp of its last edit — so every device lists the goals alike.
        return await UpsertAsync(connection, copy.Id, copy.Content, copy.UpdatedAt, document.CreatedAt ?? copy.UpdatedAt, expectedVersion: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds the row at version 0, or replaces its document and moves its version on —
    /// only while it is at <paramref name="expectedVersion"/>, when one is given. True when a row
    /// was written.</summary>
    private static async Task<bool> UpsertAsync(
        SqliteConnection connection,
        Guid id,
        string document,
        DateTimeOffset stamp,
        DateTimeOffset createdAt,
        uint? expectedVersion,
        CancellationToken cancellationToken)
    {
        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;
        command.CommandText =
            """
            INSERT INTO work_goal (id, document, created_at, updated_at, version)
            VALUES ($id, $document, $created_at, $updated_at, 0)
            ON CONFLICT(id) DO UPDATE SET
                document = excluded.document,
                updated_at = excluded.updated_at,
                version = work_goal.version + 1
            WHERE $expected IS NULL OR work_goal.version = $expected;
            """;

        command.Parameters.AddWithValue("$id", Key(id));
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$updated_at", Stamp(stamp));
        command.Parameters.AddWithValue("$created_at", Stamp(createdAt));
        command.Parameters.AddWithValue("$expected", expectedVersion is { } expected ? (long)expected : DBNull.Value);

        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return false;

        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>A row's version as the goal carries it; a row is never written past
    /// <see cref="uint.MaxValue"/> times.</summary>
    private static uint RowVersion(long stored) => (uint)Math.Clamp(stored, 0, uint.MaxValue);

    /// <summary>Now, but never at or before the stamp the row already holds, for the
    /// reason the series gives: a copy from a device whose clock runs ahead must not make a
    /// later edit here read as older.</summary>
    private async Task<DateTimeOffset> NextStampAsync(SqliteConnection connection, Guid id, CancellationToken cancellationToken)
    {
        var stamp = _clock.GetUtcNow();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM work_goal WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id));

        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string stored)
        {
            var held = DateTimeOffset.Parse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            if (stamp <= held) stamp = held.AddTicks(1);
        }

        return stamp;
    }

    private static GoalReplicaCopyDto? Copy(string id, string document, string stamp)
    {
        if (string.IsNullOrWhiteSpace(document) || !Guid.TryParse(id, out var key)) return null;

        return new GoalReplicaCopyDto(
            key,
            ParseDocument(document)?.Title ?? string.Empty,
            document,
            DateTimeOffset.Parse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    /// <summary>The goal a row holds, or null for a tombstone and for a document this build
    /// cannot read. A document that does not say when the goal was set reads as set at its
    /// row's <c>created_at</c> — the stamp of its first save, where the row has always listed
    /// it — so the store's order and the order <see cref="Modules.Work.Goals.Services.GoalOrdering"/> counts a move in are
    /// one order, both by <see cref="GoalOrder.Key"/>.</summary>
    private static Goal? Parse(string document, string rowCreatedAt, uint version) =>
        ParseDocument(document) is { IsTombstone: false } parsed ? parsed.ToGoal(Moment(rowCreatedAt), version) : null;

    /// <summary>The stored document — a goal or a tombstone — or null for one this build
    /// cannot read.</summary>
    private static GoalDocument? ParseDocument(string document)
    {
        if (string.IsNullOrWhiteSpace(document)) return null;

        try
        {
            var parsed = JsonSerializer.Deserialize<GoalDocument>(document, GoalDocument.JsonOptions);
            if (parsed is null) return null;

            // Read through once, as a goal, so a document that will not load is refused
            // here rather than discovered on the next ListAsync.
            if (!parsed.IsTombstone) _ = parsed.ToGoal();
            return parsed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Key(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private static string Stamp(DateTimeOffset stamp) => stamp.ToString("O", CultureInfo.InvariantCulture);

    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(databasePath, Schema, JournalSchema, cancellationToken);

    /// <summary>The triggers that write a <c>goal</c> revision for every write of a goal
    /// row, a tombstone included (local ADR 0086 §7).</summary>
    internal static readonly SqliteSchemaDefinition JournalSchema = new(
        owner: "journal:work_goal",
        ddl: SqliteJournal.Triggers("work_goal", "goal", ["id", "document", "created_at", "updated_at"]));

    /// <summary>
    /// The table's migration: idempotent DDL run on any open the file is not yet stamped
    /// for (local ADR 0086 §1 and §4), under its own stamp so the series' setup and this
    /// one never re-run each other. An existing <c>backlog.db</c> gains the table and loses
    /// nothing. A file holding <c>goals_goals</c> or <c>progress_goals</c> has their rows
    /// copied over, <c>goals_goals</c> first so its rows win, and those tables stay unread
    /// (local ADR 0097 §12). The <c>version</c> column came later: a row written before it
    /// reads at version 0.
    /// </summary>
    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "work_goal",
        ddl: """
            CREATE TABLE IF NOT EXISTS work_goal (
                id         TEXT PRIMARY KEY NOT NULL,
                document   TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """,
        columns:
        [
            new SqliteColumn("work_goal", "version", "INTEGER NOT NULL DEFAULT 0"),
        ],
        renamedTables:
        [
            new SqliteRenamedTable("goals_goals", "work_goal", ["id", "document", "created_at", "updated_at"]),
            new SqliteRenamedTable("progress_goals", "work_goal", ["id", "document", "created_at", "updated_at"]),
        ]);
}
