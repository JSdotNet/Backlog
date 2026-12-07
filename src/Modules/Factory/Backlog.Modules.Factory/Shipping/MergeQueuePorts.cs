namespace Backlog.Modules.Factory.Shipping;

/// <summary>
/// One merge the queue made (local ADR 0081 §7), and what followed it: the two hours it watched
/// the target branch, the revert a red target or the person's Revert asked for, and the
/// spot-check question when this merge fell in the person's share.
/// </summary>
public sealed class QueuedMerge
{
    /// <summary>The run whose pull request merged.</summary>
    public required string RunId { get; init; }

    /// <summary>The repository, as <c>owner/name</c>.</summary>
    public required string Repository { get; init; }

    /// <summary>The run's entry, for the notices.</summary>
    public Guid? EntryId { get; init; }

    /// <summary>The pull request merged.</summary>
    public required int PullRequest { get; init; }

    /// <summary>Its address.</summary>
    public string? Url { get; init; }

    /// <summary>The branch it merged into, whose checks are watched.</summary>
    public required string Target { get; init; }

    /// <summary>The head commit merged.</summary>
    public string? Head { get; init; }

    /// <summary>When it merged: the day it counts against, and the start of the watch.</summary>
    public required DateTimeOffset MergedAt { get; init; }

    /// <summary>When the watch of the target branch ends.</summary>
    public required DateTimeOffset WatchUntil { get; init; }

    /// <summary>When the target's checks first read green after the merge, or null: until then
    /// the queue merges nothing else into that branch.</summary>
    public DateTimeOffset? TargetGreenAt { get; set; }

    /// <summary>When the target's checks read red within the watch, or null.</summary>
    public DateTimeOffset? TargetRedAt { get; set; }

    /// <summary>Whether the watch of the target is over: two hours passed, or it turned red.</summary>
    public bool WatchEnded { get; set; }

    /// <summary>Why a revert was asked for — the target turned red, or the person said Revert —
    /// or null while none was.</summary>
    public string? RevertReason { get; set; }

    /// <summary>The pull request reverting this merge, once opened.</summary>
    public int? RevertPullRequest { get; set; }

    /// <summary>Why the revert could not be opened or merged, or null.</summary>
    public string? RevertRefused { get; set; }

    /// <summary><c>merged</c> or <c>closed</c> once the revert ended, or null.</summary>
    public string? RevertEnded { get; set; }

    /// <summary>Whether this merge fell in the spot-check share.</summary>
    public bool SpotCheck { get; init; }

    /// <summary>Where the spot-check question lives, or null.</summary>
    public string? SpotCheckHandle { get; set; }

    /// <summary><c>looks-right</c> or <c>revert</c> once the person answered, or null.</summary>
    public string? SpotCheckAnswer { get; set; }

    /// <summary>Whether anything is still to do: the target watched, a revert asked for and not
    /// ended, or a spot-check unanswered.</summary>
    public bool IsOpen =>
        !WatchEnded
        || (RevertReason is not null && RevertEnded is null && RevertRefused is null)
        || (SpotCheckHandle is not null && SpotCheckAnswer is null);
}

/// <summary>
/// A repository the merge queue paused (local ADR 0081 §7): a merge turned its target branch red.
/// While paused, the queue merges nothing there and the sequencer starts no run; it lifts once the
/// target branch reads green again. Pausing changes no level.
/// </summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="Target">The branch that turned red.</param>
/// <param name="PullRequest">The merge that turned it red.</param>
/// <param name="Reason">What the person reads.</param>
/// <param name="PausedAt">When it paused.</param>
public sealed record RepositoryPause(string Repository, string Target, int PullRequest, string Reason, DateTimeOffset PausedAt);

/// <summary>Whether a repository is paused, for the sequencer's <c>start_run</c>.</summary>
public interface IRepositoryPauses
{
    /// <summary>The pause on <paramref name="repository"/>, by <c>owner/name</c>, or null.</summary>
    RepositoryPause? Find(string repository);
}

/// <summary>Where the merge queue keeps its merges and pauses.</summary>
public interface IMergeQueueStore : IRepositoryPauses
{
    /// <summary>Every merge kept.</summary>
    IReadOnlyList<QueuedMerge> List();

