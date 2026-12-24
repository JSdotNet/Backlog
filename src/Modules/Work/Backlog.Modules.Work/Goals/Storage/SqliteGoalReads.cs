using System.Globalization;
using System.Text.Json;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.Goals.Storage;

/// <summary>
/// <see cref="IGoalReads"/> over the <c>work_goal</c> table of <c>backlog.db</c>: each read selects
/// the document and the column its order needs and projects them into <see cref="GoalDto"/>, and
/// never builds a <see cref="Domain.Goal"/>. It follows a workspace root somebody can move while the
/// app runs, as <see cref="RootedSqliteGoalRepository"/> does, by reading the root on each call.
/// </summary>
/// <remarks>
/// It writes no goal, begins no transaction of its own and tracks nothing. It opens the file the way
/// <see cref="SqliteGoalRepository"/>'s reads open it, so a command that reads after its own write,
/// inside its unit of work, reads that write. Where the aggregate works a value out as it loads a
/// row, <see cref="GoalDocument.ToView"/> writes the same working out, and
/// <c>SqliteGoalReadsTests</c> compares the two on the same rows.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public sealed class SqliteGoalReads(Func<string> currentRootDirectory) : IGoalReads
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    /// <summary>The database the reads are pointed at right now.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(_currentRootDirectory());

    public async Task<IReadOnlyList<GoalDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document, created_at FROM work_goal;";

        var all = new List<(GoalDto Goal, long? Rank, DateTimeOffset? SetAt)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Read(reader.GetString(0)) is not { } read) continue;

            // A document that does not say when the goal was set is placed by its row's first
            // save, as the repository places it.
            all.Add((read.Goal, read.Document.Rank, read.Document.CreatedAt ?? Moment(reader.GetString(1))));
        }

        return [.. GoalOrder.Sort(all, row => row.Rank, row => row.SetAt, row => row.Goal.Id).Select(row => row.Goal)];
    }

    public async Task<GoalDto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM work_goal WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D", CultureInfo.InvariantCulture));

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string document
            ? Read(document)?.Goal
            : null;
    }

    /// <summary>The goal a row holds, with its document for the order, or null for a tombstone and
    /// for a document this build cannot read — the rows the repository skips.</summary>
    private static (GoalDto Goal, GoalDocument Document)? Read(string document)
    {
        if (string.IsNullOrWhiteSpace(document)) return null;

        try
        {
            var parsed = JsonSerializer.Deserialize<GoalDocument>(document, GoalDocument.JsonOptions);
            return parsed is { IsTombstone: false } ? (parsed.ToView(), parsed) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateTimeOffset? Moment(string stored) =>
        DateTimeOffset.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) ? moment : null;

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(DatabasePath, SqliteGoalRepository.Schema, SqliteGoalRepository.JournalSchema, cancellationToken);
}
