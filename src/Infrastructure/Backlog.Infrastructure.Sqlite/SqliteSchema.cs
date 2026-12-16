using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// The open every repository in this project shares. The tables are each
/// repository's own (inherited ADR 0014), so the schema stays with its owner and
/// arrives here as a <see cref="SqliteSchemaDefinition"/>; what is shared is the
/// file, the way into it, and the stamp that says a file has had an owner's
/// setup already.
/// </summary>
public static class SqliteSchema
{
    /// <summary>One row per owner: the fingerprint of the setup that last ran
    /// against this file. Not <c>PRAGMA user_version</c>, which is one number per
    /// file — every repository here shares <c>backlog.db</c>, and one number
    /// would have to answer for all of their schemas at once.</summary>
    private const string StampTable = "schema_stamps";

    /// <summary>Creates the database folder and file if they are not there yet,
    /// sets WAL, and brings <paramref name="schema"/> up to date before handing
    /// the connection back — disposing it if any of that fails.
    /// <para>
    /// Called on the way into every operation, but the setup itself runs only
    /// when the file's stamp for this owner is not this build's fingerprint: one
    /// indexed read instead of the DDL, the column probes and the seeding
    /// <c>UPDATE</c>s on every open. The stamp lives in the file rather than in
    /// this process, which is what keeps it right when somebody moves or deletes
    /// the file underneath a running app — a new or replaced file has no stamp,
    /// reads as never set up, and gets the setup again.
    /// </para></summary>
    public static async Task<SqliteConnection> OpenAsync(
        string databasePath,
        SqliteSchemaDefinition schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);

        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var connection = new SqliteConnection(ConnectionString(databasePath));

        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await EnsureAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken).ConfigureAwait(false);

            await EnsureSetUpAsync(connection, schema, cancellationToken).ConfigureAwait(false);

            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Brings a second owner's <paramref name="schema"/> up to date on a
    /// connection another owner opened — a shared table, such as the change journal's,
    /// that the opener writes beside its own. One indexed read when the stamp is
    /// current. Call it outside any transaction: the setup runs in one of its own.
    /// <para>
    /// One write transaction for the whole setup, not one commit per statement. Every
    /// store opening a fresh <c>backlog.db</c> sets itself up at once, and the bootstrap
    /// with them; a setup that committed each statement held the file's one write lock
    /// across a stream of commits — each a sync on a slow disk — and the other openers,
    /// which poll for that lock, ran out their busy timeout with "database is locked"
    /// before it ended. The stamp is read again once the lock is held, so an opener that
    /// waited while another set the same owner up finds it done and writes nothing.
    /// </para></summary>
    public static async Task EnsureSetUpAsync(
        SqliteConnection connection,
        SqliteSchemaDefinition schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);

        if (await IsStampedAsync(connection, null, schema, cancellationToken).ConfigureAwait(false)) return;

        // Not deferred: BEGIN IMMEDIATE takes the write lock before the stamp is read
        // again, so no other setup of this owner can land between that read and the setup.
        await using var transaction = connection.BeginTransaction(deferred: false);

        if (await IsStampedAsync(connection, transaction, schema, cancellationToken).ConfigureAwait(false)) return;

        await SetUpAsync(connection, transaction, schema, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> IsStampedAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        SqliteSchemaDefinition schema,
        CancellationToken cancellationToken) =>
        string.Equals(
            await ReadStampAsync(connection, transaction, schema.Owner, cancellationToken).ConfigureAwait(false),
            schema.Fingerprint,
            StringComparison.Ordinal);

    /// <summary>The connection string every repository opens
    /// <paramref name="databasePath"/> with. Microsoft.Data.Sqlite keys its
    /// pools by the exact string, so whoever clears this database's pool has to
    /// ask with this one — see <see cref="SqliteDatabaseFile.ReleasePool"/>.</summary>
    public static string ConnectionString(string databasePath) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();

    /// <summary>Runs one batch of idempotent DDL against an open connection.</summary>
    public static Task EnsureAsync(SqliteConnection connection, string ddl, CancellationToken cancellationToken) =>
        EnsureAsync(connection, null, ddl, cancellationToken);

    private static async Task EnsureAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string ddl,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = ddl;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The whole of an owner's setup, every statement idempotent (local
    /// ADR 0006): the DDL, then each missing column, then the statements that need
    /// those columns — and the stamp last, all in <paramref name="transaction"/>, so a
    /// setup that fails halfway leaves nothing and runs again on the next open.</summary>
    private static async Task SetUpAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        SqliteSchemaDefinition schema,
        CancellationToken cancellationToken)
    {
        await EnsureAsync(connection, transaction, schema.Ddl, cancellationToken).ConfigureAwait(false);

        foreach (var renamed in schema.RenamedTables)
        {
            await CopyRenamedAsync(connection, transaction, renamed, cancellationToken).ConfigureAwait(false);
        }

        foreach (var table in schema.Columns.GroupBy(column => column.Table, StringComparer.OrdinalIgnoreCase))
        {
            // Read under the write lock, so no other setup adds a column between this
            // read and the ALTER below.
            var present = await ColumnsOfAsync(connection, transaction, table.Key, cancellationToken).ConfigureAwait(false);

            foreach (var column in table.Where(column => !present.Contains(column.Name)))
            {
                await EnsureAsync(
                    connection,
                    transaction,
                    $"ALTER TABLE {column.Table} ADD COLUMN {column.Name} {column.Definition};",
                    cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var statement in schema.AfterColumns)
        {
            await EnsureAsync(connection, transaction, statement, cancellationToken).ConfigureAwait(false);
        }

        await using var stamp = connection.CreateCommand();
        stamp.Transaction = transaction;
        stamp.CommandText = $"""
            CREATE TABLE IF NOT EXISTS {StampTable} (
                owner       TEXT PRIMARY KEY NOT NULL,
                fingerprint TEXT NOT NULL
            );
            INSERT INTO {StampTable} (owner, fingerprint) VALUES ($owner, $fingerprint)
            ON CONFLICT(owner) DO UPDATE SET fingerprint = excluded.fingerprint;
            """;
        stamp.Parameters.AddWithValue("$owner", schema.Owner);
        stamp.Parameters.AddWithValue("$fingerprint", schema.Fingerprint);
        await stamp.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Copies the rows of a table a build before a rename wrote into the table
    /// under its new name, when the file still has the old one (local ADR 0073 §10). A row
    /// the new table already holds is kept as it is, so the copy is idempotent. It runs only
    /// inside a setup, and a setup runs only while the owner's stamp is missing or stale, so
    /// the copy happens once: a row an older build writes into the old table afterwards is
    /// not carried over and stays where it was written. The old table
    /// stays in the file, unread: local ADR 0006 adds and never drops.</summary>
    private static async Task CopyRenamedAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        SqliteRenamedTable renamed,
        CancellationToken cancellationToken)
    {
        await using (var probe = connection.CreateCommand())
        {
            probe.Transaction = transaction;
            probe.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name;";
            probe.Parameters.AddWithValue("$name", renamed.From);
            if (await probe.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null) return;
        }

        var columns = string.Join(", ", renamed.Columns);
        await EnsureAsync(
            connection,
            transaction,
            $"INSERT OR IGNORE INTO {renamed.To} ({columns}) SELECT {columns} FROM {renamed.From};",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The fingerprint the file was last set up with for
    /// <paramref name="owner"/>, or null when it never was — including a file with
    /// no stamp table at all, which is every file a build before the stamp wrote
    /// and every file created since this process last looked.</summary>
    private static async Task<string?> ReadStampAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string owner,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT fingerprint FROM {StampTable} WHERE owner = $owner;";
        command.Parameters.AddWithValue("$owner", owner);

        try
        {
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1
                                          && ex.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
        {
            // The stamp table is not there yet. A catch rather than a sqlite_master
            // probe first, so the ordinary open — stamped — is one statement and
            // only a new file pays for this.
            return null;
        }
    }

    /// <summary>Every column <paramref name="table"/> has, read once — one
    /// <c>PRAGMA table_info</c> per table, however many columns are checked
    /// against it.</summary>
    private static async Task<HashSet<string>> ColumnsOfAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        CancellationToken cancellationToken)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var probe = connection.CreateCommand();
        probe.Transaction = transaction;
        probe.CommandText = $"PRAGMA table_info({table});";
        await using var reader = await probe.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var nameOrdinal = reader.GetOrdinal("name");
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            columns.Add(reader.GetString(nameOrdinal));
        }

        return columns;
    }
}

