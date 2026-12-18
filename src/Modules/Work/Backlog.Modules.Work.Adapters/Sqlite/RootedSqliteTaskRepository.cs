using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;

namespace Backlog.Modules.Work.Adapters.Sqlite;

/// <summary>
/// An <see cref="ITaskRepository"/> that follows a workspace root somebody can move while the app
/// runs. Every head registers it, so every write on the machine, the sync merge's included, passes
/// through <see cref="SaveAsync"/>: it raises <see cref="ITaskChangeSignal"/> after the write, and
/// closes every notification about a task whose write steps it into Done or Archived, or deletes
/// it, with <see cref="TaskNotificationSubjects.EndedReason"/>; that close never fails the write.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/domain.md#subject
/// The container cannot re-resolve a singleton on a settings change, so the root is read per call
/// and the underlying repository is rebuilt only when it changes.</remarks>
public sealed partial class RootedSqliteTaskRepository(
    Func<string> currentRootDirectory,
    ITaskChangeSignal? changes = null,
    Func<INotifications?>? notifications = null,
    ILogger? logger = null) : ITaskRepository
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly ITaskChangeSignal? _changes = changes;
    private readonly Func<INotifications?>? _notifications = notifications;
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    private string? _rootDirectory;
    private SqliteTaskRepository? _repository;

    /// <summary>The database the repository is pointed at right now.</summary>
    public string DatabasePath => Current.DatabasePath;

    private SqliteTaskRepository Current
    {
        get
        {
            var root = _currentRootDirectory();

            if (_repository is null
                || !string.Equals(_rootDirectory, root, StringComparison.OrdinalIgnoreCase))
            {
                _rootDirectory = root;
                _repository = new SqliteTaskRepository(root);
            }

            return _repository;
        }
    }

    public async Task SaveAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        var ending = await EndingAsync([task], cancellationToken).ConfigureAwait(false);

        await Current.SaveAsync(task, cancellationToken).ConfigureAwait(false);

        _changes?.Raise();

        await CloseAsync(ending, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>One write, so one signal: a listener reloading on it reloads once
    /// for a drag rather than once per row it moved.</summary>
    public async Task SaveManyAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (tasks.Count == 0) return;

        var ending = await EndingAsync(tasks, cancellationToken).ConfigureAwait(false);

        await Current.SaveManyAsync(tasks, cancellationToken).ConfigureAwait(false);

        _changes?.Raise();

        await CloseAsync(ending, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The tasks this write takes into their end: ended as written, and stored not ended.
    /// A task with no stored row is new to this device and nothing here can be about it.
    /// Only an ended task costs a read, and only on a host whose Notifications answers.
    /// A read that fails leaves the write to go ahead without the close; the next start's
    /// probe asks about the task instead.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> EndingAsync(IEnumerable<TaskItem> tasks, CancellationToken cancellationToken)
    {
        var ending = new List<Guid>();

        try
        {
            if (_notifications?.Invoke() is null) return ending;

            foreach (var task in tasks)
            {
                if (!HasEnded(task)) continue;

                var stored = await Current.GetIncludingDeletedAsync(task.Id, cancellationToken).ConfigureAwait(false);
                if (stored is not null && !HasEnded(stored)) ending.Add(task.Id);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ReadingEndingTasksFailed(_logger, exception);
            ending.Clear();
        }

        return ending;
    }

    /// <summary>After the write has landed, so nothing here — the store refusing, the caller
    /// cancelling — reaches the caller as a failed save.</summary>
    private async Task CloseAsync(IReadOnlyList<Guid> ending, CancellationToken cancellationToken)
    {
        foreach (var id in ending)
        {
            var subject = new NotificationSubject(TaskNotificationSubjects.Context, TaskNotificationSubjects.Task, TaskNotificationSubjects.Id(id));

            try
            {
                if (_notifications?.Invoke() is not { } notifications) return;

                var closed = await notifications.CloseForSubjectAsync(subject, TaskNotificationSubjects.EndedReason, cancellationToken).ConfigureAwait(false);
                if (closed is Failure { Error: var failed }) NotificationsNotClosed(_logger, id, failed.Message);
            }
            catch (Exception exception)
            {
                ClosingNotificationsFailed(_logger, exception, id);
            }
        }
    }

    private static bool HasEnded(TaskItem task) =>
        TaskNotificationSubjects.HasEnded(task.Status, task.DeletedAt is not null);

    public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.GetAsync(id, cancellationToken);

    public Task<TaskItem?> GetIncludingDeletedAsync(Guid id, CancellationToken cancellationToken = default) =>
        Current.GetIncludingDeletedAsync(id, cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListAsync(CancellationToken cancellationToken = default) =>
        Current.ListAsync(cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
        Current.CountAsync(cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListDeletedAsync(CancellationToken cancellationToken = default) =>
        Current.ListDeletedAsync(cancellationToken);

    public Task<IReadOnlyList<TaskItem>> ListChangedSinceAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default) =>
        Current.ListChangedSinceAsync(since, cancellationToken);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading which tasks this write ends failed; their notifications close at the next start.")]
    private static partial void ReadingEndingTasksFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Notifications about task {Id} were not closed: {Error}")]
    private static partial void NotificationsNotClosed(ILogger logger, Guid id, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closing the notifications about task {Id} failed; the next start's probe asks again.")]
    private static partial void ClosingNotificationsFailed(ILogger logger, Exception exception, Guid id);
}
