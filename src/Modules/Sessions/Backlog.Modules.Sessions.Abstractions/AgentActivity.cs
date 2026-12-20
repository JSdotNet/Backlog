namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// One stretch in which an agent was producing: a run of transcript events with no
/// gap in it longer than <see cref="AgentActivityLog.IdleAfter"/>. Half-open.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#activity-run</remarks>
public sealed record AgentActivityRun(DateTimeOffset StartedAt, DateTimeOffset EndedAt);

/// <summary>
/// One stretch in which the agent had stopped and nothing had prompted it yet: a gap
/// that ended in a prompt, whoever sent it.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
public sealed record AgentActivityWait(DateTimeOffset StartedAt, DateTimeOffset EndedAt);

/// <summary>
/// Which usage limit refused the agent: the three the plan's usage page lists, and
/// <see cref="Other"/> for any bucket this version does not know, its raw name kept on
/// <see cref="AgentLimitHit.RateLimitType"/>. Not one member per model on purpose: the
/// product cannot check how the limits are shaped.
/// </summary>
public enum AgentLimitKind
{
    /// <summary>The rolling five-hour session limit. <c>five_hour</c> on the wire.</summary>
    FiveHour,

    /// <summary>The weekly limit across every model. <c>seven_day</c> on the wire.</summary>
    Weekly,

    /// <summary>The weekly limit on Fable alone. <c>seven_day_overage_included</c> on
    /// the wire, which is Claude Code's own name for the bucket it labels "Fable
    /// limit".</summary>
    WeeklyFable,

    /// <summary>A refusal the transcript filed under some other name, or one whose
    /// wording named nothing this version knows. The raw name — or its absence — is
    /// on the hit.</summary>
    Other
}

/// <summary>
/// One moment an agent asked for a turn and was refused for a usage limit, read off
/// the transcript, never off the account.
/// <para>
/// An instant, not a stretch: the silence after it is already a wait or an abandonment,
/// and a second interval over it would count it twice.
/// </para>
/// </summary>
/// <param name="At">When the refusal was recorded.</param>
/// <param name="Kind">Which limit, as far as this version can name it.</param>
/// <param name="RateLimitType">The bucket's name exactly as the transcript spelled
/// it, or null where the refusal carried none and <paramref name="Kind"/> was read off
/// its sentence. Kept on every hit so the mapping can be checked.</param>
public sealed record AgentLimitHit(DateTimeOffset At, AgentLimitKind Kind, string? RateLimitType)
{
    /// <summary>
    /// When the assistant said the refused allowance would reset — <c>quotaLimits.resetsAt</c>,
    /// Unix seconds on the wire — or null for a refusal written without the block.
    /// Carried for the Insights view: a weekly kind's reset recurs every seven days and is the
    /// boundary it cuts its weeks on, and a five-hour kind's reset is the hour the wall it
    /// put up came down. An init property so the positional shape above stays as it is.
    /// </summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>
    /// What the refusal said about paid overage — <c>quotaLimits.overageStatus</c>,
    /// such as <c>rejected</c> — or null where the block did not say. With the three
    /// beside it, this is what tells a wall apart from a refusal that could have
    /// fallen back to overage and did not.
    /// </summary>
    public string? OverageStatus { get; init; }

    /// <summary>When the overage allowance resets — <c>quotaLimits.overageResetsAt</c>,
    /// Unix seconds on the wire — or null.</summary>
    public DateTimeOffset? OverageResetsAt { get; init; }

    /// <summary>Why overage was not available, spelled as the transcript spelled it —
    /// <c>org_spend_cap_reached</c>, <c>org_level_disabled_until</c> — or null.</summary>
    public string? OverageDisabledReason { get; init; }

    /// <summary>Whether the account was already spending overage when it was refused
    /// — <c>quotaLimits.isUsingOverage</c> — or null where the block did not say.</summary>
    public bool? IsUsingOverage { get; init; }
}

