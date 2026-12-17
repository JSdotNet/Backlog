using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sessions.Adapters.Sync;

/// <summary>
/// The sanitization boundary, as one pure function each way, and the only place a
/// session record is built. <see cref="AgentSession.WorkingFolder"/> never leaves; its
/// one-way key travels instead. <see cref="AgentSession.Title"/> leaves, cut to
/// <see cref="SessionRecordLimits.TitleLength"/> (local ADR 0005).
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-only-the-published-fields-travel</remarks>
public static class SessionRecordMapping
{
    /// <summary>The token an agent kind travels as. Lower case, and opaque to the
    /// service by design (.devbook/arc42/adr/0005 §Storage: no domain logic runs against
    /// the replica).</summary>
    private const string ClaudeToken = "claude";

    /// <inheritdoc cref="ClaudeToken"/>
    private const string CopilotToken = "copilot";

    /// <summary>
    /// One local session as the wire carries it. Every field is named explicitly: a
    /// convention mapper would carry whatever the source grew next.
    /// </summary>
    /// <param name="session">A session this machine read for itself;
    /// <see cref="SessionReplication"/> enforces that only a local one is pushed.</param>
    /// <param name="aliases">Where a recorded <c>owner/name</c> becomes the alias
    /// this machine calls it.</param>
    /// <param name="activity">What this machine folded out of the session's own
    /// transcript, or null where it folded nothing; null travels as null in both lists,
    /// and each list is cut to <see cref="SessionRecordLimits.IntervalsPerList"/> from the front.</param>
    public static SessionRecord ToRecord(AgentSession session, ISessionRepositoryAliases aliases, AgentSessionActivity? activity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(aliases);

        return new SessionRecord(
            session.Id,
            TokenFor(session.Kind),
            session.Environment,
            RepositoryAliasFor(session.Repository, aliases),
            session.Branch,
            session.StartedAt,
            session.LastActivityAt,
            session.TurnCount,
            DurationSecondsOf(session.StartedAt, session.LastActivityAt),
            // The same alias-or-owner/name rule as the recorded repository, and
            // the same reason: a machine without the alias configured still sends
            // a true statement rather than nothing. What is never done here is
            // resolving one from the other — a record that recorded a repository
            // and resolved none, or the reverse, goes out exactly so.
            RepositoryAliasFor(session.ResolvedRepository, aliases),
            activity is null ? null : Newest(activity.Runs.Select(run => new ActivityInterval(run.StartedAt, run.EndedAt)), SessionRecordLimits.IntervalsPerList),
            activity is null ? null : Newest(activity.Waits.Select(wait => new ActivityInterval(wait.StartedAt, wait.EndedAt)), SessionRecordLimits.IntervalsPerList),
            Cut(session.Title, SessionRecordLimits.TitleLength),
            Cut(DeliveryRunWorktrees.KeyOf(session.WorkingFolder), SessionRecordLimits.WorktreeKeyLength),
            activity is null ? null : Newest(activity.LimitHits.OrderBy(hit => hit.At).Select(HitRecordOf), SessionRecordLimits.LimitHitsPerList),
            Cut(session.Entrypoint, SessionRecordLimits.LimitTokenLength),
            session.PullRequests is null ? null
                : Newest(
                    session.PullRequests
                        .Where(pr => pr.Url.Length <= SessionRecordLimits.UrlLength && pr.Repository.Length <= SessionRecordLimits.RepositoryLength)
                        .Select(pr => new PullRequestRecord(pr.Repository, pr.Number, pr.Url, pr.LinkedAt)),
                    SessionRecordLimits.PullRequestsPerList),
            session.ModelUsage is null ? null
                : [.. session.ModelUsage
                    .OrderByDescending(usage => usage.OutputTokens)
                    .Take(SessionRecordLimits.ModelsPerList)
                    .Select(usage => new ModelUsageRecord(
                        Cut(usage.Model, SessionRecordLimits.LimitTokenLength)!,
                        usage.InputTokens,
                        usage.OutputTokens,
                        usage.CacheCreationInputTokens,
                        usage.CacheReadInputTokens))],
            // Instants only, never the turn (ADR 0019 §6): null with the other lists
            // where there is no record, ascending and cut from the front otherwise.
            activity is null ? null : Newest(activity.HumanTurns.Order(), SessionRecordLimits.HumanTurnsPerList));
    }