/// <summary>A column added to a table that may already have rows: additive, and
/// nullable or defaulted (local ADR 0006). Every part is a compile-time constant
/// from the owning repository and never anything a caller supplies, which is
/// what makes composing the DDL by string safe.</summary>
public sealed record SqliteColumn(string Table, string Name, string Definition);

/// <summary>A table renamed after files already held it (local ADR 0073 §10): the setup
/// copies <paramref name="Columns"/> of every row of <paramref name="From"/> into
/// <paramref name="To"/>, which the owner's DDL creates. Every part is a compile-time
/// constant from the owning repository, as <see cref="SqliteColumn"/>'s are.</summary>
public sealed record SqliteRenamedTable(string From, string To, IReadOnlyList<string> Columns);

/// <summary>
/// One repository's setup, written as data so the stamp can be derived from it.
/// <para>
/// <see cref="Fingerprint"/> is a hash of every statement here, so the setup
/// reruns on a file stamped by any other version of it — a column added, an
/// index added, a seed changed — without anybody having to remember to raise a
/// version number. A number somebody forgets passes every test, because tests
/// start from a new file; it fails only on the files people already have.
/// </para>
/// </summary>
public sealed class SqliteSchemaDefinition
{
    /// <param name="owner">The stamp's key — one per repository sharing the file.</param>
    /// <param name="ddl">The <c>IF NOT EXISTS</c> tables and indexes, run first.</param>
    /// <param name="columns">Columns added after their table already had rows.</param>
    /// <param name="afterColumns">Statements that need those columns — seeds,
    /// rewrites of a retired value, an index over an added column — run after them,
    /// in order. Each idempotent by construction (local ADR 0006).</param>
    /// <param name="renamedTables">Tables the DDL creates under a new name, whose rows
    /// are copied over from the old name right after it.</param>
    public SqliteSchemaDefinition(
        string owner,
        string ddl,
        IReadOnlyList<SqliteColumn>? columns = null,
        IReadOnlyList<string>? afterColumns = null,
        IReadOnlyList<SqliteRenamedTable>? renamedTables = null)
    {
        Owner = owner;
        Ddl = ddl;
        Columns = columns ?? [];
        AfterColumns = afterColumns ?? [];
        RenamedTables = renamedTables ?? [];
        Fingerprint = ComputeFingerprint();
    }

