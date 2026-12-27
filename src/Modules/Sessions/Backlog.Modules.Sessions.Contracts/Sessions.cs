using JSdotNet.Domain.Entities;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>Which assistant a session belongs to.</summary>
/// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#agent</remarks>
public enum AgentSessionKind
{
    Claude,
    Copilot
}

/// <summary>
/// How far along a session is. Waiting comes from the question relay, never from a file
/// (<see cref="WaitingQuestions.StateWith"/>, local ADR 0094 §8). The pane maps these onto
/// the control library's <c>IntegrationSessionState</c>.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#session-state</remarks>
public enum AgentSessionState
{
    /// <summary>The agent is on the machine now and something moved recently.</summary>
    Running,

    /// <summary>Still registered as live, but nothing has moved for longer than
    /// <see cref="AgentSessionStates.StaleAfter"/>. A left-open window, usually.</summary>
    Stalled,

    /// <summary>Over. Only its record is left.</summary>
    Finished,

    /// <summary>Live, and holding an open waiting question: it asked the person something
    /// and no answer has reached it yet (local ADR 0094 §8). Read in from the question relay
    /// by <see cref="WaitingQuestions.StateWith"/>, never from a file; last, so the
    /// members before it keep their values.</summary>
    Waiting
}

/// <summary>
/// When a live session stops counting as live.
/// <para>
/// The threshold sits here rather than in the control library on that library's
/// own instruction: it says in as many words that Stalled is "computed by the
/// host, never here", because a threshold is a policy and a policy needs a clock.
/// This is the host side of that sentence.
/// </para>
/// </summary>
public static class AgentSessionStates
{
    /// <summary>Half an hour of silence. Long enough that a reader thinking about
    /// a change is not called stalled, short enough that yesterday's forgotten
    /// terminal does not sit in the list claiming to be running.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>Running, or Stalled once the silence has gone on too long. The
    /// clock is passed in rather than read, which is what makes the boundary
    /// testable at all.</summary>
    public static AgentSessionState Of(DateTimeOffset lastActivity, DateTimeOffset now) =>
        now - lastActivity > StaleAfter ? AgentSessionState.Stalled : AgentSessionState.Running;
}

/// <summary>
/// How this device came by a session record. Not a fact about the session: it never
/// travels, so two devices holding one session disagree about it on purpose.
/// <para>
/// Stamped by the source, not derived from <c>EnvironmentId != thisDevice</c>: a record
/// this device pushed and received back names this environment yet arrived over the wire.
/// </para>
/// </summary>
public enum AgentSessionOrigin
{
    /// <summary>Read from this machine's own profile, off the agent's own files.
    /// Re-readable: whatever it says can be checked again by looking.</summary>
    Local,

    /// <summary>Reported by another environment. As true as what that environment
    /// sent and as current as the last sync, which is not the standing a file this
    /// device can open for itself has.</summary>
    Replicated,

    /// <summary>This machine's own session, answered from its session record because
    /// the agent's files say nothing about it — cleaned away, most often.
    /// As true as the last reading that amended the record, and never re-readable.
    /// See <see cref="IAgentSessionRecordStore"/>.</summary>
    Recorded
}

