using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Repositories.Services;

/// <summary>
/// <see cref="IPullRequests"/> over the module's use cases and its one cache (local ADR
/// 0102 §10). One instance per process, so every reader the host composes shares the cache:
/// the pane, the session card, a task's row and side panel, and Goals. It builds each use case's
/// handler over that cache itself, so they are not registered on their own and run outside the
/// handler pipeline (local ADR 0085 §12, §13).
/// </summary>
internal sealed partial class PullRequests : IPullRequests
{
    private readonly ILogger _logger;
    private readonly IRegisteredRepositories _registry;
    private readonly ListOpenPullRequests.Handler _listOpen;
    private readonly ListMergedPullRequests.Handler _listMerged;
    private readonly ReadPullRequests.Handler _read;
    private readonly PullRequestCache _cache;
    private readonly Merge.Handler _merge;
    private readonly SetAutoMerge.Handler _autoMerge;
    private readonly UpdateBranch.Handler _updateBranch;
    private readonly MarkReady.Handler _markReady;
    private readonly RerunFailed.Handler _rerunFailed;

    public PullRequests(
        IPullRequestSource source,
        IRegisteredRepositories registry,
        ISettledPullRequestStore settled,
        TimeProvider clock,
        ILogger<PullRequests>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(settled);
        ArgumentNullException.ThrowIfNull(clock);

        _logger = logger ?? (ILogger)NullLogger.Instance;
        _registry = registry;
        _cache = new PullRequestCache(source, registry, settled, clock, logger);
        _listOpen = new ListOpenPullRequests.Handler(_cache, registry);
        _listMerged = new ListMergedPullRequests.Handler(_cache, registry);
        _read = new ReadPullRequests.Handler(_cache);

        var acts = new PullRequestActs(_cache, registry, Raise);
        _merge = new Merge.Handler(acts, source);
        _autoMerge = new SetAutoMerge.Handler(acts, source);
        _updateBranch = new UpdateBranch.Handler(acts, source);
        _markReady = new MarkReady.Handler(acts, source);
        _rerunFailed = new RerunFailed.Handler(acts, source);
    }

    public bool IsConfigured => _registry.IsConfigured;

    public event Action<PullRequestsChanged>? Changed;

    public Task<PullRequestListing> ListOpenAsync(
        IReadOnlyCollection<string>? repositories = null,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _listOpen.Handle(new ListOpenPullRequests.Query(repositories, MaxAge(options)), cancellationToken);

    public Task<MergedPullRequestListing> ListMergedAsync(
        IReadOnlyCollection<string>? repositories = null,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _listMerged.Handle(new ListMergedPullRequests.Query(repositories, MaxAge(options)), cancellationToken);

    public Task<PullRequestListing> ReadAsync(
        IReadOnlyCollection<PullRequestReference> pullRequests,
        PullRequestReadOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _read.Handle(new ReadPullRequests.Query(pullRequests, MaxAge(options)), cancellationToken);

    public PullRequestListing Kept(IReadOnlyCollection<PullRequestReference> pullRequests) => _cache.Kept(pullRequests);

    public Task<Result> MergeAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default) =>
        _merge.Handle(new Merge.Command(pullRequest), cancellationToken);

    public Task<Result> SetAutoMergeAsync(PullRequestReference pullRequest, bool enable, CancellationToken cancellationToken = default) =>
        _autoMerge.Handle(new SetAutoMerge.Command(pullRequest, enable), cancellationToken);

    public Task<Result> UpdateBranchAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default) =>
        _updateBranch.Handle(new UpdateBranch.Command(pullRequest), cancellationToken);

    public Task<Result> MarkReadyForReviewAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default) =>
        _markReady.Handle(new MarkReady.Command(pullRequest), cancellationToken);

    public Task<Result> RerunFailedAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default) =>
        _rerunFailed.Handle(new RerunFailed.Command(pullRequest), cancellationToken);

    private static TimeSpan MaxAge(PullRequestReadOptions? options) => (options ?? PullRequestReadOptions.Default).MaxAge;

    /// <summary>Tells each reader in turn, each on its own: a reader that cannot redraw
    /// neither turns an act GitHub took into a failure for the caller nor keeps the
    /// readers after it from hearing.</summary>
    private void Raise(PullRequestsChanged changed)
    {
        if (Changed is not { } handlers) return;

        foreach (var handler in handlers.GetInvocationList().Cast<Action<PullRequestsChanged>>())
        {
            try
            {
                handler(changed);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogReaderFailed(_logger, exception, string.Join(", ", changed.PullRequests.Select(pull => pull.Key)));
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pull requests: a reader failed on the change to {PullRequests}")]
    private static partial void LogReaderFailed(ILogger logger, Exception exception, string pullRequests);
}
