namespace Backlog.Modules.Factory.Sequencing;

/// <summary>The fact gates' kinds (local ADR 0081 §5), spelled once.</summary>
public static class FactGates
{
    /// <summary>Every entry the run's entry depends on is done.</summary>
    public const string Dependencies = "dependencies";

    /// <summary>No open impediment holds back the entry or its plan.</summary>
    public const string NoImpediment = "no-impediment";

    /// <summary>The run's pull request has green checks, and an approving review where the gate asks.</summary>
    public const string PrChecks = "pr-checks";

    /// <summary>The entry's goal is due inside the current iteration.</summary>
    public const string InIteration = "in-iteration";

    /// <summary>Whether <paramref name="kind"/> is a fact gate.</summary>
    public static bool Is(string kind) => kind is Dependencies or NoImpediment or PrChecks or InIteration;
}

/// <summary>What a fact gate is asked about: the gate's kind and the run's pinned facts.</summary>
/// <param name="Kind">One of <see cref="FactGates"/>.</param>
/// <param name="RunId">The run.</param>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="Worktree">The worktree the run works in.</param>
/// <param name="EntryId">The run's entry, or null for a run started from none.</param>
/// <param name="ApprovingReview">For <c>pr-checks</c>: whether an approving review is asked for too.</param>
public sealed record FactGateRequest(
    string Kind,
    string RunId,
    string Repository,
    string Worktree,
    Guid? EntryId,
    bool ApprovingReview);

/// <summary>One reading of a fact: whether it cleared, and in words what holds it or why it cleared.</summary>
/// <param name="Cleared">Whether the fact cleared.</param>
/// <param name="Reason">What holds it, or why it cleared.</param>
/// <param name="Pending">Whether what holds it has not answered yet — checks still running, or no
/// pull request open yet — rather than answered no. A fact gate holds either way.</param>
public sealed record FactReading(bool Cleared, string Reason, bool Pending = false)
{
    /// <summary>The fact holds the run, for <paramref name="reason"/>.</summary>
    public static FactReading Holds(string reason) => new(false, reason);

    /// <summary>The fact holds the run while it has not answered yet, for <paramref name="reason"/>.</summary>
    public static FactReading Waiting(string reason) => new(false, reason, Pending: true);

    /// <summary>The fact cleared, for <paramref name="reason"/>.</summary>
    public static FactReading Clear(string reason) => new(true, reason);
}

/// <summary>
/// Reads the facts the fact gates watch (local ADR 0081 §5) from the contexts that keep them:
/// Work's dependencies, impediments and iterations, Repository Management's pull-request state.
/// A fact that cannot be read holds the run — it never clears a gate by accident.
/// </summary>
public interface IGateFacts
{
    /// <summary>The fact as it stands now.</summary>
    Task<FactReading> ReadAsync(FactGateRequest request, CancellationToken cancellationToken = default);
}

/// <summary>No fact source: every fact holds, so a fact gate parks at its timeout.</summary>
public sealed class UnreadableGateFacts : IGateFacts
{
    /// <inheritdoc />
    public Task<FactReading> ReadAsync(FactGateRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(FactReading.Holds($"This host cannot read the {request.Kind} fact."));
}

/// <summary>What a notification about a run's gate says: the run, the gate and its text.</summary>
/// <param name="RunId">The run.</param>
/// <param name="Worktree">The worktree the run works in, where its record is kept.</param>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="EntryId">The run's entry, or null.</param>
/// <param name="Step">The gate's step id.</param>
/// <param name="Kind">The gate's kind, as <see cref="LaneWalker.GateKind"/> names it.</param>
/// <param name="Text">What the notification says: the gate's own text, or why the run parked.</param>
/// <param name="ReachedAt">When the run reached the gate: the visit a question belongs to, so a
/// lane that comes back to the gate asks afresh.</param>
public sealed record GateNotice(
    string RunId,
    string Worktree,
    string Repository,
    Guid? EntryId,
    string Step,
    string Kind,
    string Text,
    DateTimeOffset? ReachedAt = null);

/// <summary>A person's reply to a gate's question, in the engine's terms.</summary>
/// <param name="Decision"><c>approve</c> or <c>decline</c>.</param>
/// <param name="Note">The person's words, or null.</param>
public sealed record GateReply(string Decision, string? Note);

/// <summary>
/// How the run's gates reach the person (local ADR 0081 §5): an <c>inform</c> as a notification
/// that holds nothing (ADR 0039), an <c>ask</c> as a waiting question routed by presence (ADR
/// 0041), and a fact gate that timed out as a question whether to continue anyway. Every call is
/// best effort: a notice that cannot be sent never stops the run.
/// </summary>
public interface IGateNotices
{
    /// <summary>Sends an <c>inform</c>: a notification that holds nothing.</summary>
    Task InformAsync(GateNotice notice, CancellationToken cancellationToken = default);

