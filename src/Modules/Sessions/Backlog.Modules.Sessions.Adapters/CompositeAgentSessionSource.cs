using System.Runtime.CompilerServices;

using Backlog.Modules.Sessions.Abstractions;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// Every source of sessions this host composed, answered as one catalog.
/// <para>
/// It exists because a session list stopped having one source. This machine's own
/// readers answer for the environment the app is running in, and the sync slice
/// answers for the environments that reported theirs; both are implementations of
/// <see cref="IAgentSessionSource"/>, which is what that port was shaped for.
/// Merging here rather than in each surface is what makes
/// <c>SessionsPane</c> and the Insights sessions part show the same list
/// without either of them learning that there is more than one place a session can
/// come from.
/// </para>
/// <para>
/// <strong>It lives beside the local readers and takes nothing but this module's
/// own abstractions.</strong> That is the whole of what merging two catalogs
/// needs, and it is the reason this half of the composition is here while the
/// replicated source is in <c>Backlog.Modules.Sync.Adapters</c>: producing a session
/// from a wire record needs the Sync context's published surface, and
/// <c>ModuleBoundaryTests</c> forbids a module UI consuming another module's
/// abstractions. Splitting it this way leaves each half where its dependencies
/// already point, and creates no reference in either direction between the two
/// projects.
/// </para>
/// <para>
/// <strong>The merge is honest about what it could not tell you.</strong>
/// <c>Unreadable</c> is the union and <c>Discovered</c> is the sum, so a source
/// that had to cap its answer keeps the list visibly capped
/// (<see cref="AgentSessionCatalog.Capped"/>) and a folder that could not be read
/// is still named. Taking the maximum of the discovered counts, or reporting only
/// the sources that answered, would each turn a partial list into what reads as a
/// complete one — and <c>.devbook/domain/sessions/features.md</c> makes saying how much was
/// left out the pane's job, which it cannot do from a number that has already been
/// rounded down.
/// </para>
/// <para>
/// <strong>One answer per session: the files, then the record, then sync.</strong>
/// This machine's session records and the replicated source both hold this machine's
/// sessions too, so a session whose transcript was cleaned away is still answered;
/// while the transcript is there, all three can answer for it, and the local reading
/// is the fuller one — a live state, the file as it is now. The others are dropped
/// from the list and from the discovered count, keyed on the agent and the id together
/// (<c>.devbook/domain/sessions/domain.md#session-identity</c>).
/// </para>
/// </summary>
internal sealed class CompositeAgentSessionSource : IAgentSessionSource
{
    /// <summary>
    /// A session appears once in the log, however many records the environment holds for it
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-log</c>, local ADR 0079). The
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
    /// by a Recorded or Replicated answer, and neither is its transcript context reading
    /// (<see cref="AgentSession.Context"/>), which no record keeps either. The effect is
    /// <see cref="LocalFactsOnly"/> clearing them from every answer but a Local one.</summary>
    internal static readonly Effect TheDesktopRecordsFactsNeverTravel =
        Rule.Effect("sessions.session-log.the-desktop-records-facts-never-travel");

    private readonly IReadOnlyList<IAgentSessionSource> _sources;

    internal CompositeAgentSessionSource(IReadOnlyList<IAgentSessionSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        _sources = sources;
    }

    /// <summary>
    /// Every source's answer, concatenated.
    /// <para>
    /// Sequentially rather than in parallel. The sources are a handful of file
    /// reads, and running them together would buy milliseconds at the cost of a
    /// non-deterministic order in a list whose order the grouping then has to
    /// impose anyway — <see cref="AgentSessionGroups"/> sorts by last activity, so
    /// nothing downstream depends on this order, and a test that could not predict
    /// it would have to sort before asserting.
    /// </para>
    /// <para>
    /// A source that throws is not caught here. Each source already decides what
    /// counts as unreadable for it — the local one names the agent folder it could
    /// not open and carries on — so an exception reaching this point is a fault in
    /// a source rather than a fact about the machine, and swallowing it would hide
    /// the one thing worth seeing.
    /// </para>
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

        var once = new StrongBox<List<AgentSession>>(sessions);
        ASessionAppearsOnce.Apply(once, sessions, static (answers, all) =>
        {
            var best = all
                .GroupBy(session => (session.Kind, session.Id))
                .ToDictionary(group => group.Key, group => group.Min(session => Precedence(session.Origin)));

            answers.Value = [.. all.Where(session => Precedence(session.Origin) == best[(session.Kind, session.Id)])];
        });

        var answered = once.Value!.Select(LocalFactsOnly).ToList();

        // Sessions, not answers: the answers the collapse dropped leave the count too.
        var counted = new StrongBox<int>(discovered);
        DuplicatesCollapseBeforeCounting.Apply(counted, sessions.Count - answered.Count, static (count, dropped) => count.Value -= dropped);

        return new AgentSessionCatalog(answered, unreadable, counted.Value) { OpenBeyondCap = openBeyondCap };
    }

    /// <summary>
    /// The session without the Claude desktop app's facts, unless it was read off this
    /// machine's disk. <see cref="AgentSession.Archived"/> and
    /// <see cref="AgentSession.ScheduledTask"/>, <see cref="AgentSession.DesktopTitle"/>,
    /// <see cref="AgentSession.DesktopSessionId"/> and <see cref="AgentSession.ParentDesktopTitle"/> are a reading of the desktop app's own store, which only the Local source opens;
    /// they never travel and a session record keeps no copy, so a Recorded or Replicated
    /// answer that carried one would be carrying something no record could have told it.
    /// Cleared here, where every source's answer passes, so unknown stays null and never
    /// reads as open. <see cref="AgentSession.Herdr"/> is herdr's reading of this machine's
    /// terminals, and is cleared on the same terms, as is <see cref="AgentSession.Context"/>,
    /// a reading of this machine's own transcript that no record keeps.
    /// </summary>
    private static AgentSession LocalFactsOnly(AgentSession session)
    {
        var answered = new StrongBox<AgentSession>(session);
        TheDesktopRecordsFactsNeverTravel.Apply(answered, session, static (answer, read) =>
        {
            if (read.Origin is AgentSessionOrigin.Local
                || (read.Archived is null && read.ScheduledTask is null && read.DesktopTitle is null && read.DesktopSessionId is null
                    && read.ParentDesktopTitle is null && read.Herdr is null && read.Context is null))
            {
                return;
            }

            answer.Value = read with { Archived = null, ScheduledTask = null, DesktopTitle = null, DesktopSessionId = null, ParentDesktopTitle = null, Herdr = null, Context = null };
        });

        return answered.Value!;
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