    public IReadOnlyList<SqliteRenamedTable> RenamedTables { get; }

    public string Owner { get; }

    public string Ddl { get; }

    public IReadOnlyList<SqliteColumn> Columns { get; }

    public IReadOnlyList<string> AfterColumns { get; }

    public string Fingerprint { get; }

    private string ComputeFingerprint()
    {
        // Unit separators between the parts, so no two different definitions
        // concatenate to the same text.
        var text = new StringBuilder(Ddl).Append('\u001f');
        foreach (var column in Columns)
        {
            text.Append(column.Table).Append('\u001e').Append(column.Name).Append('\u001e').Append(column.Definition).Append('\u001f');
        }

        text.Append('\u001d');
        foreach (var statement in AfterColumns)
        {
            text.Append(statement).Append('\u001f');
        }

        // Only a definition that renames a table adds to the text, so every other owner's
        // fingerprint — and with it every stamped file — stays as it was.
        foreach (var renamed in RenamedTables)
        {
            text.Append('\u001c').Append(renamed.From).Append('\u001e').Append(renamed.To).Append('\u001e')
                .Append(string.Join(",", renamed.Columns)).Append('\u001f');
        }

        // Raw string literals take the source file's line endings, so a CRLF
        // checkout and an LF one would otherwise stamp the same setup differently.
        var normalized = text.Replace("\r\n", "\n").ToString();

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
