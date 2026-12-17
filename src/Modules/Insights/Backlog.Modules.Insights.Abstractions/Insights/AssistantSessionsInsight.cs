namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>
/// One row of the longest-sessions list: a session and how long an agent produced in it
/// inside the window.
/// </summary>
/// <param name="Id">The session's own identifier, the row's key.</param>
/// <param name="Title">What the Sessions pane calls it, or null where the source had no
/// title to offer.</param>
/// <param name="Repository">The repository band the session falls in — the configured
/// alias where there is one — or null where it records no repository and sits in no
/// registered clone.</param>
/// <param name="Model">The model the session spent the most output tokens on, or null
/// where it recorded no usage.</param>
/// <param name="Prompts">How many human turns the person took, or null where the source
/// could not count them.</param>
/// <param name="ActiveTime">How long an agent was producing in this session, clipped to
/// the window.</param>
/// <param name="LastActivityAt">When the session last moved.</param>
/// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
public sealed record LongestSession(
    string Id,
    string? Title,
    string? Repository,
    string? Model,
    int? Prompts,
    TimeSpan ActiveTime,
    DateTimeOffset LastActivityAt);

/// <summary>
/// One row of the sessions breakdown — a machine when every machine is in view, an
/// assistant when one machine is focused. One type for both, so the arithmetic lives once.
/// </summary>
/// <param name="Key">
/// The row's key: the machine's stable id, or the assistant's label once a machine is
/// focused. Two machines can share a <paramref name="Name"/>, and Blazor's keyed diff
/// throws on a duplicate key (.devbook/domain/sessions/domain.invariants.md#invariant-an-environment-is-told-apart-by-its-id).
/// </param>
/// <param name="Name">The machine or the assistant this row is about.</param>
/// <param name="Sessions">How many sessions the row covers.</param>
/// <param name="ActiveTime">How long an agent was producing in this row's sessions,
/// clipped to the window. Concurrent sessions are summed, so this can exceed the
/// window.</param>
/// <param name="LastActivityAt">The most recent moment anything moved in this row.</param>
public sealed record AssistantSessionRow(
    string Key,
    string Name,
    int Sessions,
    TimeSpan ActiveTime,
    DateTimeOffset? LastActivityAt)
{
    /// <summary>
    /// Time in this row's sessions in which the agent had stopped and the next thing to
    /// happen was a prompt. Zero for an assistant that records no prompt boundary, which
    /// is a limit of its records, not a claim that nobody waited.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
    public TimeSpan Waiting { get; init; }
}

