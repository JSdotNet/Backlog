using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Domain;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Events.Storage;

/// <summary>
/// <see cref="SqliteKnowledgeEventRepository"/> following the storage folder, as every store in
/// <c>backlog.db</c> does: the root is asked per call, because somebody can move their backlog
/// while the app is open and the database follows the folder.
/// </summary>
public sealed class RootedSqliteKnowledgeEventRepository(Func<string> currentRootDirectory, TimeProvider? clock = null)
    : IKnowledgeEventRepository, IKnowledgeEventReplicaStore, IKnowledgeEventReads
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Lock _lock = new();
    private string? _rootDirectory;
    private SqliteKnowledgeEventRepository? _repository;

    public string DatabasePath => Current.DatabasePath;

    private SqliteKnowledgeEventRepository Current
    {
        get
        {
            var root = _currentRootDirectory();

            lock (_lock)
            {
                if (_repository is null || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
                {
                    _rootDirectory = root;
                    _repository = new SqliteKnowledgeEventRepository(root, clock);
                }

                return _repository;
            }
        }
    }

    public Task<KnowledgeEvent?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.GetAsync(id, cancellationToken);

    public Task<bool> IsRemovedAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.IsRemovedAsync(id, cancellationToken);

    public Task<IReadOnlyList<KnowledgeEvent>> ListAsync(CancellationToken cancellationToken = default) =>
        Current.ListAsync(cancellationToken);

    public Task<IReadOnlyList<DecidedEventDto>> ListDecidedAsync(CancellationToken cancellationToken = default) =>
        Current.ListDecidedAsync(cancellationToken);

    public Task<IReadOnlyList<ListedKnowledgeEvent>> ListListedAsync(CancellationToken cancellationToken = default) =>
        Current.ListListedAsync(cancellationToken);

    public Task SaveAsync(KnowledgeEvent knowledgeEvent, CancellationToken cancellationToken = default) =>
        Current.SaveAsync(knowledgeEvent, cancellationToken);

    public Task<IReadOnlyList<StoredKnowledgeEvent>> ListChangedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Current.ListChangedSinceAsync(since, cancellationToken);

    public Task<bool> SaveReplicatedAsync(KnowledgeEvent knowledgeEvent, DateTimeOffset updatedAt, CancellationToken cancellationToken = default) =>
        Current.SaveReplicatedAsync(knowledgeEvent, updatedAt, cancellationToken);
}
