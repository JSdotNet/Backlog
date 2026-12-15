using System.Globalization;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sessions.Abstractions;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Sessions.Adapters.Sqlite;

/// <summary>
/// The Sessions context's <see cref="IProjectManagerDigest"/> (local ADR 0080 §2–§3): one
/// <c>project_manager_digest</c> row per answer or delegated gate decision a project manager
/// gave, keyed by its repository and UTC day, in the same <c>backlog.db</c> the session requests
/// live in. This machine's; nothing replicates it.
/// <para>
/// The table is this context's, created by idempotent <c>IF NOT EXISTS</c> DDL on any open the
/// file is not yet stamped for (local ADR 0003). A row is written once and never changed.
/// </para>
/// </summary>
public sealed class SqliteProjectManagerDigest : IProjectManagerDigest
{
    private readonly string _databasePath;

    /// <summary>A digest over the database in the given workspace folder.</summary>
    /// <param name="rootDir">The workspace folder holding <c>backlog.db</c>.</param>
    public SqliteProjectManagerDigest(string rootDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);

        _databasePath = SqliteDatabaseFile.PathFor(rootDir);
    }

    /// <summary>The database file this digest reads and writes.</summary>
    public string DatabasePath => _databasePath;

    public async Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Repository);

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT OR IGNORE INTO project_manager_digest (id, repository, day, kind, at, subject, decision, note)
            VALUES ($id, $repository, $day, $kind, $at, $subject, $decision, $note);
            """;
        command.Parameters.AddWithValue("$id", entry.Id.ToString("D"));
        command.Parameters.AddWithValue("$repository", entry.Repository.Trim());
        command.Parameters.AddWithValue("$day", Day(ProjectManagers.DayOf(entry.At)));
        command.Parameters.AddWithValue("$kind", Kind(entry.Kind));
        command.Parameters.AddWithValue("$at", entry.At.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$subject", entry.Subject);
        command.Parameters.AddWithValue("$decision", entry.Decision);
        command.Parameters.AddWithValue("$note", (object?)entry.Note ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateOnly day, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        var narrowed = !string.IsNullOrWhiteSpace(repository);

        command.CommandText = narrowed
            ? "SELECT id, repository, kind, at, subject, decision, note FROM project_manager_digest WHERE day = $day AND repository = $repository ORDER BY at, id;"
            : "SELECT id, repository, kind, at, subject, decision, note FROM project_manager_digest WHERE day = $day ORDER BY at, id;";
        command.Parameters.AddWithValue("$day", Day(day));
        if (narrowed) command.Parameters.AddWithValue("$repository", repository!.Trim());

        var entries = new List<ProjectManagerDigestEntry>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(new ProjectManagerDigestEntry(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2) == "gate-decision" ? ProjectManagerDigestKind.GateDecision : ProjectManagerDigestKind.Answer,
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6)));
        }

        return entries;
    }

    private static string Kind(ProjectManagerDigestKind kind) =>
        kind == ProjectManagerDigestKind.GateDecision ? "gate-decision" : "answer";

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteSchema.OpenAsync(_databasePath, Schema, cancellationToken);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "project_manager_digest",
        ddl: """
            CREATE TABLE IF NOT EXISTS project_manager_digest (
                id         TEXT PRIMARY KEY NOT NULL,
                repository TEXT NOT NULL COLLATE NOCASE,
                day        TEXT NOT NULL,
                kind       TEXT NOT NULL,
                at         TEXT NOT NULL,
                subject    TEXT NOT NULL,
                decision   TEXT NOT NULL,
                note       TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS project_manager_digest_by_day ON project_manager_digest (day, repository);
            """);
}

/// <summary>
/// A <see cref="SqliteProjectManagerDigest"/> that follows a workspace root somebody can move
/// while the app is open — the arrangement <see cref="RootedSqliteSessionRequestStore"/> uses.
/// </summary>
public sealed class RootedSqliteProjectManagerDigest(Func<string> currentRootDirectory) : IProjectManagerDigest
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _gate = new();
    private string? _rootDirectory;
    private SqliteProjectManagerDigest? _digest;

    private SqliteProjectManagerDigest Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_gate)
            {
                if (_digest is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _digest = new SqliteProjectManagerDigest(root);
                }

                return _digest;
            }
        }
    }

    public Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default) =>
        Current.AppendAsync(entry, cancellationToken);

    public Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateOnly day, CancellationToken cancellationToken = default) =>
        Current.ListAsync(repository, day, cancellationToken);
}
