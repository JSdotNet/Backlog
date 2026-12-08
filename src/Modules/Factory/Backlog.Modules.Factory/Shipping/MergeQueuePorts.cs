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

/// <summary>Why a repository is paused (local ADR 0081 §7).</summary>
public enum PauseCause
{
    /// <summary>A merge turned its target branch red. The merge queue lifts it once the target
    /// reads green again. The default, so a pause kept before causes were recorded reads as
    /// one.</summary>
    TargetRed = 0,

    /// <summary>The repository's runs reported <c>blocked</c> as many times in a row as its
    /// <see cref="Abstractions.AutonomyLimits.PauseAfterFailures"/>. Only the person lifts it,
    /// with Resume on the Factory map.</summary>
    FailuresInARow = 1,
}

/// <summary>
/// A repository the Factory paused (local ADR 0081 §7): a merge turned its target branch red, or
/// its runs failed as many times in a row as its limit. While paused, the queue merges nothing
/// there and the sequencer starts no run. A red target's pause lifts once the target branch reads
/// green again; a failures pause lifts only when the person resumes it. Pausing changes no level.
/// </summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="Target">The branch that turned red; for a failures pause, the last failed run's
/// target, or empty.</param>
/// <param name="PullRequest">The merge that turned it red; 0 for a failures pause.</param>
/// <param name="Reason">What the person reads.</param>
/// <param name="PausedAt">When it paused.</param>
/// <param name="Cause">Why it paused, which says how it lifts.</param>
public sealed record RepositoryPause(
    string Repository,
    string Target,
    int PullRequest,
    string Reason,
    DateTimeOffset PausedAt,
    PauseCause Cause = PauseCause.TargetRed)
{
    /// <summary>A red target's pause that arrived while this failures pause was in force, kept
    /// beneath it: the person's Resume lifts the failures pause and leaves this one, which lifts
    /// once its target reads green. Null for none, and always null on a red target's pause.</summary>
    public RepositoryPause? Beneath { get; init; }

    /// <summary>
    /// The pause in force once <paramref name="arriving"/> lands on <paramref name="existing"/>.
    /// A failures pause is the person's to lift, so nothing the queue does replaces it: a red
    /// target's pause arriving under one is kept beneath it, and a failures pause arriving on a
    /// red target's takes that one beneath it. Two pauses of one cause: the later wins, keeping
    /// what was beneath.
    /// </summary>
    public static RepositoryPause Over(RepositoryPause? existing, RepositoryPause arriving)
    {
        ArgumentNullException.ThrowIfNull(arriving);

        if (existing is null) return arriving with { Beneath = null };

        return (existing.Cause, arriving.Cause) switch
        {
            (PauseCause.FailuresInARow, PauseCause.TargetRed) => existing with { Beneath = arriving with { Beneath = null } },
            (PauseCause.TargetRed, PauseCause.FailuresInARow) => arriving with { Beneath = existing with { Beneath = null } },
            (PauseCause.FailuresInARow, PauseCause.FailuresInARow) => arriving with { Beneath = existing.Beneath },
            _ => arriving with { Beneath = null },
        };
    }
}

/// <summary>The repositories the Factory paused, for the sequencer's <c>start_run</c>, the merge
/// queue and the person's Resume.</summary>
public interface IRepositoryPauses
{
    /// <summary>The pause on <paramref name="repository"/>, by <c>owner/name</c>, or null.</summary>
    RepositoryPause? Find(string repository);

    /// <summary>Every pause in force.</summary>
    IReadOnlyList<RepositoryPause> Pauses();

    /// <summary>Pauses the repository, as <see cref="RepositoryPause.Over"/> lands the pause on
    /// any it had — so a red target's pause never replaces a failures pause.</summary>
    void Pause(RepositoryPause pause);

    /// <summary>
    /// Lifts the repository's pause only when its cause is <paramref name="cause"/>, in one step
    /// with that check. Lifting a failures pause — the person's Resume — records
    /// <paramref name="at"/> as the last resume the failures in a row count from; a red target
    /// lifting on its own records none. A pause kept beneath the one lifted stays in force.
    /// Answers the pause lifted, or null when the repository was not paused for that cause and
    /// nothing changed.
    /// </summary>
    RepositoryPause? Resume(string repository, PauseCause cause, DateTimeOffset at);

    /// <summary>When the person last resumed the repository from a failures pause, or null when
    /// they never did: the failures in a row count only runs that ended after it.</summary>
    DateTimeOffset? LastResumedAt(string repository);
}

/// <summary>Where the merge queue keeps its merges, beside the pauses.</summary>
public interface IMergeQueueStore : IRepositoryPauses
{
    /// <summary>Every merge kept.</summary>
    IReadOnlyList<QueuedMerge> List();

    /// <summary>Writes the merge whole.</summary>
    void Save(QueuedMerge merge);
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
    /// repository is paused — <paramref name="held"/> being the cause of the pause now in force,
    /// a failures pause when the red target's went beneath one.</summary>
    Task PausedAsync(MergeNotice merge, string reason, PauseCause held, CancellationToken cancellationToken = default);

    /// <summary>Tells the person the repository paused because its runs failed as many times in a
    /// row as its limit, and that it stays paused until they resume it.</summary>
    Task FailuresPausedAsync(RepositoryPause pause, CancellationToken cancellationToken = default);

    /// <summary>Tells the person the repository resumed: its target is green again, or they
    /// resumed it.</summary>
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
    public Task PausedAsync(MergeNotice merge, string reason, PauseCause held, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task FailuresPausedAsync(RepositoryPause pause, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
