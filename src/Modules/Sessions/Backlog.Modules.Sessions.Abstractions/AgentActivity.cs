namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// One stretch in which an agent was producing: a run of transcript events with no
/// gap in it longer than <see cref="AgentActivityLog.IdleAfter"/>.
/// <para>
/// Half-open. Runs from one session never overlap each other; runs from two sessions
/// freely do, and that is the measure rather than a defect in it.
/// </para>
/// </summary>
public sealed record AgentActivityRun(DateTimeOffset StartedAt, DateTimeOffset EndedAt);

/// <summary>
/// One stretch in which the agent had stopped and nothing had prompted it yet. A gap
/// that ended in a prompt; a gap that ended in anything else is idle or abandoned time
/// and is not one of these.
/// <para>
/// A prompt, not a person, and the distinction is the whole of what this record can
/// honestly claim. Most prompts that end a gap are an SDK or a skill sending the next
/// message rather than somebody typing — 1,623 of 1,728 on the machine this was measured
/// on. A surface that renders these as time a reader kept an agent waiting would be
/// naming a cause this type never established.
/// </para>
/// </summary>
public sealed record AgentActivityWait(DateTimeOffset StartedAt, DateTimeOffset EndedAt);

/// <summary>
/// Which usage limit refused the agent.
/// <para>
/// The three the plan's usage page lists — <em>5-hour limit</em>, <em>Weekly · all
/// models</em>, <em>Weekly · Fable</em> — and a fourth for whatever else the transcript
/// names. Not modelled per model: only Fable has a weekly bucket of its own today, and
/// an enum with a member per model would be a claim about how the limits are shaped
/// that this product cannot check and Anthropic is free to change. A bucket this
/// version does not know lands on <see cref="Other"/> with its raw name intact on
/// <see cref="AgentLimitHit.RateLimitType"/>, so nothing is dropped and nothing is
/// guessed.
/// </para>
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
/// One moment an agent asked for a turn and was refused for a usage limit.
/// <para>
/// An instant rather than a stretch. The transcript records the refusal and nothing
/// after it until somebody prompts again, and how long the agent then sat is already
/// a wait or an abandonment by the rules the fold applies to every other gap; a
/// second interval type over the same silence would count it twice. What this adds is
/// the reason the gap opened, which is the one thing the fold cannot see.
/// </para>
/// <para>
/// Read off the transcript, never off the account: the plan's usage page knows how
/// full each bucket is and this product does not ask it. A hit is the agent's own
/// record that it was refused, and it is exactly as reliable as that line — which is
/// why the raw type travels alongside the kind rather than being consumed by it.
/// </para>
/// </summary>
/// <param name="At">When the refusal was recorded.</param>
/// <param name="Kind">Which limit, as far as this version can name it.</param>
/// <param name="RateLimitType">The bucket's name exactly as the transcript spelled
/// it, or null where the refusal carried no such field — older agent versions wrote
/// none, and the kind on those hits was read off the refusal's own sentence instead.
/// Kept on every hit, not only the <see cref="AgentLimitKind.Other"/> ones, so the
/// mapping can be checked against what it mapped, and so a null says which of the
/// two readings a kind came from.</param>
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
/// <param name="EnvironmentId">ADR 0005's machine id, stamped by the source.</param>
/// <param name="Environment">What that machine is called.</param>
/// <param name="Runs">Ordered, disjoint, ascending.</param>
/// <param name="Waits">
/// Ordered, disjoint, ascending. Empty for every Copilot session, and that is a fact
/// about Copilot rather than about the session — see <see cref="IAgentActivitySource"/>.
/// </param>
public sealed record AgentSessionActivity(
    string Id,
    AgentSessionKind Kind,
    string EnvironmentId,
    string Environment,
    IReadOnlyList<AgentActivityRun> Runs,
    IReadOnlyList<AgentActivityWait> Waits)
{
    /// <summary>
    /// How this device came by the record. See <see cref="AgentSessionOrigin"/>; it
    /// is stamped by the source that produced the record, exactly as
    /// <see cref="AgentSession.Origin"/> is, and is the one field on here that does
    /// not describe the session.
    /// <para>
    /// It exists for the same rule that field exists for: a record from another
    /// environment is not this machine's to publish. The sync push reads activity
    /// through the same merged port every screen does, and this is what lets it tell
    /// a record it folded from a transcript on this disk from one that arrived over
    /// the wire and would otherwise go straight back out under this machine's id.
    /// </para>
    /// <para>
    /// An init property rather than a seventh parameter, on <see cref="AgentActivityLog.Subagents"/>'s
    /// precedent: the fixture builders construct these positionally, and every
    /// source that ever existed produced local records, so local is the default.
    /// </para>
    /// </summary>
    public AgentSessionOrigin Origin { get; init; } = AgentSessionOrigin.Local;

    /// <summary>
    /// Every refusal for a usage limit the transcript records inside the horizon.
    /// Ordered, ascending. Empty for every Copilot session — Copilot's stream carries
    /// no such line — and empty for a Claude session that was never refused, which
    /// are two different facts this list cannot tell apart; the kind on the record
    /// can.
    /// <para>
    /// Empty on every replicated record too, and that absence is the one worth
    /// naming: a refusal is read out of a transcript, and a record that arrived over
    /// the wire has none behind it. <see cref="Origin"/> above is what tells that
    /// apart from a machine whose agent was never refused.
    /// </para>
    /// <para>
    /// An init property rather than a parameter, on
    /// <see cref="AgentActivityLog.Subagents"/>'s precedent: the fixture builders
    /// construct these positionally.
    /// </para>
    /// </summary>
    public IReadOnlyList<AgentLimitHit> LimitHits { get; init; } = [];

    /// <summary>
    /// The instant of every <c>Human Turn</c> the transcript records inside the
    /// horizon: the person starting the session, giving a follow-up prompt, or
    /// answering a question the agent asked (ADR 0019 §6). Ordered, ascending, each
    /// instant once.
    /// <para>
    /// Instants and never the turn: what the person typed stays in the transcript.
    /// Work's plan side draws the person's working stretches from these and the
    /// <see cref="Runs"/>, which is why they travel on the replicated record too.
    /// </para>
    /// <para>
    /// Empty for every Copilot session, whose stream does not record who made a turn,
    /// and empty on a record from a device that predates the field. Neither is a claim
    /// that nobody worked: a session that cannot say who made a turn has none to give.
    /// </para>
    /// <para>
    /// An init property rather than a parameter, on <see cref="LimitHits"/>'s
    /// precedent.
    /// </para>
    /// </summary>
    public IReadOnlyList<DateTimeOffset> HumanTurns { get; init; } = [];
}

