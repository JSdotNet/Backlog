namespace Backlog.Modules.Work.Plans;

/// <summary>
/// When one AI session linked to a backlog entry was at work, as the Sessions context
/// recorded it: the instants a rollup falls back on when the entry carries no
/// <c>started:</c> or <c>completed:</c> date. Its own shape, not Sessions' <c>AgentSession</c>,
/// so <see cref="RoadmapItemRollupBuilder"/> reads exactly this.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-an-entrys-own-dates-win-over-its-sessions</remarks>
/// <param name="StartedAt">When the session began, or null where its agent left nothing to date it from.</param>
/// <param name="LastActivityAt">The last thing the session did — always known.</param>
public sealed record RoadmapSessionActivity(DateTimeOffset? StartedAt, DateTimeOffset LastActivityAt)
{
    /// <summary>The earliest instant this session is known to have been working.</summary>
    public DateTimeOffset EarliestAt => StartedAt is { } started && started < LastActivityAt ? started : LastActivityAt;
}
