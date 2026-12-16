namespace Backlog.Modules.Sync.Abstractions.DataTransferObjects;

/// <summary>
/// One stretch of a session's time as it crosses the wire: the agent was producing
/// from <paramref name="StartedAt"/> until <paramref name="EndedAt"/>, or it had
/// stopped and nothing had prompted it yet. Which of the two it is comes from the
/// list it travels in — <see cref="SessionRecord.Runs"/> or
/// <see cref="SessionRecord.Waits"/> — and not from the interval itself.
/// <para>
/// Half-open, and <paramref name="EndedAt"/> is strictly after
/// <paramref name="StartedAt"/>; the service refuses a record carrying one that is not.
/// </para>
/// <para>
/// Its own type rather than the Sessions context's <c>AgentActivityRun</c>, because
/// this assembly cannot reference that one. Two timestamps and nothing else: when an
/// agent was busy, never what with.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#activity-run</remarks>
public sealed record ActivityInterval(DateTimeOffset StartedAt, DateTimeOffset EndedAt);

/// <summary>How much of a session's activity one record may carry.</summary>
public static class SessionRecordLimits
{
    /// <summary>
    /// The most intervals either list on a <see cref="SessionRecord"/> may hold.
    /// <para>
    /// Shared between the two ends because the pusher truncates to exactly this cap and
    /// the service refuses above it: two copies that drifted by one would refuse every
    /// busy session on every cycle.
    /// </para>
    /// </summary>
    /// <remarks>Decision: local ADR 0005 §Session records</remarks>
    public const int IntervalsPerList = 500;

    /// <summary>The most limit hits one record may carry. A refusal is followed by
    /// silence until the allowance resets, so a session that met a hundred walls has
    /// been refused far more often than any week allows; the newest are kept.</summary>
    public const int LimitHitsPerList = 100;

    /// <summary>The most human turns one record may carry, on
    /// <see cref="IntervalsPerList"/>'s terms. Every turn the person makes is followed
    /// by a run, so a session with five hundred of them has five hundred runs too; the
    /// newest are kept.</summary>
    public const int HumanTurnsPerList = 500;

    /// <summary>The longest title a record may carry. The pusher cuts to this and
    /// the service refuses above it, on the terms <see cref="IntervalsPerList"/> gives.</summary>
    public const int TitleLength = 500;

    /// <summary>The longest worktree key a record may carry: a folder leaf, a hyphen
    /// and eight hex characters.</summary>
    public const int WorktreeKeyLength = 300;

    /// <summary>The longest of the free-text fields on a <see cref="LimitHitRecord"/>
    /// — the kind, the raw bucket, the overage status and reason. Each is a token
    /// the assistant wrote, and none is anywhere near this.</summary>
    public const int LimitTokenLength = 100;

    /// <summary>The longest repository name on a pull request.</summary>
    public const int RepositoryLength = 200;

    /// <summary>The most pull requests one record may carry, newest kept.</summary>
    public const int PullRequestsPerList = 100;

    /// <summary>The most models one record may carry a usage line for.</summary>
    public const int ModelsPerList = 20;

    /// <summary>The longest pull request URL a record may carry.</summary>
    public const int UrlLength = 500;
}

/// <summary>
/// A pull request a session linked itself to, as it crosses the wire: which repository,
/// which number, where, and when the session linked it. Its own type for the reason
/// <see cref="ActivityInterval"/> gives.
/// </summary>
public sealed record PullRequestRecord(string Repository, int Number, string Url, DateTimeOffset? LinkedAt = null);

/// <summary>
/// What a session spent on one model — the assistant's own token counts, summed over the
/// session's own messages. Counts, never content.
/// </summary>
public sealed record ModelUsageRecord(
    string Model,
    long InputTokens,
    long OutputTokens,
    long CacheCreationInputTokens,
    long CacheReadInputTokens);