    /// <summary>Asks an <c>ask</c> gate's question; the handle to read its reply by, or null when
    /// nothing could be asked.</summary>
    Task<string?> AskAsync(GateNotice notice, CancellationToken cancellationToken = default);

    /// <summary>The reply the question behind <paramref name="handle"/> got, or null while unanswered.</summary>
    Task<GateReply?> ReadReplyAsync(string handle, CancellationToken cancellationToken = default);

    /// <summary>Asks whether a run parked on a fact gate should continue anyway; the handle, or null.</summary>
    Task<string?> AskToContinueAsync(GateNotice notice, CancellationToken cancellationToken = default);

    /// <summary>Whether the person said to continue — true — or to keep waiting — false — or null
    /// while unanswered.</summary>
    Task<bool?> ReadContinueAsync(string handle, CancellationToken cancellationToken = default);

    /// <summary>Withdraws the question behind <paramref name="handle"/> once it is moot.</summary>
    Task CloseAsync(string handle, string reason, CancellationToken cancellationToken = default);
}

/// <summary>No notifications: nothing is sent and nothing asked, so an <c>ask</c> waits for
/// <c>decide_gate</c> and a parked run for its fact.</summary>
public sealed class SilentGateNotices : IGateNotices
{
    /// <inheritdoc />
    public Task InformAsync(GateNotice notice, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<string?> AskAsync(GateNotice notice, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public Task<GateReply?> ReadReplyAsync(string handle, CancellationToken cancellationToken = default) => Task.FromResult<GateReply?>(null);

    /// <inheritdoc />
    public Task<string?> AskToContinueAsync(GateNotice notice, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);

    /// <inheritdoc />
    public Task<bool?> ReadContinueAsync(string handle, CancellationToken cancellationToken = default) => Task.FromResult<bool?>(null);

    /// <inheritdoc />
    public Task CloseAsync(string handle, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>
/// Queues the session that resumes a parked run once its fact cleared (local ADR 0081 §6, ADR
/// 0038 §1 as amended 2026-12-04): an entry request with the entry request's own fixed brief,
/// made only for an entry a session request started — the click that queued the run covers it.
/// </summary>
public interface IRunResumer
{
    /// <summary>Queues the resume request, or says why none was and whether a later look may try again.</summary>
    Task<ResumeOutcome> QueueResumeAsync(string repository, Guid entryId, CancellationToken cancellationToken = default);
}

/// <summary>What asking for a resume did.</summary>
/// <param name="Queued">Whether a resume request now waits in the queue for the entry.</param>
/// <param name="Note">Why none was queued, or null once one was.</param>
/// <param name="TryAgain">Whether the reason may pass — a session for the entry still starting —
/// so the parked-run watch asks again at its next look.</param>
public sealed record ResumeOutcome(bool Queued, string? Note, bool TryAgain)
{
    /// <summary>A resume request waits in the queue.</summary>
    public static ResumeOutcome Done { get; } = new(true, null, false);

    /// <summary>None was queued, for <paramref name="note"/>, and none will be.</summary>
    public static ResumeOutcome Refused(string note) => new(false, note, false);

    /// <summary>None was queued yet, for <paramref name="note"/>; a later look asks again.</summary>
    public static ResumeOutcome Later(string note) => new(false, note, true);
}

/// <summary>No queue: a parked run is resumed by the person's click.</summary>
public sealed class NoRunResumer : IRunResumer
{
    /// <inheritdoc />
    public Task<ResumeOutcome> QueueResumeAsync(string repository, Guid entryId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ResumeOutcome.Refused("This host has no session request queue: continue the entry from the app."));
}