/// <summary>
/// One assistant session, as far as the machine it ran on can describe it. Duration is
/// not a field: a reading derives it from the two timestamps, so it never disagrees with them.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#agent-session</remarks>
/// <param name="Id">The agent's own identifier for the session.</param>
/// <param name="Kind">Which assistant.</param>
/// <param name="EnvironmentId">
/// The stable identifier of the environment this session ran in, as the source stated
/// it. Anything that groups, filters or reconciles sessions keys on this, never on
/// <see cref="Environment"/>.
/// </param>
/// <param name="Environment">
/// The display name of where the session ran; a session discovered locally carries the
/// current machine name (<c>.devbook/domain/sessions/domain.md#environment</c>).
/// </param>
/// <param name="Title">What to call it in a list.</param>
/// <param name="WorkingFolder">Where the agent was working.</param>
/// <param name="Repository">
/// <c>owner/name</c> where the agent recorded it, and null where it did not; never derived
/// from the folder (<c>.devbook/domain/sessions/domain.session-log.md#working-location</c>).
/// </param>
/// <param name="Branch">The branch the agent recorded, where it recorded one.</param>
/// <param name="StartedAt">Null where the agent left nothing to date the start from.</param>
/// <param name="LastActivityAt">Always known — at worst the file's own timestamp.</param>
/// <param name="State">See <see cref="AgentSessionState"/>.</param>
/// <param name="TurnCount">
/// The number of human turns in the whole session, null where the source records none
/// (<c>.devbook/domain/sessions/domain.md#human-turn</c>).
/// </param>
/// <param name="Origin">
/// How this device came by the record; see <see cref="AgentSessionOrigin"/>.
/// </param>
public sealed record AgentSession(
    string Id,
    AgentSessionKind Kind,
    string EnvironmentId,
    string Environment,
    string Title,
    string WorkingFolder,
    string? Repository,
    string? Branch,
    DateTimeOffset? StartedAt,
    DateTimeOffset LastActivityAt,
    AgentSessionState State,
    int? TurnCount,
    AgentSessionOrigin Origin) : IEntity<string>
{
    /// <summary>
    /// The repository this product places the session in — <c>owner/name</c> of the
    /// registered clone its working folder lies inside (<see cref="ISessionRepositoryResolver"/>)
    /// — or null where no registered clone contains it. Resolved on the machine that ran
    /// the session and carried on the wire from there.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one</remarks>
    public string? ResolvedRepository { get; init; }

    /// <summary>
    /// The delivery dashboards' key for the working folder, carried for a session
    /// whose folder did not come with it — a replicated record — or null. A local session
    /// is matched from its folder and the ones above it (<see cref="DeliveryRunWorktrees.KeysUpFrom"/>);
    /// a record carries the folder's own key alone, so no parent folder's name travels.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-a-run-that-names-no-session-joins-by-place-and-time</remarks>
    public string? WorktreeKey { get; init; }

    /// <summary>Where the agent was run from — <c>claude-desktop</c>, <c>cli</c>, … —
    /// where it recorded that, or null.</summary>
    public string? Entrypoint { get; init; }

    /// <summary>The pull requests the session linked itself to, or null where the
    /// reader cannot say: Copilot records none, and an unreadable transcript says
    /// nothing. Empty is a reading that found none.</summary>
    public IReadOnlyList<AgentPullRequest>? PullRequests { get; init; }

    /// <summary>What the session spent per model, on the same null-and-empty terms as
    /// <see cref="PullRequests"/>.</summary>
    public IReadOnlyList<AgentModelUsage>? ModelUsage { get; init; }

    /// <summary>
    /// Whether the Claude desktop app has archived this session: <c>false</c> where its
    /// session store holds a record that says the session is still in its sidebar,
    /// <c>true</c> where the record says it was archived, and null where there is no
    /// record to ask, or the record leaves the flag out. Null is not false: only
    /// <c>false</c> is open (<see cref="AgentSessionView.Open"/>). Never derived from
    /// <see cref="State"/>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-unknown-is-never-open;
    /// .devbook/domain/sessions/domain.session-log.invariants.md#invariant-the-desktop-records-facts-never-travel</remarks>
    public bool? Archived { get; init; }

    /// <summary>
    /// The Claude desktop app's id for the scheduled task this session is a run of, or
    /// null where the session's desktop record names none or there is no record.
    /// <para>
    /// The desktop app's routine schedule, and not <see cref="SessionRow.Schedule"/>,
    /// which is a delivery run's. Local-only on the same terms as <see cref="Archived"/>.
    /// </para>
    /// </summary>
    public string? ScheduledTask { get; init; }

    /// <summary>
    /// The name the Claude desktop app's sidebar shows for this session — the record's
    /// <c>title</c>, whether the app, a tool or the person gave it — or null where the
    /// record names none or there is no record. Shown ahead of <see cref="Title"/>, never
    /// written into it; local-only on the same terms as <see cref="Archived"/>.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-session-row-is-called-what-the-desktop-app-calls-it</remarks>
    public string? DesktopTitle { get; init; }

    /// <summary>
    /// The Claude desktop app's own id for the session — <c>local_&lt;guid&gt;</c>, the id its
    /// session tools take — where its session store holds a record, else null. What the
    /// Manager sends an answer delivery to (local ADR 0094 §9); local-only on the same
    /// terms as <see cref="Archived"/>.
    /// </summary>
    public string? DesktopSessionId { get; init; }

    /// <summary>
    /// The sidebar name of the session that started this one — the desktop record its
    /// <c>spawnedFrom</c> names — or null where none started it or the store holds no
    /// record of that one. What an <c>execute-plan</c> entry titled <c>n - X</c> takes its
    /// plan tag from (<see cref="SessionTitles.Of"/>); local-only on the same terms as
    /// <see cref="Archived"/>.
    /// </summary>
    public string? ParentDesktopTitle { get; init; }

    /// <summary>
    /// The herdr terminal running the session and the state herdr reports for it, where a
    /// herdr terminal on this machine runs it, else null. Read beside the desktop app's
    /// store (<see cref="HerdrAgent"/>); local-only on the same terms as
    /// <see cref="Archived"/>.
    /// </summary>
    public HerdrAgent? Herdr { get; init; }
}

/// <summary>
/// What herdr says one of its agents is doing, in the three words the Backlog app reads
/// it in: herdr's own <c>working</c>, <c>blocked</c> and <c>idle</c> or <c>done</c>.
/// </summary>
public enum HerdrAgentState
{
    /// <summary>herdr's <c>working</c>: the agent is taking a turn.</summary>
    Working,

    /// <summary>herdr's <c>blocked</c>: the agent waits on a person — a question, a
    /// permission prompt or a sign-in.</summary>
    Waiting,

    /// <summary>herdr's <c>idle</c> or <c>done</c>: the agent's turn is over and the
    /// terminal is still open.</summary>
    Idle
}

/// <summary>
/// One Claude Code session running in a herdr terminal on this machine.
/// </summary>
/// <param name="Terminal">herdr's address for the terminal, e.g. <c>t14</c>.</param>
/// <param name="State">What herdr reports the agent is doing.</param>
public sealed record HerdrAgent(string Terminal, HerdrAgentState State);

