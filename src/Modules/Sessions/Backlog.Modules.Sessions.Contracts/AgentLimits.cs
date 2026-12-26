using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Contracts;

/// <summary>
/// What the person set for the agents that orchestrate sessions on this machine (local ADR
/// 0094 §18–§20): the daily token budget, the per-item cap, the kill switch, and when they last
/// resumed each repository a failure pause held. One row for the machine; nothing replicates it.
/// </summary>
/// <param name="DailyBudgetTokens">The tokens the day's sessions may spend before no session
/// starts; null for no budget.</param>
/// <param name="ItemCapTokens">The tokens the sessions of one entry may spend before that entry
/// gets no further session; null for no cap.</param>
/// <param name="KillSwitch">Whether the person has stopped every orchestrating agent.</param>
/// <param name="KillSwitchSetAt">When they last turned the kill switch on, or null.</param>
/// <param name="ResumedAt">When the person last resumed each repository, by <c>owner/name</c>,
/// ignoring case; only sessions requested after it count towards a new pause.</param>
public sealed record AgentLimitSettings(
    long? DailyBudgetTokens,
    long? ItemCapTokens,
    bool KillSwitch,
    DateTimeOffset? KillSwitchSetAt,
    IReadOnlyDictionary<string, DateTimeOffset> ResumedAt)
{
    /// <summary>No budget, no cap, the kill switch off and no repository ever resumed.</summary>
    public static AgentLimitSettings None { get; } =
        new(null, null, false, null, new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase));
}

/// <summary>What came of one dispatched session, as the failure pause counts it (local ADR 0094 §19).</summary>
public enum DispatchedSessionOutcome
{
    /// <summary>Not over yet, or nothing tells: counts neither way.</summary>
    Undecided,

    /// <summary>It landed its work: its run finished <c>done</c>, or <c>parked</c> at a gate.
    /// Resets the count.</summary>
    Landed,

    /// <summary>Its run finished <c>blocked</c>, or it ended without finishing its run.</summary>
    Failed,

    /// <summary>Its run was cancelled: counts neither way.</summary>
    Cancelled,

    /// <summary>It stopped on a usage limit — the last thing its transcript records is a
    /// refusal for one — and waits for the limit to reset to be resumed: counts neither way
    /// and does not reset the count.</summary>
    StoppedOnALimit
}

/// <summary>A repository the failure pause holds (local ADR 0094 §19).</summary>
/// <param name="Repository">The repository, as <c>owner/name</c>.</param>
/// <param name="FailuresInRow">The dispatched sessions that failed in a row; at least
/// <see cref="AgentLimits.FailuresToPause"/>.</param>
/// <param name="Since">When the last of them was requested.</param>
public sealed record PausedRepository(string Repository, int FailuresInRow, DateTimeOffset Since);

