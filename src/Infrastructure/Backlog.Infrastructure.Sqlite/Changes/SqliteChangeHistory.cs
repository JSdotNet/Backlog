using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// Keeps the change journal bounded (local ADR 0071 §6): drops the revisions and
/// change sets older than the retention period, or all of them when the person
/// clears the history.
/// <para>
/// A change set goes whole: its revisions are deleted together once the newest of
/// them is older than the cutoff, and the change set with them. One that went on
/// joining writes past the cutoff keeps every revision until the last ages out, so a
/// restore never meets a change set missing part of what it replaced.
/// </para>
/// <para>
/// Deleting leaves the freed pages inside the file. So a purge that deleted anything
/// is followed by <c>VACUUM</c> and a truncating checkpoint, and the live file on disk
/// shrinks. A backup is not what it shrinks: the backup's copy already leaves the
/// journal out (local ADR 0071 §6).
/// </para>
/// <para>
/// A database file that is not there yet is left alone: there is no history in it,
/// and creating one to delete nothing would put an empty backlog where the person
/// expects none.
/// </para>
/// </summary>
public static class SqliteChangeHistory
{
    /// <summary>Deletes every change set whose newest revision was recorded before
    /// <paramref name="cutoff"/>, with all its revisions, and every change set started
    /// before it that holds none, in one transaction.</summary>
    public static async Task<ChangeHistoryPurge> PruneAsync(
        string databasePath,
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        if (!File.Exists(databasePath)) return ChangeHistoryPurge.None;

        var instant = cutoff.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

        return await PurgeAsync(
            databasePath,
            """
            DELETE FROM revisions
            WHERE change_set_id IN (
                SELECT change_set_id FROM revisions
                GROUP BY change_set_id
                HAVING max(recorded_at) < $cutoff);
            """,
            """
            DELETE FROM change_sets
            WHERE started_at < $cutoff
              AND NOT EXISTS (SELECT 1 FROM revisions WHERE revisions.change_set_id = change_sets.id);
            """,
            instant,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes every revision and every change set, in one transaction. It
    /// cannot be undone: nothing else keeps them.</summary>
    public static async Task<ChangeHistoryPurge> ClearAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        if (!File.Exists(databasePath)) return ChangeHistoryPurge.None;

        return await PurgeAsync(
            databasePath,
            "DELETE FROM revisions;",
            "DELETE FROM change_sets;",
            cutoff: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Empties the journal in a <em>copy</em> of the database and vacuums it, so the
    /// file shrinks by what the journal held — what the backup worker does to its
    /// temporary copy before reading the bytes (local ADR 0071 §6).
    /// <para>
    /// Unlike <see cref="ClearAsync"/> it runs no schema setup and pools no
    /// connection: a copy of a database that never had a journal is left as it is,
    /// and the file is free to read and delete the moment this returns. The tables
    /// and their triggers stay, so a restored copy journals again at its next write.
    /// </para>
    /// </summary>
    public static async Task<ChangeHistoryPurge> ClearCopyAsync(
        string copyPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(copyPath);

        if (!File.Exists(copyPath)) return ChangeHistoryPurge.None;

        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = copyPath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        if (!await HasTableAsync(connection, "revisions", cancellationToken).ConfigureAwait(false)
            || !await HasTableAsync(connection, "change_sets", cancellationToken).ConfigureAwait(false))
        {
            return ChangeHistoryPurge.None;
        }

        int revisions;
        int changeSets;
        await using (var transaction = (SqliteTransaction)await connection
                         .BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            revisions = await ExecuteAsync(connection, transaction, "DELETE FROM revisions;", null, cancellationToken).ConfigureAwait(false);
            changeSets = await ExecuteAsync(connection, transaction, "DELETE FROM change_sets;", null, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (revisions + changeSets > 0)
        {
            // As in PurgeAsync: outside the transaction, and the checkpoint puts the
            // rewritten pages into the file itself, which is what the caller reads.
            await using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "VACUUM; PRAGMA wal_checkpoint(TRUNCATE);";
            await vacuum.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        return new ChangeHistoryPurge(revisions, changeSets);
    }

    private static async Task<bool> HasTableAsync(
        SqliteConnection connection,
        string table,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return Convert.ToInt64(
            await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
            CultureInfo.InvariantCulture) > 0;
    }

    private static async Task<ChangeHistoryPurge> PurgeAsync(
        string databasePath,
        string revisionsSql,
        string changeSetsSql,
        string? cutoff,
        CancellationToken cancellationToken)
    {
        await using var connection = await SqliteSchema
            .OpenAsync(databasePath, SqliteChangeSets.Schema, cancellationToken).ConfigureAwait(false);
        await SqliteJournal.EnsureAsync(connection, cancellationToken).ConfigureAwait(false);

        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var revisions = await ExecuteAsync(connection, transaction, revisionsSql, cutoff, cancellationToken).ConfigureAwait(false);
        var changeSets = await ExecuteAsync(connection, transaction, changeSetsSql, cutoff, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (revisions + changeSets > 0)
        {
            // Outside the transaction: VACUUM refuses to run inside one. The
            // checkpoint folds the rewritten pages back and truncates the log, so
            // the file's own size is what was freed.
            await using var vacuum = connection.CreateCommand();
            vacuum.CommandText = "VACUUM; PRAGMA wal_checkpoint(TRUNCATE);";
            await vacuum.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        return new ChangeHistoryPurge(revisions, changeSets);
    }

    private static async Task<int> ExecuteAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        string? cutoff,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        if (cutoff is not null) command.Parameters.AddWithValue("$cutoff", cutoff);
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>How many revisions and change sets one prune or clear deleted.</summary>
public sealed record ChangeHistoryPurge(int Revisions, int ChangeSets)
{
    /// <summary>Nothing deleted.</summary>
    public static ChangeHistoryPurge None { get; } = new(0, 0);
}