/// <summary>
/// How many sessions a source will describe per agent: a cap on the length of a list,
/// not a claim about what exists (<see cref="AgentSessionCatalog.Discovered"/>).
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#session-limit</remarks>
public static class AgentSessionLimits
{
    /// <summary>The most recent this many sessions from each agent.</summary>
    public const int PerAgent = 100;

    /// <summary>
    /// How far back a reading <see cref="AgentSessionQuery.Since"/> a horizon is
    /// promised to reach on every source, whatever the per-agent cap. Paired with
    /// <c>SessionInsights.Horizon</c>, which cannot name this constant.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#session-history</remarks>
    public static readonly TimeSpan History = TimeSpan.FromDays(7 * 26);
}

/// <summary>
/// How much of an environment's history one reading describes: <see cref="Newest"/>, the
/// list's, capped per agent, or <see cref="Since"/>, the count's, uncapped. Either can be
/// asked for at a <see cref="Detail"/>.
/// <para>
/// A factory per shape rather than a nullable parameter on the port, so a source cannot
/// mistake "no horizon" for "since forever".
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#session-history; .devbook/domain/sessions/domain.md#reading-depth</remarks>
public sealed record AgentSessionQuery
{
    /// <summary>
    /// A reading since a horizon describes every session active at or after it, however
    /// many there are (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local
    /// ADR 0079). The effect is <see cref="CapOf"/> answering no cap for such a reading, which
    /// the readers hold their lists to.
    /// </summary>
    public static readonly Effect AReadingSinceAHorizonIsNeverCapped =
        Rule.Effect("sessions.session-log.a-reading-since-a-horizon-is-never-capped");

    private AgentSessionQuery(DateTimeOffset? horizon) => Horizon = horizon;

    /// <summary>The most sessions a reader lists for this reading, given the room the
    /// per-agent limit leaves it: that room for <see cref="Newest"/>, and none — null — for a
    /// reading since a horizon.</summary>
    public int? CapOf(int room) =>
        AReadingSinceAHorizonIsNeverCapped.Apply((int?)room, IsNewest, static (held, newest) => newest ? held : null);

    /// <summary>The most recent <see cref="AgentSessionLimits.PerAgent"/> sessions from
    /// each agent, and how many there were before the cap.</summary>
    public static AgentSessionQuery Newest { get; } = new(horizon: null);

    /// <summary>Every session whose last activity is at or after
    /// <paramref name="horizon"/>, uncapped.</summary>
    public static AgentSessionQuery Since(DateTimeOffset horizon) => new(horizon);

    /// <summary>The horizon, or null for the newest-per-agent shape.</summary>
    public DateTimeOffset? Horizon { get; }

    /// <summary>Whether this is the newest-per-agent shape. The other is
    /// <see cref="Horizon"/> being set.</summary>
    public bool IsNewest => Horizon is null;

    /// <summary>How much of each session the reading carries: <see cref="AgentSessionDetail.Full"/>
    /// unless <see cref="TimestampsOnly"/> asked for less.</summary>
    public AgentSessionDetail Detail { get; private init; } = AgentSessionDetail.Full;

    /// <summary>The same shape, at the <see cref="AgentSessionDetail.Timestamps"/>
    /// depth.</summary>
    public AgentSessionQuery TimestampsOnly() => this with { Detail = AgentSessionDetail.Timestamps };
}

/// <summary>How much of each session a reading carries.</summary>
public enum AgentSessionDetail
{
    /// <summary>Everything a source can say about a session, transcripts read.</summary>
    Full,

    /// <summary>
    /// What a source knows without opening a transcript: the session's
    /// <see cref="AgentSession.Id"/>, <see cref="AgentSession.Kind"/>,
    /// <see cref="AgentSession.State"/>, <see cref="AgentSession.StartedAt"/> and
    /// <see cref="AgentSession.LastActivityAt"/>, the same as a full reading gives them.
    /// What only a transcript states is absent, never guessed. Never the reading a
    /// record is built from.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#reading-depth</remarks>
    Timestamps
}