    /// <summary>One refusal as the wire carries it, every token cut to what the
    /// service accepts so a longer one than this build has seen cannot get the whole
    /// record refused on every cycle.</summary>
    private static LimitHitRecord HitRecordOf(AgentLimitHit hit) => new(
        hit.At,
        hit.Kind.ToString(),
        Cut(hit.RateLimitType, SessionRecordLimits.LimitTokenLength),
        hit.ResetsAt,
        Cut(hit.OverageStatus, SessionRecordLimits.LimitTokenLength),
        hit.OverageResetsAt,
        Cut(hit.OverageDisabledReason, SessionRecordLimits.LimitTokenLength),
        hit.IsUsingOverage);

    /// <summary>One refusal back in the Sessions context's type. A kind this build
    /// does not know is Other rather than a throw — the raw type beside it is still
    /// the fact.</summary>
    private static AgentLimitHit HitOf(LimitHitRecord hit) =>
        new(
            hit.At,
            Enum.TryParse<AgentLimitKind>(hit.Kind, ignoreCase: false, out var kind) && Enum.IsDefined(kind) ? kind : AgentLimitKind.Other,
            hit.RateLimitType)
        {
            ResetsAt = hit.ResetsAt,
            OverageStatus = hit.OverageStatus,
            OverageResetsAt = hit.OverageResetsAt,
            OverageDisabledReason = hit.OverageDisabledReason,
            IsUsingOverage = hit.IsUsingOverage
        };

    /// <summary>A blank value as null, and a long one cut to the cap.</summary>
    private static string? Cut(string? value, int length) =>
        string.IsNullOrWhiteSpace(value) ? null
            : value.Length <= length ? value
            : value[..length];

    /// <summary>
    /// One record's activity from another environment, as this device's activity port
    /// answers it, or null where nothing on it ends after <paramref name="since"/>. A list
    /// that arrived empty is still a record.
    /// <para>
    /// Clipped to <paramref name="since"/> the way <c>LocalAgentActivitySource</c> clips its
    /// own, and sorted ascending rather than trusted: this device wrote none of these lists.
    /// </para>
    /// </summary>
    /// <param name="entry">What came back from the feed, machine id and all.</param>
    /// <param name="since">The horizon the activity read was asked for.</param>
    /// <param name="environmentId">The environment to stamp in place of the record's
    /// machine id, or null to use it — see <see cref="ToSession"/>.</param>
    public static AgentSessionActivity? ToActivity(SessionRecordEntry entry, DateTimeOffset since, string? environmentId = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var record = entry.Record;

        if (!HasActivityAfter(record, since)) return null;

        var runs = Clip(record.Runs ?? [], since, (start, end) => new AgentActivityRun(start, end));
        var waits = Clip(record.Waits ?? [], since, (start, end) => new AgentActivityWait(start, end));

        var hits = (record.LimitHits ?? [])
            .Where(hit => hit.At >= since)
            .OrderBy(hit => hit.At)
            .Select(HitOf)
            .ToList();

        // Absent on a record from a device that predates the field, and read as none.
        var turns = (record.HumanTurns ?? [])
            .Where(turn => turn >= since)
            .Distinct()
            .Order()
            .ToList();

        return new AgentSessionActivity(
            record.SessionId,
            KindFor(record.AgentKind),
            // The Guid's plain "D" form, which is how ToSession spells the same id
            // and how the local sources spell theirs: an activity record and a
            // session row are the same machine by identity only while every source
            // writes the id one way.
            environmentId ?? entry.MachineId.ToString(),
            record.MachineName,
            runs,
            waits)
        {
            Origin = AgentSessionOrigin.Replicated,
            LimitHits = hits,
            HumanTurns = turns
        };
    }

