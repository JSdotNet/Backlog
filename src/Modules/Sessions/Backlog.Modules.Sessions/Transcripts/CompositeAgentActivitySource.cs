using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// Every source of activity this host composed, answered as one log:
/// <see cref="CompositeAgentSessionSource"/>'s twin, with its one answer per session.
/// <c>Unreadable</c> is the union and subagents are concatenated. <c>IdleAfter</c> is the
/// first non-zero answer: the replicated source answers <see cref="TimeSpan.Zero"/> for a
/// threshold it cannot know.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-session-appears-once</remarks>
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