/// <summary>
/// What a source found, what it could not read, and how much there was. An unreadable
/// source is named rather than thrown, so the surface can say which part is missing.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#session-catalog</remarks>
/// <param name="Sessions">What the source will describe: up to
/// <see cref="AgentSessionLimits.PerAgent"/> from each agent for
/// <see cref="AgentSessionQuery.Newest"/>, everything at or after the horizon for
/// <see cref="AgentSessionQuery.Since"/>.</param>
/// <param name="Unreadable">The sources that could not be read, by name.</param>
/// <param name="Discovered">
/// How many sessions the query asked about existed, before any cap, duplicates
/// collapsed (<c>.devbook/domain/sessions/domain.session-log.invariants.md#invariant-duplicates-collapse-before-counting</c>).
/// </param>
public sealed record AgentSessionCatalog(
    IReadOnlyList<AgentSession> Sessions,
    IReadOnlyList<string> Unreadable,
    int Discovered)
{
    /// <summary>
    /// A reading that describes fewer sessions than exist says how many exist
    /// (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR 0079). The
    /// effect is <see cref="Capped"/> saying so whenever <see cref="Discovered"/> is more than
    /// the list holds; <see cref="OpenBeyondCap"/> says which of the list are open ones older
    /// than what the cap dropped.
    /// </summary>
    public static readonly Effect TheLogSaysHowCompleteItIs =
        Rule.Effect("sessions.session-log.the-log-says-how-complete-it-is");

    public static AgentSessionCatalog Empty { get; } = new([], [], 0);

    /// <summary>Whether the cap took anything. Not a comparison a caller should have
    /// to remember the direction of.</summary>
    public bool Capped =>
        TheLogSaysHowCompleteItIs.Apply(false, this, static (_, catalog) => catalog.Discovered > catalog.Sessions.Count);

    /// <summary>
    /// How many of <see cref="Sessions"/> are open in the Claude desktop app and older
    /// than a session the cap dropped — listed only because an open session is never
    /// dropped by the cap (<see cref="AgentSessionViews.IsOpen"/>). Zero for a horizon
    /// reading, which has no cap, and for every source with no desktop record. The other
    /// <c>Sessions.Count - OpenBeyondCap</c> are exactly the most recent ones.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-an-open-session-is-never-dropped-by-the-session-limit</remarks>
    public int OpenBeyondCap { get; init; }
}

/// <summary>
/// Where the sessions on a machine come from. The port; whether it reads local
/// files, asks a registered machine, or answers from a fixture is the host's
/// business.
/// </summary>
public interface IAgentSessionSource
{
    /// <summary>The inventory's reading: <see cref="AgentSessionQuery.Newest"/>.</summary>
    Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default);

    /// <summary>The reading <paramref name="query"/> names. Two members rather than a
    /// defaulted parameter so an implementation has to say what it does with a horizon
    /// instead of quietly answering the capped list to a question about a window.
    /// <para>
    /// The query's <see cref="AgentSessionQuery.Detail"/> is a property and not a third
    /// member, and that is not the same argument lost: a horizon decides which sessions
    /// are answered, and getting it wrong answers the wrong set. A depth only decides
    /// which fields are filled, so an implementation that ignores it answers more than
    /// was asked for, which is still right.
    /// </para></summary>
    Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default);
}

/// <summary>Which sessions the reader wants in front of them at all.</summary>
public enum AgentSessionView
{
    /// <summary>
    /// The ones the reading called live. A Copilot session has only a timeout behind it
    /// (<see cref="AgentSessionStates.StaleAfter"/>), so one running but quiet falls out.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#session-view</remarks>
    Live,

    /// <summary>
    /// The ones the Claude desktop app has not archived — its sidebar, whether or not a
    /// process is running for each: <see cref="AgentSession.Archived"/> is <c>false</c>,
    /// whatever <see cref="AgentSession.State"/> says.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-open-admits-on-the-desktop-record-never-on-state</remarks>
    Open,

    /// <summary>Everything the source described, evidence or not.</summary>
    All
}

/// <summary>
/// Choosing which rows to show: a pure function over the rows it is given, applied
/// before <see cref="AgentSessionGroups"/>. Not a member of <see cref="AgentSessionGrouping"/>,
/// because a grouping never removes a row.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-rows-are-narrowed-before-they-are-grouped</remarks>
public static class AgentSessionViews
{
    /// <summary>
    /// The Open view admits a row on its session's desktop record alone: the archived
    /// flag false, whatever its <c>Session State</c>
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-view</c>, local ADR 0079).
    /// Asked in <see cref="IsOpen"/>; <see cref="IsLive(AgentSessionState)"/> reads state
    /// alone.
    /// </summary>
    public static readonly Guard<AgentSession> OpenAdmitsOnTheDesktopRecordNeverOnState =
        Rule.Guard<AgentSession>(
            "sessions.session-view.open-admits-on-the-desktop-record-never-on-state",
            session => session.Archived is false,
            session => $"The Claude desktop app does not hold session '{session.Id}' open.");

    /// <summary>
    /// The rows this view admits, in the order they were given. Ordering is the
    /// grouping's job; a filter that also sorted would be a second answer to what
    /// "most recently active first" means.
    /// </summary>
    public static IReadOnlyList<SessionRow> Of(IReadOnlyList<SessionRow> rows, AgentSessionView view)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return view switch
        {
            AgentSessionView.Live => [.. rows.Where(row => IsLive(row.State))],
            AgentSessionView.Open => [.. rows.Where(row => row.Session is { } session && IsOpen(session))],

            // The same list back, not a copy of it: All is the absence of a filter,
            // and rebuilding the list would be work done to change nothing.
            _ => rows
        };
    }

    /// <summary>
    /// Whether the reading called this session still going: the one place every surface
    /// asks. Only as true as the state it was handed (see <see cref="AgentSessionView.Live"/>).
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-live-states-need-evidence-of-life</remarks>
    public static bool IsLive(AgentSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return IsLive(session.State);
    }

    /// <summary>The same test over a state alone, which is what a row that may have
    /// no session behind it can offer.</summary>
    public static bool IsLive(AgentSessionState state) =>
        state is AgentSessionState.Running or AgentSessionState.Stalled or AgentSessionState.Waiting;

    /// <summary>
    /// Whether the session counts as an agent working: Running or Stalled, and, in a herdr
    /// terminal, only while herdr says <see cref="HerdrAgentState.Working"/>. An idle herdr
    /// terminal stays open with its turn over, where the desktop app would have ended the
    /// process.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#capacity-reading</remarks>
    public static bool IsWorking(AgentSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return session.State is AgentSessionState.Running or AgentSessionState.Stalled
            && session.Herdr is null or { State: HerdrAgentState.Working };
    }

    /// <summary>
    /// Whether the Claude desktop app holds this session open: its desktop record says
    /// it is not archived. Null — no record — is not open, so a surface asking here
    /// never reads an unknown as an answer.
    /// </summary>
    public static bool IsOpen(AgentSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        return OpenAdmitsOnTheDesktopRecordNeverOnState.Check(session);
    }

    /// <summary>What a view is called on screen. Here rather than in the pane, for
    /// the reason <see cref="AgentSessionGroups.Label(AgentSessionKind)"/> is: a
    /// control and a sentence about it cannot disagree if there is one word.</summary>
    public static string Label(AgentSessionView view) => view switch
    {
        AgentSessionView.Live => "Live",
        AgentSessionView.Open => "Open",
        _ => "All"
    };
}

