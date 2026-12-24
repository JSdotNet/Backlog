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

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Transcripts;

/// <summary>
/// Every source of sessions this host composed, answered as one catalog with one answer per
/// session, <see cref="Precedence"/> choosing it. <c>Unreadable</c> is the union and
/// <c>Discovered</c> the sum less the dropped answers, so a capped source keeps the list
/// visibly capped.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-session-appears-once</remarks>
internal sealed class CompositeAgentSessionSource : IAgentSessionSource
{
    /// <summary>
    /// A session appears once in the log, however many records the environment holds for it
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// effect is the merge keeping one answer per agent and session id, the one
    /// <see cref="Precedence"/> ranks first.
    /// </summary>
    internal static readonly Effect ASessionAppearsOnce =
        Rule.Effect("sessions.session-log.a-session-appears-once");

    /// <summary>Records of one session collapse before anything is counted, so the number a
    /// reading reports is of sessions, never of answers. The effect is the dropped answers
    /// leaving <see cref="AgentSessionCatalog.Discovered"/>.</summary>
    internal static readonly Effect DuplicatesCollapseBeforeCounting =
        Rule.Effect("sessions.session-log.duplicates-collapse-before-counting");

    /// <summary>A session's archived flag, scheduled task and sidebar title are never carried
    /// by a Recorded or Replicated answer. The effect is <see cref="LocalFactsOnly"/> clearing
    /// them from every answer but a Local one.</summary>
    internal static readonly Effect TheDesktopRecordsFactsNeverTravel =
        Rule.Effect("sessions.session-log.the-desktop-records-facts-never-travel");

    private readonly IReadOnlyList<IAgentSessionSource> _sources;

    internal CompositeAgentSessionSource(IReadOnlyList<IAgentSessionSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = sources;
    }

    /// <summary>
    /// Every source's answer, concatenated, sequentially so the order is deterministic.
    /// A source that throws is not caught: each source names what it could not read, so
    /// an exception here is a fault in a source, not a fact about the machine.
    /// </summary>
    public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
        GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

    public async Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var sessions = new List<AgentSession>();
        var unreadable = new List<string>();
        var discovered = 0;
        var openBeyondCap = 0;

        foreach (var source in _sources)
        {
            // The same query to every source, so a horizon reading is a horizon
            // reading of the fleet and not of whichever source happened to be first.
            var catalog = await source.GetSessionsAsync(query, cancellationToken).ConfigureAwait(false);

            sessions.AddRange(catalog.Sessions);
            discovered += catalog.Discovered;

            // Only a local reading lists open sessions past its cap, and a local
            // session always wins the precedence below, so none of these is dropped.
            openBeyondCap += catalog.OpenBeyondCap;

            foreach (var name in catalog.Unreadable)
            {
                // A union rather than a concatenation: two sources naming the same
                // folder is one folder that could not be read, and a surface
                // saying so twice reads as two separate problems.
                if (!unreadable.Contains(name, StringComparer.Ordinal))
                {
                    unreadable.Add(name);
                }
            }
        }

        var once = ASessionAppearsOnce.Apply(sessions, sessions, static (_, all) =>
        {
            var best = all
                .GroupBy(session => (session.Kind, session.Id))
                .ToDictionary(group => group.Key, group => group.Min(session => Precedence(session.Origin)));

            return [.. all.Where(session => Precedence(session.Origin) == best[(session.Kind, session.Id)])];
        });

        var answered = once.Select(LocalFactsOnly).ToList();

        // Sessions, not answers: the answers the collapse dropped leave the count too.
        var counted = DuplicatesCollapseBeforeCounting.Apply(discovered, sessions.Count - answered.Count, static (count, dropped) => count - dropped);

        return new AgentSessionCatalog(answered, unreadable, counted) { OpenBeyondCap = openBeyondCap };
    }

    /// <summary>
    /// The session without the Claude desktop app's facts, unless it was read off this
    /// machine's disk. <see cref="AgentSession.Archived"/> and
    /// <see cref="AgentSession.ScheduledTask"/>, <see cref="AgentSession.DesktopTitle"/>,
    /// <see cref="AgentSession.DesktopSessionId"/>, <see cref="AgentSession.ParentDesktopTitle"/>
    /// and <see cref="AgentSession.Herdr"/> are cleared here, where every source's answer
    /// passes, so unknown stays null.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-the-desktop-records-facts-never-travel</remarks>
    private static AgentSession LocalFactsOnly(AgentSession session)
    {
        return TheDesktopRecordsFactsNeverTravel.Apply(session, session, static (answer, read) =>
        {
            if (read.Origin is AgentSessionOrigin.Local
                || (read.Archived is null && read.ScheduledTask is null && read.DesktopTitle is null && read.DesktopSessionId is null
                    && read.ParentDesktopTitle is null && read.Herdr is null))
            {
                return answer;
            }

            return read with { Archived = null, ScheduledTask = null, DesktopTitle = null, DesktopSessionId = null, ParentDesktopTitle = null, Herdr = null };
        });
    }

    /// <summary>Which answer for one session wins: the files read now, then this
    /// machine's own record of them, then what a machine reported over sync.</summary>
    internal static int Precedence(AgentSessionOrigin origin) => origin switch
    {
        AgentSessionOrigin.Local => 0,
        AgentSessionOrigin.Recorded => 1,
        _ => 2
    };
}