    /// <summary>
    /// The last <paramref name="cap"/> items of an ascending list, or the list itself: the
    /// newest, because a reader's window covers the end of a record first.
    /// </summary>
    private static IReadOnlyList<T> Newest<T>(IEnumerable<T> items, int cap)
    {
        var all = items.ToList();

        return all.Count <= cap ? all : all.GetRange(all.Count - cap, cap);
    }

    /// <summary>
    /// Whether anything on the record ends after the horizon: the one condition under
    /// which <see cref="ToActivity"/> answers at all. A record with neither list has none.
    /// <para>
    /// Shared with <see cref="ReplicatedAgentActivitySource"/> so the two cannot disagree;
    /// it checks every interval, since the lists are not trusted to arrive sorted.
    /// </para>
    /// </summary>
    internal static bool HasActivityAfter(SessionRecord record, DateTimeOffset since)
    {
        ArgumentNullException.ThrowIfNull(record);

        return AnyEndsAfter(record.Runs, since) || AnyEndsAfter(record.Waits, since);
    }

    private static bool AnyEndsAfter(IReadOnlyList<ActivityInterval>? intervals, DateTimeOffset since)
    {
        if (intervals is null) return false;

        for (var index = 0; index < intervals.Count; index++)
        {
            if (EndsAfter(intervals[index], since)) return true;
        }

        return false;
    }

    /// <summary>Whether an interval has any part after the horizon. One ending on it
    /// has none.</summary>
    private static bool EndsAfter(ActivityInterval interval, DateTimeOffset since) => interval.EndedAt > since;

    /// <summary>Ascending, clipped to the horizon, and in the consumer's own
    /// type. One shape for both lists, because the two differ only in what they
    /// are called.</summary>
    private static IReadOnlyList<T> Clip<T>(
        IReadOnlyList<ActivityInterval> intervals,
        DateTimeOffset since,
        Func<DateTimeOffset, DateTimeOffset, T> interval) =>
    [
        .. intervals
            .Where(candidate => EndsAfter(candidate, since))
            .OrderBy(candidate => candidate.StartedAt)
            .Select(candidate => interval(candidate.StartedAt >= since ? candidate.StartedAt : since, candidate.EndedAt))
    ];