/// <summary>
/// One environment a reading holds a record of, as a filter can offer it.
/// </summary>
/// <param name="Id">The environment's stable identifier — what a narrowing keys on.
/// Not the name: a machine can be renamed and two can share a name, so a filter
/// keyed on the name would quietly merge or split what it is filtering.</param>
/// <param name="Name">What a person recognises in a list: the name the environment's
/// most recent session carries, so a renamed machine is offered under the name it
/// has now.</param>
public sealed record AgentSessionEnvironment(string Id, string Name);

/// <summary>
/// Narrowing a set of rows to one environment, and saying which environments there
/// are to narrow to. A pure function over the rows it is given, like
/// <see cref="AgentSessionViews"/>: it removes rows, never reorders them. The options
/// are read off the Environment grouping, so they and its sections cannot disagree.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-rows-are-narrowed-before-they-are-grouped</remarks>
public static class AgentSessionEnvironments
{
    /// <summary>
    /// Narrowing by environment keys on the <c>EnvironmentId</c>, never on the display name
    /// (<c>.devbook/domain/sessions/domain.invariants.md#session-grouping</c>, local ADR
    /// 0079): asked of each row in <see cref="On"/>. The Environment grouping in
    /// <see cref="AgentSessionGroups"/> keys on the same id.
    /// </summary>
    public static readonly Guard<(SessionRow Row, string EnvironmentId)> AnEnvironmentIsToldApartByItsId =
        Rule.Guard<(SessionRow Row, string EnvironmentId)>(
            "sessions.session-grouping.an-environment-is-told-apart-by-its-id",
            pair => string.Equals(pair.Row.EnvironmentId, pair.EnvironmentId, StringComparison.Ordinal),
            pair => $"Row '{pair.Row.Id}' is on environment '{pair.Row.EnvironmentId}', not '{pair.EnvironmentId}'.");

    /// <summary>
    /// Every environment these sessions name, in the order a grouping by environment
    /// draws its sections: by name, then by id. Read off <see cref="AgentSessionGroups"/>
    /// deliberately, so a filter option and the section heading it corresponds to are
    /// one derivation rather than two that only have to drift once.
    /// </summary>
    public static IReadOnlyList<AgentSessionEnvironment> Of(IReadOnlyList<SessionRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        return
        [
            .. AgentSessionGroups.Of(rows, AgentSessionGrouping.Environment)
                .Select(group => new AgentSessionEnvironment(
                    group.Rows[0].EnvironmentId,
                    // The heading is the name the newest row carries, and it can be
                    // blank the way any wire field can. An option with an empty label
                    // is one a reader cannot tell from "All machines" above it, so
                    // the id stands in: it at least identifies what it narrows to.
                    string.IsNullOrWhiteSpace(group.Name) ? group.Rows[0].EnvironmentId : group.Name))
        ];
    }

    /// <summary>
    /// The rows on one environment, in the order they were given, or every row when
    /// no environment is named. Keyed on the id, ordinally, because that is how
    /// <see cref="AgentSessionGroups"/> decides which section a row is in.
    /// </summary>
    public static IReadOnlyList<SessionRow> On(IReadOnlyList<SessionRow> rows, string? environmentId)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // The same list back, not a copy of it: no environment is the absence of a
        // filter, the same way AgentSessionView.All is.
        if (string.IsNullOrWhiteSpace(environmentId)) return rows;

        return [.. rows.Where(row => AnEnvironmentIsToldApartByItsId.Check((row, environmentId)))];
    }
}

/// <summary>How the reader wants the list carved up.</summary>
public enum AgentSessionGrouping
{
    /// <summary>One flat list, most recently active first.</summary>
    None,

    /// <summary>A section per machine.</summary>
    Environment,

    /// <summary>A section per assistant.</summary>
    Kind,

