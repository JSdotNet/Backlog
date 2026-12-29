namespace Backlog.Modules.Factory.Sequencing;

/// <summary>Where the Factory keeps the runs it sequences, one record per run id. Its adapter is
/// a file per run in the Factory's own folder.</summary>
public interface ISequencerRunStore
{
    /// <summary>The run, or null when the Factory sequences no run of that id.</summary>
    SequencerRun? Find(string runId);

    /// <summary>Writes the run whole, replacing what was kept.</summary>
    void Save(SequencerRun run);

    /// <summary>Every run the Factory sequences — what the ship flow looks over.</summary>
    IReadOnlyList<SequencerRun> List();

    /// <summary>Every run the store keeps that is not done — what the parked-run watch reads.</summary>
    IReadOnlyList<SequencerRun> ListOpen();
}

/// <summary>The branches a run's worktree points at.</summary>
/// <param name="TargetBranch">The branch the work merges into — the checked-out branch's
/// <c>gh-merge-base</c>, else its upstream without the remote — or null when unknown.</param>
/// <param name="DefaultBranch">The repository's default branch, or null when unknown.</param>
public sealed record RunBranches(string? TargetBranch, string? DefaultBranch)
{
    /// <summary>Nothing known.</summary>
    public static RunBranches Unknown { get; } = new(null, null);
}

/// <summary>What the Factory reads from the worktree a run works in. Every read answers
/// unknown rather than failing: an unknown fact makes a gate apply.</summary>
public interface IRunWorkspace
{
    /// <summary>The run's target and the repository's default branch.</summary>
    Task<RunBranches> ReadBranchesAsync(string worktree, CancellationToken cancellationToken = default);

