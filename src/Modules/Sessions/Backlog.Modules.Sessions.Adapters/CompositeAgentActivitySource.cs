using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// Every source of activity this host composed — this machine's transcripts and the
/// records that travelled from other machines — answered as one log, so Insights injects
/// one port. <see cref="CompositeAgentSessionSource"/>'s twin.
/// <para>
/// <c>Unreadable</c> is the union. Sessions and subagents are concatenated, never
/// deduplicated: a record this device pushed is dropped on its way back, so no two
/// sources describe one session.
/// </para>
/// <para>
/// <c>IdleAfter</c> is the first non-zero answer: the replicated source answers
/// <see cref="TimeSpan.Zero"/> for a threshold it cannot know, whatever the order.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-only-the-gathering-environment-writes-a-session-record</remarks>
internal sealed class CompositeAgentActivitySource : IAgentActivitySource
{
    private readonly IReadOnlyList<IAgentActivitySource> _sources;

    internal CompositeAgentActivitySource(IReadOnlyList<IAgentActivitySource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = sources;
    }

    /// <summary>
    /// Every source's answer, concatenated, under the horizon that was asked for:
    /// <c>Since</c> is the caller's horizon, not a source's echo of it. Sequential and
    /// catching nothing, as the session composite: a source that throws is a fault.
    /// </summary>
    public async Task<AgentActivityLog> GetActivityAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        var sessions = new List<AgentSessionActivity>();
        var subagents = new List<SubagentActivity>();
        var unreadable = new List<string>();
        var idleAfter = TimeSpan.Zero;

        foreach (var source in _sources)
        {
            var log = await source.GetActivityAsync(since, cancellationToken).ConfigureAwait(false);

            sessions.AddRange(log.Sessions);
            subagents.AddRange(log.Subagents);

            foreach (var name in log.Unreadable)
            {
                // A union rather than a concatenation: two sources naming the same
                // folder is one folder that could not be read.
                if (!unreadable.Contains(name, StringComparer.Ordinal))
                {
                    unreadable.Add(name);
                }
            }

            if (idleAfter == TimeSpan.Zero && log.IdleAfter != TimeSpan.Zero)
            {
                idleAfter = log.IdleAfter;
            }
        }

        // One answer per session, on CompositeAgentSessionSource's precedence: the fold
        // of the transcript, then this machine's record of it, then what sync carried.
        var best = sessions
            .GroupBy(session => (session.Kind, session.Id))
            .ToDictionary(group => group.Key, group => group.Min(session => CompositeAgentSessionSource.Precedence(session.Origin)));

        return new AgentActivityLog(
            [.. sessions.Where(session => CompositeAgentSessionSource.Precedence(session.Origin) == best[(session.Kind, session.Id)])],
            unreadable,
            since,
            idleAfter)
        {
            Subagents = subagents
        };
    }
}
