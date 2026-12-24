using System.Globalization;
using System.Text.Json;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.Goals.Storage;

/// <summary>
/// <see cref="IImpedimentReads"/> over the <c>work_impediment</c> table of <c>backlog.db</c>: each
/// read selects the document and projects it into <see cref="ImpedimentDto"/>, and never builds an
/// <see cref="Domain.Impediment"/>. It reads the root on each call, as <see cref="SqliteGoalReads"/>
/// does.
/// </summary>
/// <remarks>
/// It writes nothing, begins no transaction of its own and tracks nothing, and opens the file the
/// way <see cref="SqliteImpedimentRepository"/>'s reads open it. Where the aggregate works a value
/// out as it loads a row, <see cref="ImpedimentDocument.ToView"/> writes the same working out, and
/// <c>SqliteImpedimentReadsTests</c> compares the two on the same rows.
/// Decision: local ADR 0085 §6; app-defaults ADR 0005 (read side).
/// </remarks>
public sealed class SqliteImpedimentReads(Func<string> currentRootDirectory) : IImpedimentReads
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    /// <summary>The database the reads are pointed at right now.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(_currentRootDirectory());

    public async Task<IReadOnlyList<ImpedimentDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM work_impediment ORDER BY created_at, id;";

        var all = new List<ImpedimentDto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Read(reader.GetString(0)) is { } impediment) all.Add(impediment);
        }

        return all;
    }

    public async Task<ImpedimentDto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT document FROM work_impediment WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D", CultureInfo.InvariantCulture));

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string document
            ? Read(document)
            : null;
    }

    /// <summary>The impediment a row holds, or null for a document this build cannot read — the
    /// rows the repository skips.</summary>
    private static ImpedimentDto? Read(string document)
    {
        if (string.IsNullOrWhiteSpace(document)) return null;

        try
        {
            return JsonSerializer.Deserialize<ImpedimentDocument>(document, ImpedimentDocument.JsonOptions)?.ToView();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(DatabasePath, SqliteImpedimentRepository.Schema, SqliteImpedimentRepository.JournalSchema, cancellationToken);
}