/// <summary>
/// What the assistants have been doing on the scoped machines, over the scoped window.
/// Every figure is a floor, not a total, while <see cref="Capped"/> is true or
/// <see cref="Unreadable"/> is non-empty.
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/features.md#say-how-much-was-left-out</remarks>
/// <param name="Sessions">How many sessions touched the window.</param>
/// <param name="ActiveTime">
/// Agent-hours an agent was producing inside the window, over the scoped machines:
/// concurrent sessions are summed, so this can exceed the window. Off the same sweep as
/// <see cref="ActivityByHour"/>, so the two agree over the same days.
/// </param>
/// <param name="LastActivityAt">The most recent activity in the scoped set, or null
/// when there was none.</param>
/// <param name="WithoutActivity">
/// How many of <paramref name="Sessions"/> left no parsable activity record — no
/// transcript, an unparsable one, or stretches all outside the horizon — and so added
/// nothing to <paramref name="ActiveTime"/>.
/// </param>
/// <param name="Capped">Whether the source could not reach as far back as the window
/// asked.</param>
/// <param name="Unreadable">The sources that could not be read, by name.</param>
/// <param name="Breakdown">Per machine when every machine is in view, per assistant
/// when one is focused. Ordered by sessions descending, then by name.</param>
public sealed record AssistantSessionsInsight(
    int Sessions,
    TimeSpan ActiveTime,
    DateTimeOffset? LastActivityAt,
    int WithoutActivity,
    bool Capped,
    IReadOnlyList<string> Unreadable,
    IReadOnlyList<AssistantSessionRow> Breakdown)
{
    /// <summary>
    /// How many sessions fell in each ISO week of the window, oldest first, one point
    /// per week whether anything happened in it or not.
    /// <para>
    /// A session is counted in the week it last moved, the only instant every session has,
    /// so a session across a week boundary is one mark in the later week.
    /// </para>
    /// <para>
    /// An init property, not a constructor parameter: fixtures and adapters construct this
    /// record positionally, and the same holds for every init property below.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-session-always-has-a-last-activity</remarks>
    public IReadOnlyList<InsightPoint> SessionsPerWeek { get; init; } = [];

    /// <summary>
    /// The mean number of prompts a person sent per session, over the sessions in the
    /// window that carry a count — or null when none of them does. A session without a
    /// count is skipped, never averaged in as zero; <see cref="SessionsWithPrompts"/> is
    /// the denominator.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-a-missing-figure-is-not-drawn-as-zero</remarks>
    public decimal? PromptsPerSession { get; init; }

    /// <summary>
    /// How many of <see cref="Sessions"/> carried a prompt count and so contributed to
    /// <see cref="PromptsPerSession"/>. The denominator, carried so the sentence under
    /// the tile can name it rather than leaving a reader to assume the mean covers every
    /// session in the count beside it.
    /// </summary>
    public int SessionsWithPrompts { get; init; }

    /// <summary>
    /// The mean prompts per counted session in each ISO week of the window, oldest first
    /// and one point per week, bucketed exactly as <see cref="SessionsPerWeek"/> is —
    /// on the week the session last moved. A week with no counted session is a zero point,
    /// not a gap, since a gap draws the weeks either side as consecutive.
    /// </summary>
    public IReadOnlyList<InsightPoint> PromptsPerSessionPerWeek { get; init; } = [];

    /// <summary>
    /// Time inside the window in which a run had ended and the next thing to happen was
    /// a prompt. Summed over concurrent sessions as <see cref="ActiveTime"/> is; Claude's
    /// alone, since Copilot records no wait.
    /// <para>
    /// A wait counts in full however long it ran; clamping it would add a second arguable
    /// constant beside the one that ends a run.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
    public TimeSpan Waiting { get; init; }

    /// <summary>
    /// The 168 cells of the latest calendar week in <see cref="Grids"/>, oldest day first and hour 00
    /// first within a day — or empty when the scoped set has no parsable activity at
    /// all. Otherwise every cell is present: an hour nobody worked is a zero, never a gap.
    /// <para>
    /// The one figure here that does not follow the period control, so the part labels
    /// the grid with its week.
    /// </para>
    /// </summary>
    public IReadOnlyList<ActivityHour> ActivityByHour { get; init; } = [];

    /// <summary>
    /// How many distinct sessions ran on each of the grid's days, oldest first, and empty
    /// exactly when <see cref="ActivityByHour"/> is. Kept apart from the hours: an hour is
    /// "how many at once", so summing a day's hours counts a long session once per hour.
    /// </summary>
    public IReadOnlyList<ActivityDay> ActivityByDay { get; init; } = [];

    /// <summary>
    /// The most sessions that were producing at one instant anywhere in the window, and
    /// the local hour that first happened in — or null when nothing produced. Producing,
    /// not open: a session in a wait does not count.
    /// <para>
    /// Off <see cref="ActivityByHour"/>'s sweep, so the tile and the grid agree. It follows
    /// the period control and the grid does not, so the peak may fall outside the grid.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#activity-run</remarks>
    public ConcurrencyPeak? MostSessionsAtOnce { get; init; }

    /// <summary>
    /// The most agents the sessions had spawned and running at one instant anywhere in the
    /// window, and the local hour that first happened in — or null when none was spawned.
    /// Claude's alone, because Copilot spawns none.
    /// <para>
    /// Swept apart from the sessions: a subagent always overlaps the session that spawned
    /// it, so one sweep would double-count. Neither this nor
    /// <see cref="MostSessionsAtOnce"/> bounds the other; never divide them.
    /// </para>
    /// </summary>
    public ConcurrencyPeak? MostAgentsAtOnce { get; init; }

    /// <summary>
    /// The agent-hours of <see cref="ActiveTime"/> cut by ISO week of the window, oldest
    /// first and one point per week, in hours — or empty exactly when
    /// <see cref="SessionsPerWeek"/> is. A week nobody worked is a zero point.
    /// <para>
    /// Bucketed on where the hours were, not on the session: each hour cell of
    /// <see cref="ActiveTime"/>'s sweep goes in the ISO week of its UTC start, so the
    /// columns add up to the tile, and a run across midnight Sunday spans two columns.
    /// </para>
    /// </summary>
    public IReadOnlyList<InsightPoint> ActiveTimePerWeek { get; init; } = [];

    /// <summary>
    /// <see cref="ActiveTimePerWeek"/> on the calendar's ISO weeks in UTC — the weeks the
    /// productivity series are drawn on, Monday to Sunday — whatever the usage reset is,
    /// labelled <c>W41</c>, the last point the week today falls in. What the weekly brief
    /// reads, because it reports a Monday-to-Sunday week. Read out of the same sweep, so
    /// over the same window the two series sum to the same hours.
    /// </summary>
    public IReadOnlyList<InsightPoint> ActiveTimePerCalendarWeek { get; init; } = [];

    /// <summary><see cref="SessionsPerWeek"/> on the weeks of
    /// <see cref="ActiveTimePerCalendarWeek"/>, bucketed on the same last activity.</summary>
    public IReadOnlyList<InsightPoint> SessionsPerCalendarWeek { get; init; } = [];

    /// <summary>
    /// <see cref="Waiting"/> cut by ISO week, in hours, on exactly
    /// <see cref="ActiveTimePerWeek"/>'s terms: the hours of a wait go in the weeks they
    /// were waited, so a gap that ran over a weekend is in the weekend's week even when
    /// the prompt that ended it arrived in the next one. Sums to the tile. Copilot's
    /// sessions contribute nothing here for the reason the tile already gives.
    /// </summary>
    public IReadOnlyList<InsightPoint> WaitingPerWeek { get; init; } = [];

    /// <summary>
    /// The most sessions producing at one instant inside each ISO week of the window,
    /// oldest first and one point per week — a maximum per column, never a sum, and
    /// zero for a week in which nothing produced. Off <see cref="MostSessionsAtOnce"/>'s
    /// sweep, so the tile is the tallest column. Never stacked on
    /// <see cref="MostAgentsAtOncePerWeek"/>.
    /// </summary>
    public IReadOnlyList<InsightPoint> MostSessionsAtOncePerWeek { get; init; } = [];

    /// <summary>
    /// The most spawned agents running at one instant inside each ISO week, on
    /// <see cref="MostSessionsAtOncePerWeek"/>'s terms and off the agents' own sweep —
    /// never merged with the sessions', for the reason <see cref="MostAgentsAtOnce"/>
    /// gives. Claude's alone, because Copilot spawns none.
    /// </summary>
    public IReadOnlyList<InsightPoint> MostAgentsAtOncePerWeek { get; init; } = [];

    /// <summary>
    /// The weekly series again, one row per repository band, ordered by producing time
    /// descending and then by name — or empty exactly when <see cref="SessionsPerWeek"/>
    /// is.
    /// <para>
    /// A band is a configured repository by its alias, every unconfigured one folded
    /// together, or every session with none — which holds every Claude session outside a
    /// registered clone. Only this follows the repository scope; with repositories in
    /// focus the folded rows are out and the totals stay whole.
    /// </para>
    /// <para>
    /// The rows' hours add up to <see cref="ActiveTimePerWeek"/> when nothing is in
    /// focus; the rows' peaks do not add up, so a surface that stacks them says so.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#working-location</remarks>
    public IReadOnlyList<RepositoryWeekly> ByRepository { get; init; } = [];

    /// <summary>
    /// Which week this insight is cut into — the reset the person configured, the one
    /// the assistant's records last reported, or the calendar fallback — and how to say
    /// it. Every weekly series here and every grid below is on this cut.
    /// </summary>
    public UsageWeekInfo Week { get; init; } = new(WeekSource.Calendar, null);

    /// <summary>
    /// One <see cref="WeekGrid"/> per week of the window, oldest first, on exactly the
    /// buckets the weekly series are drawn on — so a column a reader picks names a
    /// grid. Empty exactly when <see cref="ActivityByHour"/> is; that one and
    /// <see cref="ActivityByDay"/> are the last grid here, kept for the reader who has
    /// picked nothing.
    /// </summary>
    public IReadOnlyList<WeekGrid> Grids { get; init; } = [];

    /// <summary>
    /// How many times inside the window the assistant refused a request against an
    /// allowance, by kind — the tile beside the peaks. Claude's alone, because Copilot
    /// records none, and counted where the refusal was written, so a five-hour refusal
    /// and the wait it started are two different facts about the same minute.
    /// </summary>
    public LimitHitCounts LimitHits { get; init; } = new(0, 0);

    /// <summary>
    /// The gap that ends a run, as the source reported it. Carried so the footnote can
    /// name the source's number rather than keeping a second copy of it: the answer
    /// moves under this constant, so a surface quoting a stale copy of it would be
    /// explaining one figure with another figure's threshold.
    /// </summary>
    public TimeSpan IdleAfter { get; init; }

    /// <summary>
    /// Tokens the scoped sessions spent, summed over the ones that recorded any — or
    /// null when none of them did.
    /// <para>
    /// Over the sessions that carry usage only, on <see cref="PromptsPerSession"/>'s rule:
    /// a session without it is "nothing to count from", never zero, and
    /// <see cref="SessionsWithUsage"/> travels beside this so the surface can say the
    /// figure is partial. The owner sessions' own spend; spawned agents are not in it.
    /// </para>
    /// </summary>
    public TokenTotals? Tokens { get; init; }

    /// <summary>How many of <see cref="Sessions"/> recorded their token usage — the
    /// denominator <see cref="Tokens"/> is over.</summary>
    public int SessionsWithUsage { get; init; }

    /// <summary>
    /// Output tokens per week of the window, one row per model, ordered by total
    /// descending — or empty when no session recorded usage. Bucketed on the week the
    /// session last moved, the only week every session has, as
    /// <see cref="SessionsPerWeek"/> is: the usage carries no instant of its own. Does
    /// not follow the repository scope, on the totals' precedent.
    /// </summary>
    public IReadOnlyList<WeeklyBand> TokensByModel { get; init; } = [];

    /// <summary>What the row of agent-active time no model can be named for is called:
    /// the session recorded no token usage, or its record is not in the reading.</summary>
    public const string ModelUnrecordedName = "Model not recorded";

    /// <summary>
    /// Agent-active hours per week of the window, one row per model — the Sessions
    /// chart's By model cut on hours (AC20). A session's producing time goes to the model
    /// that wrote most of its output; a session that recorded no usage goes to
    /// <see cref="ModelUnrecordedName"/>, which is always last. Cut from the same sweep as
    /// <see cref="ActiveTimePerWeek"/> over disjoint sets of sessions, so the rows add up to
    /// it column for column. Follows the machine filter, not the repository scope, on the
    /// totals' precedent.
    /// </summary>
    public IReadOnlyList<WeeklyBand> ActiveTimeByModel { get; init; } = [];

    /// <summary>
    /// The same output tokens cut by repository band instead of by model, with the
    /// band rule and the repository scope <see cref="ByRepository"/> is cut under.
    /// </summary>
    public IReadOnlyList<WeeklyBand> TokensByRepository { get; init; } = [];

    /// <summary>
    /// The distinct pull requests the scoped sessions linked, counted once however many
    /// sessions linked each — matched on the URL — and only those whose week falls in the
    /// window, so this is exactly what <see cref="PullRequestsByRepository"/>'s columns
    /// add up to.
    /// </summary>
    public int PullRequests { get; init; }

    /// <summary>How many of <see cref="Sessions"/> could say whether they linked a pull
    /// request — the others are Copilot's or unreadable, and are skipped rather than
    /// counted as having linked none.</summary>
    public int SessionsWithPullRequestRecord { get; init; }

    /// <summary>
    /// <see cref="PullRequests"/> per week and per repository band. A pull request goes in
    /// the band of the repository it lives in — which is its own, not its session's — and
    /// in the week it was linked, or the week its session last moved where the link was
    /// not dated; linked twice, it is placed at the first. Follows the repository scope
    /// the way <see cref="ByRepository"/> does.
    /// </summary>
    public IReadOnlyList<WeeklyBand> PullRequestsByRepository { get; init; } = [];

    /// <summary>
    /// <see cref="ActiveTime"/> over the window of the same length just before this
    /// one, on the same machines — or null when that window reaches further back than
    /// the sources were read (<c>InsightsScope.Horizon</c>), so always null for
    /// twenty-six weeks. Swept from the reading in hand; a second, deeper read would
    /// parse every transcript again for one comparison.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-no-delta-without-the-whole-previous-window</remarks>
    public TimeSpan? PreviousActiveTime { get; init; }

    /// <summary>
    /// The sessions with the most agent-active time inside the window, longest first, at
    /// most <see cref="LongestSessionsLimit"/> of them. Measured off the stretches
    /// <see cref="ActiveTime"/> sums; a session with no activity record is not listed.
    /// Ties go to the session that moved last, then its id, so the order is stable.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-longest-sessions-are-the-six-with-the-most-agent-active-time</remarks>
    public IReadOnlyList<LongestSession> LongestSessions { get; init; } = [];

    /// <summary>How many rows <see cref="LongestSessions"/> holds at most.</summary>
    public const int LongestSessionsLimit = 6;

    public static AssistantSessionsInsight Empty { get; } =
        new(0, TimeSpan.Zero, null, 0, false, [], []) { SessionsPerWeek = [] };
}
