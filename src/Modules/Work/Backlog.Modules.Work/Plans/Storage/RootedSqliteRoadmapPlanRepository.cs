using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Plans.Domain;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;

namespace Backlog.Modules.Work.Plans.Storage;

/// <summary>
/// A <see cref="IRoadmapPlanRepository"/> that follows a workspace root somebody can move while
/// the app runs, as <see cref="RootedSqliteTaskRepository"/> does.
/// </summary>
/// <remarks>
/// The container cannot re-resolve a singleton on a settings change, so the root is read per call
/// and the underlying repository is rebuilt only when it changes.
/// </remarks>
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

    // The replicated document (local ADR 0088 §4): the plan row of whichever folder the
    // app points at now, the same one LoadAsync and SaveAsync reach.

    public RoadmapReplicaDocument Document => RoadmapReplicaDocument.Plan;

    public Task<RoadmapReplicaCopyDto?> ReadAsync(CancellationToken cancellationToken = default) =>
        Current.ReadAsync(cancellationToken);

    public Task<bool> TryWriteAsync(RoadmapReplicaCopyDto copy, CancellationToken cancellationToken = default) =>
        Current.TryWriteAsync(copy, cancellationToken);
}
