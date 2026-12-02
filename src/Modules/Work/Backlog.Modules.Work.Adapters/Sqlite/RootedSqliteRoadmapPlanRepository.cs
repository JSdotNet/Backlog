using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.DomainModels;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Work.Adapters.Sqlite;

/// <summary>
/// A <see cref="IRoadmapPlanRepository"/> that follows a folder somebody can move.
/// <para>
/// The desktop lets you point the app at a different workspace root while it is
/// running. Handlers should not have to know that, and the container cannot
/// re-resolve a singleton on a settings change, so the current root is read per call
/// and the underlying repository is rebuilt only when it actually changes — the same
/// arrangement as <see cref="RootedSqliteTaskRepository"/>, which now follows the
/// same root to the same file.
/// </para>
/// </summary>
public sealed class RootedSqliteRoadmapPlanRepository(Func<string> currentRootDirectory, TimeProvider? clock = null)
    : IRoadmapPlanRepository, IRoadmapReplicaStore
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private string? _rootDirectory;
    private SqliteRoadmapPlanRepository? _repository;

    /// <summary>The database the repository is pointed at right now.</summary>
    public string DatabasePath => Current.DatabasePath;

    private SqliteRoadmapPlanRepository Current
    {
        get
        {
            var root = _currentRootDirectory();

            if (_repository is null
                || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
            {
                _rootDirectory = root;
                _repository = new SqliteRoadmapPlanRepository(root, clock);
            }

            return _repository;
        }
    }

    public Task<RoadmapPlan> LoadAsync(CancellationToken cancellationToken = default) =>
        Current.LoadAsync(cancellationToken);

    public Task SaveAsync(RoadmapPlan plan, CancellationToken cancellationToken = default) =>
        Current.SaveAsync(plan, cancellationToken);

    public Task SaveKeepingStampAsync(RoadmapPlan plan, CancellationToken cancellationToken = default) =>
        Current.SaveKeepingStampAsync(plan, cancellationToken);

    // The replicated document (local ADR 0018): the plan row of whichever folder the
    // app points at now, the same one LoadAsync and SaveAsync reach.

    public RoadmapReplicaDocument Document => RoadmapReplicaDocument.Plan;

    public Task<RoadmapReplicaCopyDto?> ReadAsync(CancellationToken cancellationToken = default) =>
        Current.ReadAsync(cancellationToken);

    public Task<bool> TryWriteAsync(RoadmapReplicaCopyDto copy, CancellationToken cancellationToken = default) =>
        Current.TryWriteAsync(copy, cancellationToken);
}