    /// <summary>The live sessions first, then the finished ones by the day they were
    /// last active on the reader's clock: earlier today, yesterday, earlier this
    /// week, older.</summary>
    When,

    /// <summary>A section per repository, by the one the row shows.</summary>
    Repository,

    /// <summary>A section per plan tag (<see cref="SessionTitles"/>): the plan's
    /// session, then its runs, then its entries by step; the rows of no plan last.</summary>
    Plan,

    /// <summary>A section per <see cref="SessionPurpose"/>, in the order it declares.</summary>
    Purpose
}

/// <summary>
/// One section of a grouped list. <c>Name</c> is null for the ungrouped case, so a
/// caller renders sections and never has to branch on the grouping again. <c>Key</c> is
/// what made the section one section — the environment id, the kind's name, null when
/// nothing grouped — so a renderer keys on it, never on the heading two machines can share.
/// </summary>
public sealed record AgentSessionGroup(string? Name, IReadOnlyList<SessionRow> Rows, string? Key = null);

/// <summary>
/// Carving the list up. A pure function over the rows it is given: no I/O, no
/// clock, no state — which is what lets the grouping be tested without a
/// filesystem underneath it, and what keeps the pane from growing a second
/// definition of "by type".
/// </summary>
public static class AgentSessionGroups
{
    // The Session Grouping rules (.devbook/domain/sessions/domain.invariants.md
    // #session-grouping, local ADR 0079).

    /// <summary>Every row handed to a grouping comes out in exactly one section: the
    /// Repository grouping closes with a <see cref="NoRepository"/> section rather than
    /// leave those rows out. The effect is that closing section, in <see cref="Of(IReadOnlyList{SessionRow}, AgentSessionGrouping, DateTimeOffset, TimeZoneInfo)"/>.</summary>
    public static readonly Effect GroupingNeverRemovesARow =
        Rule.Effect("sessions.session-grouping.grouping-never-removes-a-row");

    /// <summary>Under When, a live row sits in Live now before anything else is asked of
    /// it, so a standing session leaves Standing only while it runs. The effect is that
    /// placing, in the When grouping.</summary>
    public static readonly Effect AStandingSessionLeavesStandingOnlyWhileItRuns =
        Rule.Effect("sessions.session-grouping.a-standing-session-leaves-standing-only-while-it-runs");

    /// <summary>Under When, a row's day and today are both read in the reader's zone, from
    /// the moment the list was read that the caller hands in. The effect is that reading,
    /// in the When grouping.</summary>
    public static readonly Effect ARowsDayIsReadAgainstTheMomentTheListWasRead =
        Rule.Effect("sessions.session-grouping.a-rows-day-is-read-against-the-moment-the-list-was-read");

    /// <summary>
    /// Sections in a stable order, never by size — machines by name, assistants in the
    /// order <see cref="AgentSessionKind"/> declares — each most recently active first.
    /// The moment and zone <see cref="AgentSessionGrouping.When"/> reads come from
    /// <paramref name="clock"/> (.devbook/architecture/adr/guidelines/0007-application-layer.md), the system's when not given.
    /// </summary>
    public static IReadOnlyList<AgentSessionGroup> Of(
        IReadOnlyList<SessionRow> rows,
        AgentSessionGrouping grouping,
        TimeProvider? clock = null)
    {
        var time = clock ?? TimeProvider.System;
        return Of(rows, grouping, time.GetUtcNow(), time.LocalTimeZone);
    }

    /// <summary>
    /// The same sections, against a clock and a time zone — the two things
    /// <see cref="AgentSessionGrouping.When"/> needs and no other grouping reads.
    /// <para>
    /// The day a finished session lands in is the reader's day: "yesterday" means
    /// the day before the one on the reader's own clock, not UTC's. The clock is the
    /// moment the list was read rather than the moment it is drawn, so a press in the
    /// filter bar never moves a row from one day into another.
    /// </para>
    /// </summary>
    public static IReadOnlyList<AgentSessionGroup> Of(
        IReadOnlyList<SessionRow> rows,
        AgentSessionGrouping grouping,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(zone);

        var ordered = rows.OrderByDescending(row => row.LastActivityAt).ToList();

        return grouping switch
        {
            // Keyed by the environment's id and named after it, which are two
            // deliberately different things. The id is what makes a section one
            // environment: a name cannot, because a machine can be renamed and two
            // machines can share a name, and both of those turn into a section that is
            // either split or merged for no reason a reader could see. The heading is
            // then the name the most recent session in the section carries, so a
            // renamed machine shows the name it has now rather than the one it had when
            // its oldest session was recorded. Locally the two keys coincide and
            // nothing on screen moves; the difference is the point of having an id at
            // all. Sections still sort by name, as the summary above promises.
            AgentSessionGrouping.Environment =>
            [
                .. ordered
                    .GroupBy(row => row.EnvironmentId, StringComparer.Ordinal)
                    .Select(group => new AgentSessionGroup(group.First().Environment, [.. group], group.Key))
                    .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(group => group.Key, StringComparer.Ordinal)
            ],
            AgentSessionGrouping.Kind =>
            [
                .. ordered
                    .GroupBy(row => row.Kind)
                    .OrderBy(group => group.Key)
                    .Select(group => new AgentSessionGroup(Label(group.Key), [.. group], group.Key.ToString()))
            ],
            AgentSessionGrouping.When => ByWhen(ordered, now, zone),

            // Keyed case-blind, because an owner/name is: JSdotNet/Backlog and
            // jsdotnet/backlog are one repository written twice. Named after the
            // spelling the most recent row carries, as a machine's section is. The
            // rows that name no repository close the list in a section of their
            // own — last, because they are the ones a reader is least likely to be
            // looking for, and kept, because grouping never hides a row.
            AgentSessionGrouping.Repository => ByRepository(ordered),
            AgentSessionGrouping.Plan => ByPlan(ordered),

            // In the order SessionPurpose declares, which is the order the filter offers.
            AgentSessionGrouping.Purpose =>
            [
                .. ordered
                    .GroupBy(row => SessionTitles.Of(row).Purpose)
                    .OrderBy(group => group.Key)
                    .Select(group => new AgentSessionGroup(SessionTitles.Label(group.Key), [.. group], group.Key.ToString()))
            ],
            _ => ordered.Count == 0 ? [] : [new AgentSessionGroup(null, ordered)]
        };
    }