/// <summary>
/// One moment an agent was refused for a usage limit, as it crosses the wire: instants and
/// the tokens the assistant wrote beside them — never a prompt, nor the refusal's own
/// sentence. Its own type for the reason <see cref="ActivityInterval"/> gives.
/// </summary>
/// <param name="At">When the refusal was recorded.</param>
/// <param name="Kind">The kind the pushing machine mapped it to — <c>FiveHour</c>,
/// <c>Weekly</c>, <c>WeeklyFable</c> or <c>Other</c> — as the enum member's name,
/// so a reordered enum cannot relabel a stored hit. Carried beside the raw type
/// because a transcript may name its limit only in prose, which only the pusher reads.</param>
/// <param name="RateLimitType">The bucket exactly as the transcript spelled it, or
/// null where it spelled none.</param>
/// <param name="ResetsAt">When the refused allowance resets, or null.</param>
/// <param name="OverageStatus">What the refusal said about overage, or null.</param>
/// <param name="OverageResetsAt">When the overage allowance resets, or null.</param>
/// <param name="OverageDisabledReason">Why overage was unavailable, or null.</param>
/// <param name="IsUsingOverage">Whether overage was already being spent, or null.</param>
public sealed record LimitHitRecord(
    DateTimeOffset At,
    string Kind,
    string? RateLimitType = null,
    DateTimeOffset? ResetsAt = null,
    string? OverageStatus = null,
    DateTimeOffset? OverageResetsAt = null,
    string? OverageDisabledReason = null,
    bool? IsUsingOverage = null);

/// <summary>
/// One coding-agent session as it crosses the wire — the whole of what the session record
/// whitelist permits to leave the machine, and nothing else.
/// <para>
/// <strong>A whitelist, not a filter:</strong> a field that is not in that whitelist does
/// not exist on this type. Widening it is a decision taken in the record, not a property
/// added here.
/// </para>
/// <para>
/// No machine id and no owner id: both come from the caller's validated token, so no batch
/// can write a record attributed to another machine. <see cref="SessionRecordEntry"/> adds
/// the machine id back on the way out.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0005 §Session records; local ADR 0005 §Identity</remarks>
/// <param name="SessionId">The identifier the agent gave the session. Unique
/// only within that agent, which is why <paramref name="AgentKind"/> travels
/// beside it.</param>
/// <param name="AgentKind">Which assistant ran it — <c>claude</c>, <c>copilot</c> — as an
/// opaque token the service never parses. Term:
/// .devbook/domain/sessions/domain.session-log.md#session-identity</param>
/// <param name="MachineName">What the operating system calls the environment
/// that ran it. A display label, never the identity — the machine id is that,
/// and it is stamped by the service.</param>
/// <param name="RepositoryAlias">The repository's alias, never its path, or null where the
/// session was started outside any repository.</param>
/// <param name="Branch">The branch the session worked on, or null on a detached head.</param>
/// <param name="StartedAt">When the session began, or null where the agent did not record
/// it.</param>
/// <param name="LastActivityAt">When it was last seen alive.</param>
/// <param name="TurnCount">How many turns it has taken, or null where the agent recorded
/// nothing to count from. <c>0</c> is a count — a session the person never spoke in — and
/// never a stand-in for "not recorded". Rule:
/// .devbook/domain/sessions/domain.session-log.invariants.md#invariant-the-log-never-fills-a-gap</param>
/// <param name="DurationSeconds">How long it has been running.</param>
/// <param name="ResolvedRepositoryAlias">The repository the pushing machine placed the session
/// in from its working folder lying inside a registered clone — the alias where that machine
/// has one, the <c>owner/name</c> otherwise — or null where no registered clone contained the
/// folder. Beside <paramref name="RepositoryAlias"/>, never folded into it. Term:
/// .devbook/domain/sessions/domain.session-log.md#working-location</param>
/// <param name="Runs">The stretches in which the agent was producing, ascending: timestamps
/// about work, never the work. Null says the pushing machine had no parsable activity record;
/// empty says the record was read and held none. At most
/// <see cref="SessionRecordLimits.IntervalsPerList"/>, the newest kept.</param>
/// <param name="Waits">The stretches in which the agent had stopped and nothing
/// had prompted it yet, on the same terms as <paramref name="Runs"/>. Empty
/// rather than null for every Copilot session.</param>
/// <param name="Title">What the session is called in a list — the agent's own name for it
/// where it wrote one, the folder's leaf or a short id otherwise — or null. The one exception
/// to "no prompt leaves the machine" (local ADR 0005 §Session records); capped at <see cref="SessionRecordLimits.TitleLength"/>.</param>
/// <param name="WorktreeKey">The delivery dashboards' key for the session's working folder —
/// the folder's leaf and eight hex characters of a one-way hash of its path — or null where
/// the session had no folder. The path itself never leaves.</param>
/// <param name="LimitHits">The moments the agent was refused for a usage limit, ascending, or
/// null on the terms <paramref name="Runs"/> is null. At most
/// <see cref="SessionRecordLimits.LimitHitsPerList"/>, the newest kept.</param>
/// <param name="Entrypoint">Where the agent was run from — <c>claude-desktop</c>,
/// <c>cli</c> — or null.</param>
/// <param name="PullRequests">The pull requests the session linked itself to, or null
/// where the pusher could not say.</param>
/// <param name="ModelUsage">What the session spent per model, or null on the same terms.</param>
/// <param name="HumanTurns">The instants at which the person made a turn — started the
/// session, gave a follow-up prompt, or answered the agent's question — ascending, or null on
/// the terms <paramref name="Runs"/> is null. Instants, never the turn. Empty for a Copilot
/// session, whose stream does not record who made a turn. At most
/// <see cref="SessionRecordLimits.HumanTurnsPerList"/>, the newest kept. Term:
/// .devbook/domain/sessions/domain.md#human-turn</param>
public sealed record SessionRecord(
    string SessionId,
    string AgentKind,
    string MachineName,
    string? RepositoryAlias,
    string? Branch,
    DateTimeOffset? StartedAt,
    DateTimeOffset LastActivityAt,
    int? TurnCount,
    long DurationSeconds,
    string? ResolvedRepositoryAlias = null,
    IReadOnlyList<ActivityInterval>? Runs = null,
    IReadOnlyList<ActivityInterval>? Waits = null,
    string? Title = null,
    string? WorktreeKey = null,
    IReadOnlyList<LimitHitRecord>? LimitHits = null,
    string? Entrypoint = null,
    IReadOnlyList<PullRequestRecord>? PullRequests = null,
    IReadOnlyList<ModelUsageRecord>? ModelUsage = null,
    IReadOnlyList<DateTimeOffset>? HumanTurns = null);

