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

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Sessions.Contracts;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Sessions.Storage;

/// <summary>
/// The Sessions context's <see cref="IProjectManagerDigest"/> (local ADR 0094 §16 and §17): one
/// <c>project_manager_digest</c> row per thing a project manager's tick did, keyed by its
/// repository and when, in <c>backlog.db</c>. This machine's; nothing replicates it.
/// <para>
/// Created and widened by additive DDL (local ADR 0086 §4). A row is written once and never
/// changed; it is read by instant, and <c>day</c> keeps the local day it was written on.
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
            INSERT OR IGNORE INTO project_manager_digest (id, repository, day, kind, at, subject, decision, note, pull_request, head, merge_order)
            VALUES ($id, $repository, $day, $kind, $at, $subject, $decision, $note, $pullRequest, $head, $mergeOrder);
            """;
        command.Parameters.AddWithValue("$id", entry.Id.ToString("D"));
        command.Parameters.AddWithValue("$repository", entry.Repository.Trim());
        command.Parameters.AddWithValue("$day", Day(ProjectManagers.DayOf(entry.At)));
        command.Parameters.AddWithValue("$kind", ProjectManagers.WireName(entry.Kind));
        command.Parameters.AddWithValue("$at", Instant(entry.At));
        command.Parameters.AddWithValue("$subject", entry.Subject);
        command.Parameters.AddWithValue("$decision", entry.Decision);
        command.Parameters.AddWithValue("$note", (object?)entry.Note ?? DBNull.Value);
        command.Parameters.AddWithValue("$pullRequest", (object?)entry.PullRequest ?? DBNull.Value);
        command.Parameters.AddWithValue("$head", (object?)entry.Head ?? DBNull.Value);
        command.Parameters.AddWithValue(
            "$mergeOrder",
            entry.MergeOrder is { } order ? string.Join(",", order.Select(number => number.ToString(CultureInfo.InvariantCulture))) : DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(
        string? repository,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        var narrowed = !string.IsNullOrWhiteSpace(repository);

        // Every at is written as a UTC round-trip instant of one width, so the text orders as the time does.
        // The repository is matched without regard to case, as the grant names it (McpRepositoryReach), whatever
        // spelling a row was written in; the collation is stated here so it never rests on the column's alone.
        command.CommandText =
            "SELECT id, repository, kind, at, subject, decision, note, pull_request, head, merge_order FROM project_manager_digest "
            + "WHERE at >= $from AND at < $until"
            + (narrowed ? " AND repository = $repository COLLATE NOCASE" : string.Empty)
            + " ORDER BY at, id;";
        command.Parameters.AddWithValue("$from", Instant(from));
        command.Parameters.AddWithValue("$until", Instant(until));
        if (narrowed) command.Parameters.AddWithValue("$repository", repository!.Trim());

        var entries = new List<ProjectManagerDigestEntry>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // A kind a later build wrote and this one does not know is left out, never misread.
            if (ProjectManagers.KindOf(reader.GetString(2)) is not { } kind) continue;

            entries.Add(new ProjectManagerDigestEntry(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                kind,
                DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : Order(reader.GetString(9))));
        }

        return entries;
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Instant(DateTimeOffset at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static List<int> Order(string text) =>
        [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : (int?)null)
            .OfType<int>()];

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
            """,
        columns:
        [
            new SqliteColumn("project_manager_digest", "pull_request", "INTEGER NULL"),
            new SqliteColumn("project_manager_digest", "head", "TEXT NULL"),
            new SqliteColumn("project_manager_digest", "merge_order", "TEXT NULL"),
        ],
        afterColumns:
        [
            "CREATE INDEX IF NOT EXISTS project_manager_digest_by_at ON project_manager_digest (at, repository);",
        ]);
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

    public Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(
        string? repository,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken = default) =>
        Current.ListAsync(repository, from, until, cancellationToken);
}