    /// <summary>The heading over the rows that name no repository.</summary>
    public const string NoRepository = "No repository";

    /// <summary>The heading over the rows that belong to no plan, under
    /// <see cref="AgentSessionGrouping.Plan"/>.</summary>
    public const string NotPartOfAPlan = "Not part of a plan";

    /// <summary>The heading of the When section that opens the list with the standing
    /// sessions (<see cref="SessionTitles.IsStanding"/>).</summary>
    public const string Standing = "Standing";

    /// <summary>The key of the When section <see cref="Standing"/> heads.</summary>
    public const string StandingKey = "standing";

    /// <summary>
    /// What a Plan section's key starts with, before the bare tag lower-cased. A tag is
    /// free text a title writes, so a bare one could be <c>scheduled</c> and collide with
    /// <see cref="ScheduledKey"/>, the section <see cref="ScheduledApart"/> closes the
    /// list with; under its own prefix it cannot.
    /// </summary>
    public const string PlanKeyPrefix = "plan/";

    /// <summary>The bare tag a Plan section's key names, or null for a key that is
    /// not a Plan section's.</summary>
    public static string? PlanTagOf(string? key) =>
        key is not null && key.StartsWith(PlanKeyPrefix, StringComparison.Ordinal) ? key[PlanKeyPrefix.Length..] : null;

    // Keyed on the bare tag case-blind — an entry writes "foo:1", a run "+foo:execute-plan",
    // and both are one plan. Inside a section the plan's own session leads, its runs
    // follow and its entries close it by step; a stable sort keeps recency within each.
    private static IReadOnlyList<AgentSessionGroup> ByPlan(IReadOnlyList<SessionRow> ordered)
    {
        static int Rank(SessionPurpose purpose) => purpose switch
        {
            SessionPurpose.Plan => 0,
            SessionPurpose.PlanRun => 1,
            _ => 2
        };

        var tagged = ordered.Where(row => SessionTitles.Of(row).PlanTag is not null).ToList();
        var untagged = ordered.Where(row => SessionTitles.Of(row).PlanTag is null).ToList();

        return
        [
            .. tagged
                .GroupBy(row => SessionTitles.Of(row).PlanTag!.ToLowerInvariant(), StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new AgentSessionGroup(
                    "+" + SessionTitles.Of(group.First()).PlanTag,
                    [
                        .. group
                            .OrderBy(row => Rank(SessionTitles.Of(row).Purpose))
                            .ThenBy(row => SessionTitles.Of(row).Step ?? 0)
                    ],
                    PlanKeyPrefix + group.Key)),
            .. untagged.Count > 0
                ? [new AgentSessionGroup(NotPartOfAPlan, untagged)]
                : Array.Empty<AgentSessionGroup>()
        ];
    }

    /// <summary>The heading over the desktop app's scheduled runs; see
    /// <see cref="ScheduledApart"/>.</summary>
    public const string Scheduled = "Scheduled";

    /// <summary>The key of the section <see cref="ScheduledApart"/> closes the list
    /// with, which a surface keys its fold on.</summary>
    public const string ScheduledKey = "scheduled";

    /// <summary>
    /// The same sections, with every row whose session is a scheduled task's run
    /// (<see cref="AgentSession.ScheduledTask"/>) taken out of the section it was in and
    /// put in one trailing <see cref="Scheduled"/> section, most recently active first.
    /// A step after the grouping, so it applies under every grouping. It moves rows and
    /// never drops one; a section left empty is dropped.
    /// </summary>
    public static IReadOnlyList<AgentSessionGroup> ScheduledApart(IReadOnlyList<AgentSessionGroup> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        static bool IsScheduled(SessionRow row) => !string.IsNullOrWhiteSpace(row.Session?.ScheduledTask);

        if (!sections.Any(section => section.Rows.Any(IsScheduled))) return sections;

        return
        [
            .. sections
                .Select(section => section with { Rows = [.. section.Rows.Where(row => !IsScheduled(row))] })
                .Where(section => section.Rows.Count > 0),
            new AgentSessionGroup(
                Scheduled,
                [.. sections.SelectMany(section => section.Rows).Where(IsScheduled).OrderByDescending(row => row.LastActivityAt)],
                ScheduledKey)
        ];
    }