/// <summary>
/// A session record as it comes back out of the replica: the record itself, the
/// machine that wrote it, and the store's own ordering stamp.
/// <para>
/// <paramref name="MachineId"/> is the whitelisted field the pushing device never sends;
/// a client tells its own records from other machines' by it, and groups by it.
/// <paramref name="ServerTimestamp"/> orders the feed and nothing else: session records
/// are single-writer, so there is no last-write-wins tie to break.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#environment; decision: local ADR 0005 §Session records</remarks>
public sealed record SessionRecordEntry(SessionRecord Record, Guid MachineId, long ServerTimestamp);

/// <summary>A batch of session records from one machine. Batched because a
/// machine that has been offline all day has a day of them, and because the
/// desktop pushes on a timer rather than per turn.</summary>
public sealed record PushSessionsRequest(IReadOnlyList<SessionRecord> Sessions);

/// <summary>
/// How many records the replica took. No per-item result: an invalid batch is refused
/// whole at the edge and never reaches the replica, so a partial count could only mean
/// the store failed, and that arrives as a problem body.
/// </summary>
public sealed record PushSessionsResponse(int Accepted);

/// <summary>
/// One page of the owner's session feed, and where to resume — the contract of
/// <see cref="PullTasksResponse"/>. <paramref name="Since"/> is not promised to differ
/// between pulls: an already-drained feed answers the same cursor twice, and that is no fault.
/// </summary>
public sealed record PullSessionsResponse(IReadOnlyList<SessionRecordEntry> Sessions, string Since, bool HasMore);