/// <summary>
/// What one agent a session spawned was doing, as its own sidechain transcript
/// records it.
/// <para>
/// Beside <see cref="AgentSessionActivity"/> and never one of them. That collection is
/// the session set every figure on the sessions surface is measured over — the active
/// sweep, the waiting sweep, the open sweep, the breakdown, the day counts and the
/// count of sessions with no record. A subagent listed there would not skew one figure;
/// it would silently redefine all eight.
/// </para>
/// <para>
/// No waits, and that is a measurement rather than an omission. A sidechain's user turns
/// are tool results: 135,896 turns across every subagent transcript on the machine this
/// was built against carry no promptSource at all, against sdk 768 / typed 41 /
/// system 37 on the parent side. So the fold can produce no wait here, ever, and an
/// always-empty list would be a claim with nothing behind it. Copilot's empty waits are
/// a fact about Copilot; these would be a fact about nothing.
/// </para>
/// </summary>
/// <param name="Id">The agent id, as the transcript's own filename spells it.</param>
/// <param name="SessionId">The session that spawned it — the folder this transcript is
/// filed under, read off the path rather than out of the file.</param>
/// <param name="Kind">Which assistant spawned it. Claude on every profile anybody has,
/// and carried rather than assumed so the seam names the assistant through
/// AgentSessionGroups.Label instead of keeping a second copy of that decision.</param>
/// <param name="EnvironmentId">ADR 0005's machine id, stamped by the source.</param>
/// <param name="Environment">What that machine is called.</param>
/// <param name="Runs">Ordered, disjoint, ascending. Runs from one subagent never
/// overlap each other; runs from two freely do, and from a subagent and its own parent
/// session they always do — that is the measure rather than a defect in it.</param>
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
    /// Ordered, ascending. Carried here where the waits are not, and the difference is
    /// the point: a subagent's transcript structurally cannot evidence a wait, but it
    /// is refused on the same account as its parent and records the refusal in the
    /// same line shape, so an orchestrated run that takes most of its hits in its
    /// subagents would otherwise be a run that never hit anything.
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
/// The gap that ends a run. Carried rather than known, on
/// <see cref="AgentSessionCatalog.Discovered"/>'s precedent: the threshold is a
/// judgement this source made and a surface that hard-coded the same number would be a
/// second copy of it free to drift. The sentence on screen names it.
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
    /// <para>
    /// An init property rather than a fifth parameter, on
    /// <c>AssistantSessionsInsight.SessionsPerWeek</c>'s precedent: five fixture
    /// builders construct the records on this path positionally.
    /// </para>
    /// </summary>
    public IReadOnlyList<SubagentActivity> Subagents { get; init; } = [];

    public static AgentActivityLog Empty { get; } = new([], [], DateTimeOffset.MinValue, TimeSpan.Zero);
}

/// <summary>
/// Where the agent-activity record on a machine comes from.
/// <para>
/// A second port rather than a second method on <see cref="IAgentSessionSource"/>,
/// and that is the whole point of it. That one stats files; this one reads their
/// bodies — 309 MB and 120,000 lines for a week of Claude on this machine. The
/// session list must never pay that, and a boolean on one method would make "cheap"
/// and "expensive" the same contract with a flag every implementer had to honour.
/// Two ports means the pane cannot accidentally ask.
/// </para>
/// <para>
/// Bounded by time, not by count. <see cref="AgentSessionLimits.PerAgent"/> deliberately
/// does not apply: a capped list of rows is a list a reader scrolls, while a capped
/// duration is a wrong number, and the horizon is a bound the caller chose and can
/// state.
/// </para>
/// <para>
/// <b>What the two agents can and cannot contribute.</b> Claude marks a prompt with a
/// <c>promptSource</c> field, so a gap it ends is a gap the agent spent stopped. Copilot's
/// <c>user.message</c> fires roughly zero seconds after the event before it — measured
/// over 919 of them — so it cannot mark that boundary at all. Copilot therefore
/// contributes runs and never contributes waits, and the surface says so rather than
/// presenting a Claude-only figure as both agents'.
/// <para>
/// <c>promptSource</c> says a prompt arrived, not who sent it: <c>sdk</c> outnumbers
/// <c>typed</c> better than thirty to one here. A wait is therefore the agent's idleness
/// and not a person's delay, which is what the tile over these is named for.
/// </para>
/// </para>
/// </summary>
public interface IAgentActivitySource
{
    /// <summary>Everything since <paramref name="since"/>. Intervals are clipped to
    /// it rather than dropped, so a session that began before the horizon reports the
    /// part of itself inside it.</summary>
    Task<AgentActivityLog> GetActivityAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default);
}