    /// <summary>The heading over the loop sessions; see <see cref="AgentsFirst"/>.</summary>
    public const string Agents = "Agents";

    /// <summary>The key of the section <see cref="AgentsFirst"/> opens the list with.</summary>
    public const string AgentsKey = "agents";

    /// <summary>
    /// The same sections, with every loop session — a row whose title reads
    /// <see cref="SessionPurpose.Agent"/> — taken out of the section it was in and put in
    /// one leading <see cref="Agents"/> section, in the order the sections held them
    /// (local ADR 0094 §14). A step after <see cref="ScheduledApart"/>; it moves rows and
    /// never drops one. A section it took nothing from is the same instance, so a surface
    /// that tells the Scheduled section by reference still can.
    /// </summary>
    public static IReadOnlyList<AgentSessionGroup> AgentsFirst(IReadOnlyList<AgentSessionGroup> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        static bool IsAgent(SessionRow row) => SessionTitles.Of(row).Purpose is SessionPurpose.Agent;

        if (!sections.Any(section => section.Rows.Any(IsAgent))) return sections;

        return
        [
            new AgentSessionGroup(Agents, [.. sections.SelectMany(section => section.Rows).Where(IsAgent)], AgentsKey),
            .. sections
                .Select(section => section.Rows.Any(IsAgent) ? section with { Rows = [.. section.Rows.Where(row => !IsAgent(row))] } : section)
                .Where(section => section.Rows.Count > 0)
        ];
    }

    /// <summary>The When buckets, in the order the list shows them: key and heading.</summary>
    private static readonly (string Key, string Name)[] WhenBuckets =
    [
        (StandingKey, Standing),
        ("live", "Live now"),
        ("today", "Earlier today"),
        ("yesterday", "Yesterday"),
        ("week", "Past week"),
        ("older", "Older")
    ];

    private static IReadOnlyList<AgentSessionGroup> ByRepository(IReadOnlyList<SessionRow> ordered)
    {
        var sections = new List<AgentSessionGroup>(
            ordered
                .Where(row => row.Repository is not null)
                .GroupBy(row => row.Repository!, StringComparer.OrdinalIgnoreCase)
                .Select(group => new AgentSessionGroup(group.First().Repository, [.. group], group.First().Repository))
                .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase));

        GroupingNeverRemovesARow.Apply(sections, ordered, static (kept, rows) =>
        {
            if (rows.Any(row => row.Repository is null))
                kept.Add(new AgentSessionGroup(NoRepository, [.. rows.Where(row => row.Repository is null)]));
        });

        return sections;
    }

    /// <summary>The day <paramref name="at"/> falls on: in the reader's
    /// <paramref name="zone"/>, by <see cref="ARowsDayIsReadAgainstTheMomentTheListWasRead"/>.</summary>
    private static DateOnly DayOf(DateTimeOffset at, TimeZoneInfo zone)
    {
        var day = ARowsDayIsReadAgainstTheMomentTheListWasRead.Apply(at.UtcDateTime.Date, (at, zone), static (_, moment) =>
            TimeZoneInfo.ConvertTime(moment.at, moment.zone).Date);

        return DateOnly.FromDateTime(day);
    }

    private static IReadOnlyList<AgentSessionGroup> ByWhen(IReadOnlyList<SessionRow> ordered, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DayOf(now, zone);

        // Live is the session's state and not its day: a session stalled since
        // yesterday is still the one a reader opening this list is looking for. A
        // standing session (an artifact, a plan, a hold …) is kept above the days
        // until it is archived, and sits in Live now only while it runs.
        string Bucket(SessionRow row)
        {
            var live = AStandingSessionLeavesStandingOnlyWhileItRuns.Apply(false, row.State, static (_, state) =>
                AgentSessionViews.IsLive(state));

            if (live) return "live";
            if (SessionTitles.IsStanding(SessionTitles.Of(row).Purpose)) return StandingKey;

            var day = DayOf(row.LastActivityAt, zone);
            var daysAgo = today.DayNumber - day.DayNumber;

            return daysAgo switch
            {
                <= 0 => "today",
                1 => "yesterday",
                < 7 => "week",
                _ => "older"
            };
        }

        var byBucket = ordered.ToLookup(Bucket, StringComparer.Ordinal);

        return
        [
            .. WhenBuckets
                .Where(bucket => byBucket[bucket.Key].Any())
                .Select(bucket => new AgentSessionGroup(bucket.Name, [.. byBucket[bucket.Key]], bucket.Key))
        ];
    }

    /// <summary>What an assistant is called on screen. Here rather than in the
    /// pane, so a group heading and a row's own cell cannot disagree.</summary>
    public static string Label(AgentSessionKind kind) => kind switch
    {
        AgentSessionKind.Claude => "Claude",
        AgentSessionKind.Copilot => "Copilot",
        _ => kind.ToString()
    };
}
