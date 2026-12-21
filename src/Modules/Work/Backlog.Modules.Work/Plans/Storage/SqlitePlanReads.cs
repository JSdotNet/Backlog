using System.Text.Json;

using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Work.Plans.Storage;

/// <summary>
/// <see cref="IPlanReads"/> over the <c>work_plan</c> row of <c>backlog.db</c>: it selects the stored
/// document and projects it into <see cref="RoadmapPlanDto"/> (<see cref="RoadmapPlanDocument.ToView"/>),
/// and never builds a <see cref="Domain.RoadmapPlan"/>. It follows a workspace root somebody can move
/// while the app runs, as <see cref="RootedSqliteRoadmapPlanRepository"/> does, by reading the root on
/// each call.
/// </summary>
/// <remarks>
/// It writes no row, begins no transaction of its own and tracks nothing. It opens the file the way
/// <see cref="SqliteRoadmapPlanRepository"/>'s reads open it, so a command that reads after its own
/// write, inside its unit of work, reads that write.
/// Decision: local ADR 0085 §6
/// </remarks>
public sealed class SqlitePlanReads : IPlanReads
{
    private readonly Func<string> _currentRootDirectory;

    /// <summary>Reads the plan under whichever root <paramref name="currentRootDirectory"/> answers on each call.</summary>
    public SqlitePlanReads(Func<string> currentRootDirectory) =>
        _currentRootDirectory = currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    /// <summary>Reads the plan in the database in <paramref name="rootDir"/>, or in the default per-user
    /// app-data folder when null, as <see cref="SqliteRoadmapPlanRepository"/> does.</summary>
    public SqlitePlanReads(string? rootDir = null)
        : this(() => rootDir ?? SqliteDatabaseFile.DefaultRoot)
    {
    }

    /// <summary>The database the reads are pointed at right now.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(_currentRootDirectory());

    public async Task<RoadmapPlanDto> ReadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document FROM work_plan WHERE id = $id;";
        command.Parameters.AddWithValue("$id", SqliteRoadmapPlanRepository.PlanRowId);

        var document = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (string.IsNullOrWhiteSpace(document)) return Empty();

        try
        {
            return JsonSerializer.Deserialize<RoadmapPlanDocument>(document, RoadmapPlanDocument.JsonOptions)?.ToView() ?? Empty();
        }
        catch (JsonException)
        {
            // As the repository's load: a stored document that will not parse reads as an empty
            // plan, and the row is left exactly as it is.
            return Empty();
        }
    }

    // The empty plan as the aggregate maps it: no band chosen, rather than none said.
    private static RoadmapPlanDto Empty() => new([], [], [], new Dictionary<string, int>(StringComparer.Ordinal));

    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteRoadmapPlanRepository.OpenAsync(DatabasePath, cancellationToken);
}