    /// <summary>The repository-relative paths the change touches against
    /// <paramref name="targetBranch"/> — committed and not, old names and new — or null when
    /// they cannot be read.</summary>
    Task<IReadOnlyList<string>?> ReadChangedPathsAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default);

    /// <summary>The size of the committed change against <paramref name="targetBranch"/>, or null
    /// when it cannot be told: no target, uncommitted or untracked files, a read that failed, or an
    /// entry whose lines say too little — a binary file, a submodule, a symbolic link, a changed
    /// mode. A workspace that measures nothing answers null.</summary>
    Task<ChangeSize?> ReadChangeSizeAsync(string worktree, string? targetBranch, CancellationToken cancellationToken = default) =>
        Task.FromResult<ChangeSize?>(null);

    /// <summary>The worktree's <c>.devbook/config.json</c> text, or null when it has none.</summary>
    Task<string?> ReadStackConfigAsync(string worktree, CancellationToken cancellationToken = default);

    /// <summary>The text of <paramref name="path"/> at <paramref name="commit"/> in the
    /// worktree's repository, or null when that commit holds no such file or git cannot read
    /// it.</summary>
    Task<string?> ReadFileAtCommitAsync(string worktree, string commit, string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// A person's Personal Validation answer as the run's own record holds it (local ADR 0094 §26):
/// the question's four answers, or a decision taken at the desktop.
/// </summary>
/// <param name="Decision"><c>pending</c>, <c>approved</c> or <c>rejected</c>, or null.</param>
/// <param name="Note">The words recorded with it.</param>
/// <param name="DecidedAt">When it was decided, where recorded.</param>
/// <param name="Choice"><c>approve</c>, <c>approve-follow-up</c>, <c>revise</c> or
/// <c>reject</c> from the question, or null for a desktop decision.</param>
/// <param name="FollowUpEntryId">The entry Approve + follow-up filed, or null.</param>
public sealed record RunApproval(string? Decision, string? Note, DateTimeOffset? DecidedAt, string? Choice, Guid? FollowUpEntryId);

/// <summary>What the Factory reads of a run's own record, kept by the context that keeps runs.</summary>
/// <param name="Stages">The stage names <c>start_run</c> declared, in order.</param>
/// <param name="ChangeKind">The change kind the run recorded, or null.</param>
/// <param name="Approval">The run's Personal Validation answer, or null.</param>
public sealed record RunRecord(IReadOnlyList<string> Stages, string? ChangeKind, RunApproval? Approval)
{
    /// <summary>Every link address the run recorded on its stages, in stage order — among them
    /// the pull request Create Pull Request opened, which the ship flow watches.</summary>
    public IReadOnlyList<string> LinkUrls { get; init; } = [];
}

/// <summary>The run's own record — its stages, its kind and its Personal Validation answer — as
/// the context that keeps runs answers it.</summary>
public interface IRunRecords
{
    /// <summary>The run's record, or null when the worktree has no such run.</summary>
    Task<RunRecord?> ReadAsync(string worktree, string runId, CancellationToken cancellationToken = default);

    /// <summary>The run's record to read again and again while one call waits on it. Opening the
    /// watch reads nothing.</summary>
    IRunRecordWatch Watch(string worktree, string runId);

    /// <summary>Records a decision taken in chat on the run, so the Personal Validation question
    /// the run raised reads as decided.</summary>
    /// <param name="approval"><c>approved</c> or <c>rejected</c>.</param>
    Task RecordApprovalAsync(string worktree, string runId, string approval, string note, CancellationToken cancellationToken = default);

    /// <summary>Asks the person the run's Personal Validation question its stage report held back
    /// for the project manager, now that the hold ended undecided (local ADR 0094 §17). Asks nothing
    /// when no question is held or the run's approval was decided meanwhile. Answers whether the
    /// held question is settled — asked, or nothing held any more — or false while it is still
    /// held, as after a publish that failed, and while the gate's report has held none yet.</summary>
    Task<bool> AskHeldValidationAsync(string worktree, string runId, CancellationToken cancellationToken = default);
}

/// <summary>One run's record, read repeatedly by one waiting call, one read at a time.</summary>
public interface IRunRecordWatch
{
    /// <summary>The run's record as it stands now, or null while no such run is found. A report of
    /// the run that first belongs to it after the first read is seen only by a new watch.</summary>
    Task<RunRecord?> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Moves a Backlog entry along its lifecycle, as the Work context allows.</summary>
public interface IEntryStatusMover
{
    /// <summary>Moves the entry to <paramref name="status"/>. Answers null when it stands there
    /// now, or the reason it does not.</summary>
    Task<string?> MoveAsync(Guid entryId, string status, CancellationToken cancellationToken = default);
}

/// <summary>What the stand-in reviewer is asked to review.</summary>
public sealed record StandInRequest(
    string Repository,
    string Worktree,
    string RunId,
    Guid? EntryId,
    string? TargetBranch,
    IReadOnlyCollection<string> ChangedPaths);

/// <summary>The stand-in reviewer's answer: a reviewer on another provider than the builder's,
/// and the draft pull request's checks (local ADR 0094 §26).</summary>
/// <param name="Approved">Whether the reviewer approves the change against the entry, its spec
/// and its chapters.</param>
/// <param name="Provider">The reviewer's provider.</param>
/// <param name="Model">The reviewer's model.</param>
/// <param name="Note">The reviewer's findings, or null.</param>
/// <param name="ChecksGreen">Whether the draft's checks are green: false when one failed or
/// none ran, null while they are still running or cannot be read.</param>
public sealed record StandInReview(bool Approved, string Provider, string Model, string? Note, bool? ChecksGreen);

/// <summary>The reviewer that stands in for the person at Factory and Dark.</summary>
public interface IStandInReviewer
{
    /// <summary>The review, or null when no reviewer is available — the run then waits, as the
    /// record's <c>reviewer.ifUnavailable</c> says.</summary>
    Task<StandInReview?> ReviewAsync(StandInRequest request, CancellationToken cancellationToken = default);
}

/// <summary>No reviewer: every review answers unavailable, so a run at Factory or Dark waits
/// for the person at Personal Validation.</summary>
public sealed class UnavailableStandInReviewer : IStandInReviewer
{
    /// <inheritdoc />
    public Task<StandInReview?> ReviewAsync(StandInRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult<StandInReview?>(null);
}

/// <summary>
/// How many pull requests a repository has open — open and draft, the count the Factory map's
/// figure shows — for <c>start_run</c>'s open pull requests limit at Factory and Dark (local ADR
/// 0094 §27).
/// </summary>
public interface IOpenPullRequestCount
{
    /// <summary>The open and draft pull requests of <paramref name="repository"/>, by
    /// <c>owner/name</c>, or null when they could not be read — which refuses the run, as a
    /// fact that could not be read counts as missing.</summary>
    Task<int?> CountAsync(string repository, CancellationToken cancellationToken = default);
}

/// <summary>No count: a host without pull requests to read, where every count is unknown and no
/// run starts at Factory or Dark.</summary>
public sealed class UnreadableOpenPullRequestCount : IOpenPullRequestCount
{
    /// <inheritdoc />
    public Task<int?> CountAsync(string repository, CancellationToken cancellationToken = default) => Task.FromResult<int?>(null);
}