    /// <summary>
    /// One record from another environment, as this device's read model holds it.
    /// </summary>
    /// <param name="entry">What came back from the feed, machine id and all.</param>
    /// <param name="now">The clock the state is derived against.</param>
    /// <param name="environmentId">
    /// The environment to stamp in place of the record's machine id, or null to use it.
    /// Set for this machine's own records, so they group under its own environment.
    /// </param>
    public static AgentSession ToSession(SessionRecordEntry entry, DateTimeOffset now, string? environmentId = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var record = entry.Record;

        return new AgentSession(
            record.SessionId,
            KindFor(record.AgentKind),
            environmentId ?? entry.MachineId.ToString(),
            record.MachineName,
            // The title the origin machine sent, and the session id from a device
            // that predates the field: that is what the record actually carries
            // that names the session to a person. Anything prettier would be this
            // device composing a description of work it never saw.
            string.IsNullOrWhiteSpace(record.Title) ? record.SessionId : record.Title,
            // There is no working folder on the wire and there could not be one:
            // a path from another machine describes a disk this one cannot see.
            string.Empty,
            record.RepositoryAlias,
            record.Branch,
            record.StartedAt,
            record.LastActivityAt,
            // Derived on read, never carried. .devbook/domain/sessions/domain.md puts a
            // session's state at "derived from the evidence available, never
            // asserted"; a state field on the wire would freeze the sender's
            // reading of its own clock and go on asserting "Running" for a session
            // that ended before the last sync.
            //
            // And the evidence here is one timestamp, which is why this is not
            // AgentSessionStates.Of. That helper answers Running or Stalled and
            // never Finished, because it exists for a live marker — a file an agent
            // writes while it is running, and stops writing when it is not. A
            // replicated record is not that. It is a record, and the same record
            // arrives whether the session is still going or ended a month ago, so
            // Of would read every replicated row as live for ever and the Live view
            // would fill with sessions that finished before the last sync.
            //
            // So the rule is CopilotSessionReader's, for the reason that reader
            // gives: with no liveness marker, silence past the threshold is the
            // only evidence there is, and it says Finished rather than Stalled.
            // Stalled is a claim that something is still there and quiet, and
            // nothing here can tell that from something that is gone.
            now - record.LastActivityAt > AgentSessionStates.StaleAfter
                ? AgentSessionState.Finished
                : AgentSessionState.Running,
            record.TurnCount,
            AgentSessionOrigin.Replicated)
        {
            // Held as it arrived. There is no folder on the wire to resolve it
            // from again, and the origin machine was the only one that ever had
            // both the folder and the clone it lay under.
            ResolvedRepository = record.ResolvedRepositoryAlias,
            // The folder's key in place of the folder, so a delivery run filed under
            // it can still find this session.
            WorktreeKey = record.WorktreeKey,
            Entrypoint = record.Entrypoint,
            PullRequests = record.PullRequests is null ? null
                : [.. record.PullRequests.Select(pr => new AgentPullRequest(pr.Repository, pr.Number, pr.Url, pr.LinkedAt))],
            ModelUsage = record.ModelUsage is null ? null
                : [.. record.ModelUsage.Select(usage => new AgentModelUsage(usage.Model, usage.InputTokens, usage.OutputTokens, usage.CacheCreationInputTokens, usage.CacheReadInputTokens))]
        };
    }

    /// <summary>
    /// The opaque token for an agent kind. One place converts, and
    /// <see cref="KindFor"/> is its inverse in the same file, so the two cannot be
    /// edited apart.
    /// </summary>
    public static string TokenFor(AgentSessionKind kind) => kind switch
    {
        AgentSessionKind.Copilot => CopilotToken,
        _ => ClaudeToken
    };

    /// <summary>
    /// The agent kind a token names. An unknown token reads as
    /// <see cref="AgentSessionKind.Claude"/> rather than throwing: one record from a newer
    /// device would otherwise fail its whole page, past a cursor already saved.
    /// </summary>
    public static AgentSessionKind KindFor(string token) =>
        string.Equals(token, CopilotToken, StringComparison.OrdinalIgnoreCase)
            ? AgentSessionKind.Copilot
            : AgentSessionKind.Claude;

    /// <summary>
    /// The repository as the wire carries it: this machine's alias where it has one, the
    /// recorded <c>owner/name</c> where it has none, and null only where none was recorded.
    /// Never derived from a working folder; the resolved repository travels in its own field.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-the-log-never-fills-a-gap</remarks>
    private static string? RepositoryAliasFor(string? repository, ISessionRepositoryAliases aliases) =>
        string.IsNullOrWhiteSpace(repository)
            ? null
            : aliases.AliasFor(repository) ?? repository;

    /// <summary>
    /// How long the session has been running, in whole seconds; zero where no start was
    /// recorded or the clock went backwards.
    /// <para>
    /// Sent only because the published list names it: <see cref="ToSession"/> ignores it and
    /// the app derives duration from the two timestamps.
    /// </para>
    /// </summary>
    private static long DurationSecondsOf(DateTimeOffset? startedAt, DateTimeOffset lastActivityAt)
    {
        if (startedAt is not { } start) return 0;

        var seconds = (long)(lastActivityAt - start).TotalSeconds;

        return seconds < 0 ? 0 : seconds;
    }
}