/// <summary>
/// Backlog's limits as they stand (local ADR 0094 §18–§20,
/// <c>.devbook/domain/sessions/domain.md#agent-limits</c>): the budget beside the day's spend,
/// the cap beside each entry's spend, the kill switch and the paused repositories. A spend
/// nothing recorded is null and holds nothing back.
/// </summary>
/// <param name="Settings">What the person set.</param>
/// <param name="SpentTodayTokens">The uncached tokens the runs started today (UTC) recorded,
/// as <c>list_run_usage</c> reports them; null where no run of today recorded any.</param>
/// <param name="SpentByEntry">The uncached tokens the runs of each entry recorded, all time, by
/// the entry their prompt names.</param>
/// <param name="Paused">The repositories the failure pause holds, by name.</param>
/// <param name="Day">The UTC day the spend is counted for.</param>
public sealed record AgentLimitsReading(
    AgentLimitSettings Settings,
    long? SpentTodayTokens,
    IReadOnlyDictionary<Guid, long> SpentByEntry,
    IReadOnlyList<PausedRepository> Paused,
    DateOnly Day)
{
    /// <summary>Whether the day's spend has reached the budget.</summary>
    public bool BudgetReached =>
        Settings.DailyBudgetTokens is { } budget && (SpentTodayTokens ?? 0) >= budget;

    /// <summary>The tokens left of today's budget, never below zero; null with no budget.</summary>
    public long? LeftTodayTokens =>
        Settings.DailyBudgetTokens is { } budget ? Math.Max(0, budget - (SpentTodayTokens ?? 0)) : null;

    /// <summary>The tokens <paramref name="entryId"/>'s runs spent, or zero.</summary>
    public long SpentOn(Guid entryId) => SpentByEntry.GetValueOrDefault(entryId);

    /// <summary>Whether the runs of <paramref name="entryId"/> have spent its cap.</summary>
    public bool CapReached(Guid entryId) =>
        Settings.ItemCapTokens is { } cap && SpentOn(entryId) >= cap;

    /// <summary>The pause on <paramref name="repository"/>, or null.</summary>
    public PausedRepository? PauseOf(string? repository) =>
        string.IsNullOrWhiteSpace(repository)
            ? null
            : Paused.FirstOrDefault(pause => string.Equals(pause.Repository, repository.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Why a dispatcher may not start <paramref name="request"/> now, or null when nothing
    /// holds it: the kill switch, the request's repository paused, the day's budget spent, or —
    /// for an entry request — its cap spent. In that order, the first that holds. The refusal
    /// of <see cref="AgentLimits.AHeldRequestIsNotStarted"/>, which the claim and the wait ask
    /// through here.
    /// </summary>
    public string? HoldOf(SessionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return AgentLimits.AHeldRequestIsNotStarted.Enforce((this, request)) is Failure { Error: var held } ? held.Message : null;
    }

    /// <summary>The first limit that holds <paramref name="request"/>, in
    /// <see cref="HoldOf"/>'s order, or null.</summary>
    internal string? ReasonHeld(SessionRequest request)
    {
        if (Settings.KillSwitch) return AgentLimits.KillSwitchRefusal;

        if (PauseOf(request.Repository) is { } pause)
        {
            return $"{pause.Repository} is paused after {pause.FailuresInRow} failed sessions in a row; the person resumes it.";
        }

        if (BudgetReached) return AgentLimits.BudgetRefusal;

        if (request is { Kind: SessionRequestKind.Entry, EntryId: { } entryId } && CapReached(entryId))
        {
            return AgentLimits.CapRefusal;
        }

        return null;
    }
}

/// <summary>
/// The rules of Backlog's limits (local ADR 0094 §18–§20), as pure functions of the runs, the
/// sessions, the requests and the clock.
/// </summary>
public static class AgentLimits
{
    /// <summary>The failed dispatched sessions in a row that pause a repository. Fixed, as the
    /// ADR has it.</summary>
    public const int FailuresToPause = 3;

    /// <summary>
    /// A Requested request the kill switch, its repository's failure pause, the daily budget or
    /// its entry's cap holds is neither claimed nor handed out
    /// (<c>.devbook/domain/sessions/domain.invariants.md#agent-limits</c>, local ADR 0079). Asked
    /// through <see cref="AgentLimitsReading.HoldOf"/> by the claim and by the wait; its message
    /// is the reason the first limit that holds gives.
    /// </summary>
    public static readonly Guard<(AgentLimitsReading Reading, SessionRequest Request)> AHeldRequestIsNotStarted =
        Rule.Guard<(AgentLimitsReading Reading, SessionRequest Request)>(
            "sessions.agent-limits.a-held-request-is-not-started",
            held => held.Reading.ReasonHeld(held.Request) is null,
            held => held.Reading.ReasonHeld(held.Request)!);

    /// <summary>
    /// A repository whose last <see cref="FailuresToPause"/> dispatched sessions since its last
    /// resume failed is paused until the person resumes it
    /// (<c>.devbook/domain/sessions/domain.invariants.md#agent-limits</c>, local ADR 0079). The
    /// effect is the pause added, in <see cref="PausedRepositories"/>.
    /// </summary>
    public static readonly Effect ThreeFailuresInARowPauseARepository =
        Rule.Effect("sessions.agent-limits.three-failures-in-a-row-pause-a-repository");

    /// <summary>Why nothing starts while the kill switch is on.</summary>
    public const string KillSwitchRefusal = "The kill switch is on: every orchestrating agent is stopped until the person clears it.";

    /// <summary>Why nothing starts or is delivered while the person's settings cannot be read:
    /// the kill switch among them, so a read that fails holds rather than letting it lapse.</summary>
    public const string UnreadableRefusal = "Backlog's agent limits could not be read: nothing starts or is delivered until they can.";

    /// <summary>Why nothing starts once the day's budget is spent.</summary>
    public const string BudgetRefusal = "The daily token budget is spent: no session starts until tomorrow (UTC) or until the person raises it.";

    /// <summary>Why an entry gets no further session once its cap is spent.</summary>
    public const string CapRefusal = "This entry's sessions spent its per-item token cap: what to do next is the person's call.";

    /// <summary>A run's uncached tokens: input plus cache writes plus output, the prompt cache's
    /// reads left out — <c>list_run_usage</c>'s <c>uncachedTokens</c>. Null where the run
    /// recorded no usage.</summary>
    public static long? UncachedTokens(DeliveryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return run.TokenUsage?.Total is { } total
            ? total.InputTokens + total.CacheWriteTokens + total.OutputTokens
            : null;
    }

    /// <summary>Where a run sits on the calendar: its start, else its last update — where
    /// <c>list_run_usage</c> places it.</summary>
    public static DateTimeOffset PlacedAt(DeliveryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return run.StartedAt ?? run.UpdatedAt;
    }

    /// <summary>The uncached tokens the runs placed on <paramref name="day"/> (UTC) recorded,
    /// or null where none of them recorded any.</summary>
    public static long? SpentOn(IEnumerable<DeliveryRun> runs, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(runs);

        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);
        long? spent = null;

        foreach (var run in runs)
        {
            var at = PlacedAt(run);

            if (at < start || at >= end || UncachedTokens(run) is not { } tokens) continue;

            spent = (spent ?? 0) + tokens;
        }

        return spent;
    }

    /// <summary>The uncached tokens per entry: each run counted once against every entry its
    /// references name.</summary>
    public static IReadOnlyDictionary<Guid, long> SpentByEntry(IEnumerable<DeliveryRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        var spent = new Dictionary<Guid, long>();

        foreach (var run in runs)
        {
            if (UncachedTokens(run) is not { } tokens) continue;

            foreach (var entryId in run.References.Select(reference => reference.EntryId).OfType<Guid>().Distinct())
            {
                spent[entryId] = spent.GetValueOrDefault(entryId) + tokens;
            }
        }

        return spent;
    }

    /// <summary>
    /// What came of the session a dispatcher reported for <paramref name="request"/>, on
    /// <see cref="DispatchedSessionOutcome"/>'s terms: the latest run that session drove
    /// decides; with none finished, an ended session failed unless it stopped on a usage limit,
    /// and a live or unknown one is undecided.
    /// </summary>
    /// <param name="request">A Started or Linked request with its session id.</param>
    /// <param name="runs">Every run.</param>
    /// <param name="sessions">Every session; a desktop session matches on its desktop id, the
    /// id its dispatcher reports, a herdr agent on its transcript id.</param>
    /// <param name="activity">What the sessions' transcripts were folded into, matched on the
    /// transcript id; where it is absent no session reads as stopped on a usage limit.</param>
    public static DispatchedSessionOutcome OutcomeOf(
        SessionRequest request,
        IReadOnlyList<DeliveryRun> runs,
        IReadOnlyList<AgentSession> sessions,
        IReadOnlyList<AgentSessionActivity>? activity = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(sessions);

        if (string.IsNullOrWhiteSpace(request.SessionId)) return DispatchedSessionOutcome.Undecided;

        var session = SessionOf(request.SessionId.Trim(), sessions);
        var ids = SessionIdsOf(request, sessions);

        var latest = runs
            .Where(run => run.SessionIds.Any(ids.Contains))
            .OrderByDescending(PlacedAt)
            .FirstOrDefault();

        switch (latest?.Status?.Trim().ToLowerInvariant())
        {
            case DeliveryRunStatuses.Done or DeliveryRunStatuses.Parked:
                return DispatchedSessionOutcome.Landed;
            case DeliveryRunStatuses.Blocked:
                return DispatchedSessionOutcome.Failed;
            case DeliveryRunStatuses.Cancelled:
                return DispatchedSessionOutcome.Cancelled;
        }

        if (session?.State != AgentSessionState.Finished) return DispatchedSessionOutcome.Undecided;

        // A session refused for a usage limit has not failed its work: ADR 0094 §15 resumes it
        // once the limit resets, so it waits rather than ends.
        return activity?.Any(folded => ids.Contains(folded.Id) && StoppedOnAUsageLimit(folded)) == true
            ? DispatchedSessionOutcome.StoppedOnALimit
            : DispatchedSessionOutcome.Failed;
    }

    /// <summary>
    /// The ids <paramref name="request"/>'s session goes by: the id its dispatcher reported and,
    /// where the session list knows it by its desktop id, its transcript id — the id its runs and
    /// its folded activity are matched on. Empty for a request with no session.
    /// </summary>
    public static IReadOnlySet<string> SessionIdsOf(SessionRequest request, IReadOnlyList<AgentSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sessions);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(request.SessionId)) return ids;

        var reported = request.SessionId.Trim();
        ids.Add(reported);
        if (SessionOf(reported, sessions) is { } session) ids.Add(session.Id);

        return ids;
    }

    private static AgentSession? SessionOf(string reported, IReadOnlyList<AgentSession> sessions) =>
        sessions.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, reported, StringComparison.OrdinalIgnoreCase)
            || string.Equals(candidate.DesktopSessionId, reported, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The requests the failure pause counts (local ADR 0094 §19): dispatched — Started or
    /// Linked, with a session — after the person last resumed their repository.
    /// </summary>
    public static IEnumerable<SessionRequest> CountedTowardThePause(
        IEnumerable<SessionRequest> requests,
        IReadOnlyDictionary<string, DateTimeOffset> resumedAt)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(resumedAt);

        return requests
            .Where(request => request.State is SessionRequestState.Started or SessionRequestState.Linked)
            .Where(request => !string.IsNullOrWhiteSpace(request.SessionId))
            .Where(request => ResumedAtOf(resumedAt, request.Repository.Trim()) is not { } resumed || request.CreatedAt > resumed);
    }

    /// <summary>
    /// Whether the last thing <paramref name="activity"/> records is a refusal for a usage
    /// limit: it holds one, and no run started and no human turn came after the latest. A
    /// session resumed after its refusal and then ended is judged by what came after.
    /// </summary>
    public static bool StoppedOnAUsageLimit(AgentSessionActivity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);

        if (activity.LimitHits.Count == 0) return false;

        var refusedAt = activity.LimitHits.Max(hit => hit.At);

        return activity.Runs.All(run => run.StartedAt <= refusedAt)
            && activity.HumanTurns.All(turn => turn <= refusedAt);
    }

    /// <summary>
    /// The repositories the failure pause holds (local ADR 0094 §19): per repository, the
    /// dispatched requests — Started or Linked, with a session — requested after the person
    /// last resumed it, oldest first; the failures since the last one that landed, an
    /// undecided, cancelled or usage-limit-stopped one passed over; paused at
    /// <see cref="FailuresToPause"/>.
    /// </summary>
    public static IReadOnlyList<PausedRepository> PausedRepositories(
        IEnumerable<SessionRequest> requests,
        IReadOnlyList<DeliveryRun> runs,
        IReadOnlyList<AgentSession> sessions,
        IReadOnlyDictionary<string, DateTimeOffset> resumedAt,
        IReadOnlyList<AgentSessionActivity>? activity = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(resumedAt);

        var paused = new List<PausedRepository>();

        foreach (var repository in CountedTowardThePause(requests, resumedAt)
            .GroupBy(request => request.Repository.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var failures = 0;
            DateTimeOffset? since = null;

            foreach (var request in repository
                .OrderBy(request => request.CreatedAt)
                .ThenBy(request => request.Id))
            {
                switch (OutcomeOf(request, runs, sessions, activity))
                {
                    case DispatchedSessionOutcome.Landed:
                        failures = 0;
                        since = null;
                        break;
                    case DispatchedSessionOutcome.Failed:
                        failures++;
                        since = request.CreatedAt;
                        break;
                }
            }

            if (failures >= FailuresToPause && since is { } last)
            {
                ThreeFailuresInARowPauseARepository.Apply(
                    paused,
                    new PausedRepository(repository.First().Repository.Trim(), failures, last),
                    static (list, pause) => list.Add(pause));
            }
        }

        return [.. paused.OrderBy(pause => pause.Repository, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The reading over what the stores answered; <paramref name="activity"/> is what
    /// the sessions' transcripts were folded into, for the usage-limit stops.</summary>
    public static AgentLimitsReading Read(
        AgentLimitSettings settings,
        IReadOnlyList<DeliveryRun> runs,
        IReadOnlyList<SessionRequest> requests,
        IReadOnlyList<AgentSession> sessions,
        DateTimeOffset now,
        IReadOnlyList<AgentSessionActivity>? activity = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(runs);

        var day = DateOnly.FromDateTime(now.UtcDateTime);

        return new AgentLimitsReading(
            settings,
            SpentOn(runs, day),
            SpentByEntry(runs),
            PausedRepositories(requests, runs, sessions, settings.ResumedAt, activity),
            day);
    }

    /// <summary>Whether a budget or cap the person typed is one: null clears it, anything else
    /// must be a whole number of tokens above zero. Null when it is.</summary>
    public static string? Refusal(long? tokens, string name) =>
        tokens is <= 0 ? $"{name} must be above zero, or empty for none." : null;

    private static DateTimeOffset? ResumedAtOf(IReadOnlyDictionary<string, DateTimeOffset> resumedAt, string repository) =>
        resumedAt.FirstOrDefault(pair => string.Equals(pair.Key, repository, StringComparison.OrdinalIgnoreCase)) is { Key: not null } found
            ? found.Value
            : null;
}

/// <summary>
/// PORT — what the person set for the orchestrating agents (local ADR 0094 §18–§20): one row on
/// this machine. Only the person writes it, in the app's Settings or through a herdr mod under
/// the Herdr mods grant; no dispatcher tool does.
/// </summary>
public interface IAgentLimitStore
{
    /// <summary>What is set; <see cref="AgentLimitSettings.None"/> where nothing ever was.</summary>
    Task<AgentLimitSettings> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the daily budget and the per-item cap, each null for none.</summary>
    Task SetBudgetAsync(long? dailyBudgetTokens, long? itemCapTokens, CancellationToken cancellationToken = default);

    /// <summary>Turns the kill switch on or off.</summary>
    Task SetKillSwitchAsync(bool on, CancellationToken cancellationToken = default);

    /// <summary>Resumes <paramref name="repository"/>: only sessions requested from now count
    /// towards its next pause.</summary>
    Task ResumeRepositoryAsync(string repository, CancellationToken cancellationToken = default);
}

/// <summary>
/// PORT — reads Backlog's limits as they stand: the settings beside the spend the runs recorded
/// and the failures the dispatched sessions came to.
/// </summary>
public interface IAgentLimitsReader
{
    /// <summary>The reading now. A store that cannot be read leaves its part empty — no spend,
    /// no pause — and only the settings store failing fails the read.</summary>
    Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>What the person set, the kill switch included, without what was spent or paused.
    /// Reads the settings store alone, so a held call can ask on every poll.</summary>
    Task<AgentLimitSettings> ReadSettingsAsync(CancellationToken cancellationToken = default);
}