    /// <summary>Writes the merge whole.</summary>
    void Save(QueuedMerge merge);

    /// <summary>Every pause in force.</summary>
    IReadOnlyList<RepositoryPause> Pauses();

    /// <summary>Pauses the repository, replacing any pause it had.</summary>
    void Pause(RepositoryPause pause);

    /// <summary>Lifts the repository's pause.</summary>
    void Resume(string repository);
}

/// <summary>What the merge queue does on GitHub, through Repositories' contract (local ADR 0042):
/// merge with the repository's own merge method, read a branch's checks, open a revert.</summary>
public interface IMergeQueueActs
{
    /// <summary>Merges the pull request now, with the merge method the repository allows — only
    /// while its head is still <paramref name="head"/>, read fresh just before, so a push nobody
    /// cleared is never merged. Answers null once merged, or why not.</summary>
    Task<string?> MergeAsync(string repository, int pullRequest, string head, CancellationToken cancellationToken = default);

    /// <summary>The checks on <paramref name="branch"/>'s newest commit.</summary>
    Task<TargetChecks> ReadTargetAsync(string repository, string branch, CancellationToken cancellationToken = default);

    /// <summary>Opens a pull request reverting <paramref name="pullRequest"/>: its number, or why
    /// not.</summary>
    Task<(int? Number, string? Refusal)> OpenRevertAsync(string repository, int pullRequest, CancellationToken cancellationToken = default);
}

/// <summary>What a target branch's checks say: unknown and pending turn nothing red.</summary>
public enum TargetChecks
{
    /// <summary>Not read, or no checks at all.</summary>
    Unknown = 0,

    /// <summary>Still running.</summary>
    Pending = 1,

    /// <summary>Every check passed.</summary>
    Green = 2,

    /// <summary>A check failed.</summary>
    Red = 3,
}

/// <summary>One merge, as a notice names it.</summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="PullRequest">The pull request merged.</param>
/// <param name="Url">Its address, or null.</param>
/// <param name="Target">The branch it merged into.</param>
/// <param name="RunId">The run behind it.</param>
public sealed record MergeNotice(string Repository, int PullRequest, string? Url, string Target, string RunId);

/// <summary>The person's answer to a spot-check.</summary>
public enum SpotCheckAnswer
{
    /// <summary>The merge stands.</summary>
    LooksRight,

    /// <summary>Revert the merge.</summary>
    Revert,
}

/// <summary>How the merge queue reaches the person (local ADR 0081 §7): a spot-check question
/// with Looks right and Revert, and an alert when a red target reverts a merge and pauses the
/// repository, or when the pause lifts.</summary>
public interface IMergeQueueNotices
{
    /// <summary>Asks the person to look at a merge, and answers where the question lives, or null
    /// when it could not be asked.</summary>
    Task<string?> SpotCheckAsync(MergeNotice merge, CancellationToken cancellationToken = default);

    /// <summary>The answer to the spot-check at <paramref name="handle"/>, or null while it has
    /// none.</summary>
    Task<SpotCheckAnswer?> ReadSpotCheckAsync(string handle, CancellationToken cancellationToken = default);

    /// <summary>Closes a spot-check the person no longer needs to answer.</summary>
    Task CloseSpotCheckAsync(string handle, string reason, CancellationToken cancellationToken = default);

    /// <summary>Tells the person a merge turned its target red, what was reverted, and that the
    /// repository is paused.</summary>
    Task PausedAsync(MergeNotice merge, string reason, CancellationToken cancellationToken = default);

    /// <summary>Tells the person the target is green again and the repository resumed.</summary>
    Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default);
}

/// <summary>No notices: a host without notifications. A spot-check is never asked.</summary>
public sealed class NoMergeQueueNotices : IMergeQueueNotices
{
    /// <inheritdoc />
    public Task<string?> SpotCheckAsync(MergeNotice merge, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public Task<SpotCheckAnswer?> ReadSpotCheckAsync(string handle, CancellationToken cancellationToken = default) => Task.FromResult<SpotCheckAnswer?>(null);

    /// <inheritdoc />
    public Task CloseSpotCheckAsync(string handle, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task PausedAsync(MergeNotice merge, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