/// <summary>
/// What one session was doing, as its own transcript records it.
/// </summary>
/// <param name="Id">The agent's own identifier, so an activity record and a session
/// row are the same session by identity.</param>
/// <param name="Kind">Which assistant.</param>
/// <param name="EnvironmentId">ADR 0087's machine id, stamped by the source.</param>
/// <param name="Environment">What that machine is called.</param>
/// <param name="Runs">Ordered, disjoint, ascending.</param>
/// <param name="Waits">Ordered, disjoint, ascending. Empty for every Copilot session,
/// which cannot mark a wait.</param>
public sealed record AgentSessionActivity(
    string Id,
    AgentSessionKind Kind,
    string EnvironmentId,
    string Environment,
    IReadOnlyList<AgentActivityRun> Runs,
    IReadOnlyList<AgentActivityWait> Waits)
{
    /// <summary>
    /// How this device came by the record, stamped by the source exactly as
    /// <see cref="AgentSession.Origin"/> is. It lets the sync push tell a record folded
    /// here from one that arrived over the wire. Local by default.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-only-the-gathering-environment-writes-a-session-record</remarks>
    public AgentSessionOrigin Origin { get; init; } = AgentSessionOrigin.Local;

    /// <summary>
    /// Every refusal for a usage limit the transcript records inside the horizon.
    /// Ordered, ascending. Empty for every Copilot session, whose stream carries no
    /// such line, and for a Claude session that was never refused; the kind tells
    /// the two apart.
    /// </summary>
    public IReadOnlyList<AgentLimitHit> LimitHits { get; init; } = [];

    /// <summary>
    /// The instant of every human turn the transcript records inside the horizon.
    /// Ordered, ascending, each instant once. Empty where the source cannot say who
    /// made a turn, as for every Copilot session; that is no claim that nobody worked.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
    public IReadOnlyList<DateTimeOffset> HumanTurns { get; init; } = [];
}

/// <summary>
/// What one agent a session spawned was doing, as its own sidechain transcript
/// records it.
/// <para>
/// Kept beside <see cref="AgentSessionActivity"/>, never among them: that list is the
/// session set every sessions figure is measured over. No waits: a sidechain's user
/// turns are tool results and carry no prompt source, so the fold can produce none.
/// </para>
/// </summary>
/// <param name="Id">The agent id, as the transcript's own filename spells it.</param>
/// <param name="SessionId">The session that spawned it, read off the folder the
/// transcript is filed under.</param>
/// <param name="Kind">Which assistant spawned it.</param>
/// <param name="EnvironmentId">ADR 0087's machine id, stamped by the source.</param>
/// <param name="Environment">What that machine is called.</param>
/// <param name="Runs">Ordered, disjoint, ascending. They overlap the parent session's
/// runs.</param>
public sealed record SubagentActivity(
    string Id,
    string SessionId,
    AgentSessionKind Kind,
    string EnvironmentId,
    string Environment,
    IReadOnlyList<AgentActivityRun> Runs)
{
    /// <summary>
    /// Every refusal for a usage limit the sidechain records inside the horizon.
    /// Ordered, ascending. A subagent is refused on its parent's account, so without
    /// these an orchestrated run's hits would go uncounted.
    /// </summary>
    public IReadOnlyList<AgentLimitHit> LimitHits { get; init; } = [];
}

/// <summary>
/// Everything one activity read produced.
/// </summary>
/// <param name="Sessions">One entry per session that had a parsable record inside the
/// horizon. A session with no record at all is absent rather than present-and-empty:
/// the session list already says it existed.</param>
/// <param name="Unreadable">The agents whose folder could not be read, by name.</param>
/// <param name="Since">The horizon this read was asked for, so a surface reporting a
/// floor knows where the floor is.</param>
/// <param name="IdleAfter">
/// The gap that ends a run. Carried so a surface names the source's threshold rather
/// than a hard-coded copy of it.
/// </param>
public sealed record AgentActivityLog(
    IReadOnlyList<AgentSessionActivity> Sessions,
    IReadOnlyList<string> Unreadable,
    DateTimeOffset Since,
    TimeSpan IdleAfter)
{
    /// <summary>
    /// One entry per agent a session spawned that had a parsable record inside the
    /// horizon. Empty for Copilot, which spawns none.
    /// </summary>
    public IReadOnlyList<SubagentActivity> Subagents { get; init; } = [];

    public static AgentActivityLog Empty { get; } = new([], [], DateTimeOffset.MinValue, TimeSpan.Zero);
}

/// <summary>
/// Where the agent-activity record on a machine comes from.
/// <para>
/// A port apart from <see cref="IAgentSessionSource"/> because it reads transcript
/// bodies, which the session list must never pay for. Bounded by time, not by count:
/// <see cref="AgentSessionLimits.PerAgent"/> does not apply, since a capped duration is
/// a wrong number. Copilot contributes runs and never waits.
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
public interface IAgentActivitySource
{
    /// <summary>Everything since <paramref name="since"/>. Intervals are clipped to
    /// it rather than dropped, so a session that began before the horizon reports the
    /// part of itself inside it.</summary>
    Task<AgentActivityLog> GetActivityAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default);
}
