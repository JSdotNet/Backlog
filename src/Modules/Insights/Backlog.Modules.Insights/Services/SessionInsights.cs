using Backlog.Modules.Insights.Abstractions;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Insights.Services;

/// <summary>
/// Turns everything the assistants left on this installation into the one sessions
/// part, scoped to the window and the machine the reader has chosen.
/// </summary>
/// <remarks>
/// <para>
/// One cache entry for every scope, unlike <see cref="ProductivityInsights"/>: these
/// sources are local reads, so a scope change is a derivation over what was read, and
/// <see cref="Invalidate"/> takes no scope.
/// </para>
/// Rule: .devbook/domain/insights/requirements.md#requirement-a-missing-figure-is-not-drawn-as-zero
/// Rule: .devbook/domain/insights/requirements.md#requirement-one-source-failing-leaves-the-other-parts-standing
/// </remarks>
/// <param name="sessions">Which sessions there were; a file stat per session.</param>
/// <param name="activity">
/// When an agent was producing; parses transcript bodies. Required: a missing source
/// would draw an empty grid with no sentence.
/// </param>
/// <param name="time">The clock the window is measured back from; read only here.</param>
public sealed class SessionInsights(
    IAssistantSessionSource sessions,
    IAssistantActivitySource activity,
    IWorkingHoursSettings workingHours,
    IRepositoryDirectory repositories,
    IUsageResetSettings usageReset,
    TimeProvider time) : ISessionInsights
{
    /// <summary>The only key there is. Named rather than empty so the entry reads as a
    /// deliberate single entry in a cache that holds several kinds.</summary>
    private const string CacheKey = "sessions|all";

    /// <summary>
    /// The widest window this surface can be asked for; both sources are read back to it
    /// once, so moving the period control derives rather than reads again.
    /// <para>
    /// It may not pass the Sessions history (<c>AgentSessionLimits.History</c>), or the
    /// session list comes back capped.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#session-history</remarks>
    private static TimeSpan Horizon => InsightsScope.Horizon;

    private readonly InsightCache _cache = new();

    public async Task<InsightResult<AssistantSessionsInsight>> GetSessionsAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        try
        {
            var reading = await _cache.GetOrAddAsync(CacheKey, ReadAsync, cancellationToken).ConfigureAwait(false);

            return reading.Report is { } report
                ? InsightResult<AssistantSessionsInsight>.Ready(Derive(reading, report, scope))
                : InsightResult<AssistantSessionsInsight>.Unavailable(reading.Availability.Reason);
        }
        catch (OperationCanceledException)
        {
            // The reader closing the Insights view or moving a filter, not a source
            // failing. Let it travel.
            throw;
        }
        catch (Exception exception)
        {
            return InsightResult<AssistantSessionsInsight>.Unavailable(exception.Message);
        }
    }

    public void Invalidate() => _cache.Clear();

    /// <summary>
    /// One trip to the sources under one cache entry: whether the session list can
    /// answer and, when it can, everything both sources have. A refusal is cached as
    /// long as the reports would have been.
    /// </summary>
    /// <remarks>
    /// The activity source is asked only after the session list can answer: both read
    /// the same folders, so its refusal covers the costly transcript parse too.
    /// </remarks>
    private async Task<Reading> ReadAsync(CancellationToken cancellationToken)
    {
        var availability = await sessions.GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);

        // One instant for both reads, so the session list and the activity log are the
        // same twenty-six weeks rather than two windows a tick apart.
        var since = time.GetUtcNow() - Horizon;

        if (!availability.IsAvailable) return new Reading(availability, null, AssistantActivityReport.Empty, since);

        var report = await sessions.GetSessionsAsync(since, cancellationToken).ConfigureAwait(false);

        var log = await activity.GetActivityAsync(since, cancellationToken).ConfigureAwait(false);

        return new Reading(availability, report, log, since);
    }

    /// <summary>What one read produced. The report is null exactly when the source said
    /// it could not answer, which is the only combination any of the three is ever
    /// in. <paramref name="Since"/> is how far back both sources were asked, kept so a
    /// derivation can tell a window the reading covers from one it never reached.</summary>
    private sealed record Reading(
        InsightAvailability Availability,
        AssistantSessionReport? Report,
        AssistantActivityReport Activity,
        DateTimeOffset Since);

    /// <summary>
    /// The whole derivation: filter to the scope, then measure. Synchronous and pure,
    /// which is what lets every arithmetic decision below be asserted without a source
    /// behind it — and what makes moving the period control free.
    /// </summary>
    private AssistantSessionsInsight Derive(Reading reading, AssistantSessionReport report, InsightsScope scope)
    {
        var zone = time.LocalTimeZone;
        var (from, to) = scope.Window(time.GetUtcNow());

        var scoped = report.Sessions
            .Where(session => InWindow(session, from, to))
            .Where(session => scope.IsAllMachines || Matches(session.MachineId, scope.MachineId))
            .ToList();

        var scopedActivity = reading.Activity.Sessions
            .Where(session => scope.IsAllMachines || Matches(session.MachineId, scope.MachineId))
            .ToList();

        // One sweep per measure over the whole window, and the grid is read out of the
        // same dictionaries rather than swept a second time. Cells are disjoint hours,
        // so one week's cells of a twelve-week sweep are exactly what a seven-day
        // sweep would have produced — and taking them from here is what makes it
        // impossible for the tile and the grid to have measured differently.
        var active = LocalHourBuckets.Sweep(Intervals(scopedActivity, session => session.Active), from, to, zone);
        var waiting = LocalHourBuckets.Sweep(Intervals(scopedActivity, session => session.Waiting), from, to, zone);

        // A third sweep, over each session's producing and waiting stretches together.
        // Concatenated rather than merged because within one session the two never
        // overlap — a wait is the gap between two runs — so the sweep sees at most one of
        // them from a given session at any instant, and a run ending exactly as a wait
        // begins closes before it opens. What it does not include is silence that never
        // resumed: nothing records an end, so counting to the last event would hold an
        // abandoned window open for days.
        var open = LocalHourBuckets.Sweep(
            Intervals(scopedActivity, session => [.. session.Active, .. session.Waiting]),
            from,
            to,
            zone);

        var scopedAgents = reading.Activity.Subagents
            .Where(agent => scope.IsAllMachines || Matches(agent.MachineId, scope.MachineId))
            .ToList();

        // The fourth and last sweep, and the only new one. Over the subagents' stretches
        // alone: they are never merged with the sessions' and never compared to them. A
        // subagent always overlaps the session that spawned it — that is what spawning
        // means — so one sweep over both would report two of something that never existed.
        var agents = LocalHourBuckets.Sweep(
            scopedAgents.SelectMany(agent => agent.Active).Select(interval => (interval.From, interval.To)),
            from,
            to,
            zone);

        var week = workingHours.Current;

        var recorded = scopedActivity.Select(session => session.Id).ToHashSet(StringComparer.Ordinal);

        // The sessions the mean is over. Null is "nothing to count from", never zero, so
        // it leaves the denominator as well as the numerator — see the contract's
        // Prompts. Filtered once here so the tile and the columns cannot be over two
        // different populations.
        var counted = scoped.Where(session => session.Prompts is not null).ToList();

        // The week everything below is cut into. The person's own reset first, because
        // the records may be from another plan or another month; the assistant's last
        // reported reset second; Monday midnight on the local clock when neither is
        // known — and the insight says which, so the columns can.
        var weeks = Weeks(reading.Activity.Limits, to, zone);
        var buckets = weeks.Buckets(from, to);
        var calendar = WeekBuckets.Buckets(from, to);

        var scopedLimits = reading.Activity.Limits
            .Where(hit => scope.IsAllMachines || Matches(hit.MachineId, scope.MachineId))
            .ToList();

        // The grids are calendar weeks, local Monday to Sunday, whatever cuts the columns:
        // a grid titled "week N" is that week's seven days. Each names the usage week that
        // begins inside it, which is how a column picked on the chart finds its grid.
        var gridWeeks = UsageWeeks.Calendar(to, zone).Buckets(from, to);
        var grids = Grids(gridWeeks, scopedActivity, scopedLimits, active, waiting, open, agents, week, zone)
            .Select(grid => grid with
            {
                UsageWeek = buckets
                    .Where(bucket => bucket.Start >= grid.StartsAt && bucket.Start < grid.StartsAt.AddDays(LocalHourBuckets.Days))
                    .Select(bucket => bucket.Label)
                    .FirstOrDefault()
                    ?? (weeks.Source == WeekSource.Calendar ? grid.Label : null)
            })
            .ToList();

        var bandOf = Bands();
        var hits = scopedLimits.Where(hit => hit.At >= from && hit.At < to).ToList();

        // The two figures read off the session records rather than the activity: each
        // over the sessions that could say, and null never counted as zero.
        var used = scoped.Where(session => session.ModelUsage is not null).ToList();
        var linking = scoped.Where(session => session.PullRequests is not null).ToList();
        var linked = Linked(linking);

        return new AssistantSessionsInsight(
            scoped.Count,
            Sum(active),
            scoped.Count == 0 ? null : scoped.Max(session => session.LastActivityAt),
            scoped.Count(session => !recorded.Contains(session.Id)),
            report.Capped,
            report.Unreadable,
            Breakdown(scoped, scopedActivity, scope, from, to, zone))
        {
            // Bucketed on the last activity, which is the only instant every session
            // has: the start is optional and there is no end at all. A session that
            // ran across a week boundary is therefore one mark in the week it last
            // moved rather than a mark in each, and the part says that beside the
            // columns.
            SessionsPerWeek = WeekBuckets.Count(
                buckets,
                scoped,
                session => session.LastActivityAt,
                weeks.KeyOf),
            PromptsPerSession = MeanPrompts(counted),
            SessionsWithPrompts = counted.Count,
            // Same buckets and the same instant as the series above, so a column here is
            // the same sessions as the column beside it there. A week with nothing
            // counted is a zero point rather than a gap, on the rework rate's precedent.
            PromptsPerSessionPerWeek = WeekBuckets.Reduce(
                buckets,
                counted,
                session => session.LastActivityAt,
                inWeek => MeanPrompts(inWeek) ?? 0m,
                weeks.KeyOf),
            Waiting = Sum(waiting),
            MostSessionsAtOnce = Busiest(active),
            MostAgentsAtOnce = Busiest(agents),
            // The tiles above, cut by week. Read out of the same sweeps, cell by cell, so
            // the duration columns add up to their tile and the peak columns top out at
            // theirs — never a second pass over the intervals. A cell goes in the week
            // its start instant falls in, on the same cut as the sessions series.
            ActiveTimePerWeek = PerWeek(buckets, weeks, active, zone, Hours),
            WaitingPerWeek = PerWeek(buckets, weeks, waiting, zone, Hours),
            // The same two figures again on the calendar's ISO weeks, for the weekly
            // brief, which reports a Monday-to-Sunday week whatever the usage reset is.
            ActiveTimePerCalendarWeek = WeekBuckets.Reduce(calendar, active, cell => StartOf(cell.Key, zone), Hours),
            SessionsPerCalendarWeek = WeekBuckets.Count(calendar, scoped, session => session.LastActivityAt),
            MostSessionsAtOncePerWeek = PerWeek(buckets, weeks, active, zone, Peak),
            MostAgentsAtOncePerWeek = PerWeek(buckets, weeks, agents, zone, Peak),
            ByRepository = ByRepository(buckets, weeks, scope, bandOf, scoped, scopedActivity, scopedAgents, from, to, zone),
            Week = new UsageWeekInfo(weeks.Source, weeks.ResetDescription, weeks.ResetName),
            Grids = grids,
            LimitHits = LimitHits(hits),
            Tokens = used.Count == 0
                ? null
                : new TokenTotals(
                    used.Sum(session => session.ModelUsage!.Sum(usage => usage.OutputTokens)),
                    used.Sum(session => session.ModelUsage!.Sum(usage => usage.InputTokens)),
                    used.Sum(session => session.ModelUsage!.Sum(usage => usage.CacheReadInputTokens)),
                    used.Sum(session => session.ModelUsage!.Sum(usage => usage.CacheCreationInputTokens))),
            SessionsWithUsage = used.Count,
            TokensByModel = Ranked(
                used.SelectMany(session => session.ModelUsage!.Select(usage => (Session: session, Usage: usage)))
                    .GroupBy(pair => pair.Usage.Model, StringComparer.Ordinal)
                    .Select(model => Band(
                        model.Key,
                        null,
                        WeekBuckets.Reduce(
                            buckets,
                            model,
                            pair => pair.Session.LastActivityAt,
                            inWeek => inWeek.Sum(pair => (decimal)pair.Usage.OutputTokens),
                            weeks.KeyOf)))),
            ActiveTimeByModel = ActiveTimeByModel(report, scope, scopedActivity, buckets, weeks, from, to, zone),
            TokensByRepository = Ranked(
                used.GroupBy(session => bandOf(session.Repository))
                    .Where(band => InRepositoryScope(scope, band.Key))
                    .Select(band => Band(
                        band.Key.Name,
                        band.Key.Kind,
                        WeekBuckets.Reduce(
                            buckets,
                            band,
                            session => session.LastActivityAt,
                            inWeek => inWeek.Sum(session => (decimal)session.ModelUsage!.Sum(usage => usage.OutputTokens)),
                            weeks.KeyOf)))),
            PullRequests = (int)WeekBuckets.Count(buckets, linked, pr => pr.At, weeks.KeyOf).Sum(point => point.Value),
            SessionsWithPullRequestRecord = linking.Count,
            PullRequestsByRepository = Ranked(
                linked.GroupBy(pr => bandOf(pr.Repository))
                    .Where(band => InRepositoryScope(scope, band.Key))
                    .Select(band => Band(
                        band.Key.Name,
                        band.Key.Kind,
                        WeekBuckets.Count(buckets, band, pr => pr.At, weeks.KeyOf)))),
            ActivityByHour = grids.Count == 0 ? [] : grids[^1].Hours,
            ActivityByDay = grids.Count == 0 ? [] : grids[^1].Days,
            IdleAfter = reading.Activity.IdleAfter,
            PreviousActiveTime = PreviousActiveTime(reading, scopedActivity, from, scope.Weeks, zone),
            LongestSessions = Longest(scoped, scopedActivity, bandOf, from, to)
        };
    }

    /// <summary>
    /// Agent-active hours cut by the model that wrote most of each session's output. A
    /// session splits by model in its token record but not in time — nothing says which
    /// model was producing at an instant — so the whole session goes to its main model
    /// rather than inventing a split of its hours. Ties go to the model named first in
    /// ordinal order, so two reads of one record agree.
    /// </summary>
    private static IReadOnlyList<WeeklyBand> ActiveTimeByModel(
        AssistantSessionReport report,
        InsightsScope scope,
        IReadOnlyList<AssistantActivitySession> scopedActivity,
        IReadOnlyList<WeekBucket> buckets,
        UsageWeeks weeks,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeZoneInfo zone)
    {
        if (buckets.Count == 0) return [];

        var modelOf = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var session in report.Sessions.Where(session => scope.IsAllMachines || Matches(session.MachineId, scope.MachineId)))
        {
            var main = (session.ModelUsage ?? [])
                .Where(usage => !string.IsNullOrWhiteSpace(usage.Model))
                .GroupBy(usage => usage.Model.Trim(), StringComparer.Ordinal)
                .OrderByDescending(model => model.Sum(usage => usage.OutputTokens))
                .ThenBy(model => model.Key, StringComparer.Ordinal)
                .Select(model => model.Key)
                .FirstOrDefault();

            if (main is not null) modelOf[session.Id] = main;
        }

        var bands = scopedActivity
            .GroupBy(session => modelOf.TryGetValue(session.Id, out var model) ? model : null)
            .Select(group => (
                Recorded: group.Key is not null,
                Band: Band(
                    group.Key ?? AssistantSessionsInsight.ModelUnrecordedName,
                    null,
                    PerWeek(buckets, weeks, LocalHourBuckets.Sweep(Intervals([.. group], session => session.Active), from, to, zone), zone, Hours))))
            .Where(entry => entry.Band.Total > 0)
            .ToList();

        return
        [
            .. Ranked(bands.Where(entry => entry.Recorded).Select(entry => entry.Band)),
            .. bands.Where(entry => !entry.Recorded).Select(entry => entry.Band)
        ];
    }

    /// <summary>
    /// The agent-active time of the window of the same length just before this one,
    /// swept over the activity already read and on the machines already scoped — or
    /// null when the records do not cover that window: it opens before the reading does,
    /// or before the earliest record on the scoped machines.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-no-delta-without-the-whole-previous-window</remarks>
    private static TimeSpan? PreviousActiveTime(
        Reading reading,
        IReadOnlyList<AssistantActivitySession> scopedActivity,
        DateTimeOffset from,
        int weeks,
        TimeZoneInfo zone)
    {
        var previousFrom = from.AddDays(-7 * weeks);
        if (previousFrom < reading.Since) return null;

        var earliest = scopedActivity
            .SelectMany(session => session.Active.Concat(session.Waiting))
            .Select(interval => (DateTimeOffset?)interval.From)
            .Min();

        if (earliest is not { } first || first > previousFrom) return null;

        return Sum(LocalHourBuckets.Sweep(Intervals(scopedActivity, session => session.Active), previousFrom, from, zone));
    }

    /// <summary>
    /// The cut in force: the chosen configured reset, else the last weekly refusal's
    /// reset the assistant reported, else the local calendar. A configured reset
    /// outranks a detected one on purpose — the records on a machine may come from an
    /// older plan — and the surface names which won. Read on every call rather than
    /// cached with the reading, so choosing another reset re-cuts without a re-read.
    /// </summary>
    private UsageWeeks Weeks(IReadOnlyList<AssistantLimitHit> limits, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (usageReset.Selected is { } configured)
        {
            return UsageWeeks.AnchoredOn(configured.Reset.MostRecentBefore(now, zone), zone, WeekSource.Configured, configured.Name);
        }

        var detected = limits
            .Where(hit => hit.Kind == AssistantLimitKind.SevenDay)
            .OrderByDescending(hit => hit.At)
            .Select(hit => (DateTimeOffset?)hit.ResetsAt)
            .FirstOrDefault();

        return detected is { } reset
            ? UsageWeeks.AnchoredOn(reset, zone, WeekSource.Detected)
            : UsageWeeks.Calendar(now, zone);
    }

    /// <summary>
    /// The mean prompt count over sessions that all carry one, or null when there are
    /// none. Callers hand this the already-filtered list, so a null count reaching it
    /// is a programming error rather than a session to skip — and it is written that
    /// way so the two places it is used cannot filter differently.
    /// </summary>
    private static decimal? MeanPrompts(IReadOnlyList<AssistantSession> counted) =>
        counted.Count == 0
            ? null
            : (decimal)counted.Sum(session => session.Prompts!.Value) / counted.Count;

    /// <summary>
    /// A sweep cut into the given week buckets: every cell into the week its start
    /// instant falls in, reduced to one figure by <paramref name="aggregate"/> (a sum of
    /// hours or a peak). A week no cell landed in is the aggregate of nothing, zero.
    /// <para>
    /// A cell's local start goes back to UTC through the sweep's zone, so the weeks share
    /// the sessions series' UTC axis; the offset is defined on both sides of a DST change.
    /// </para>
    /// </summary>
    private static IReadOnlyList<InsightPoint> PerWeek(
        IReadOnlyList<WeekBucket> buckets,
        UsageWeeks weeks,
        IReadOnlyDictionary<HourCell, HourReading> cells,
        TimeZoneInfo zone,
        Func<IReadOnlyList<KeyValuePair<HourCell, HourReading>>, decimal> aggregate) =>
        WeekBuckets.Reduce(
            buckets,
            cells,
            cell => StartOf(cell.Key, zone),
            aggregate,
            weeks.KeyOf);

    /// <summary>
    /// Which band a repository falls in: a configured one by its alias, an unconfigured
    /// one folded into the other row, none (neither recorded nor placed) into the
    /// unrecorded row. One resolver for every chart cut by repository, so no two charts
    /// band the same repository two ways.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-resolved-repository-sits-beside-the-recorded-one</remarks>
    private Func<string?, (string Name, RepositoryBandKind Kind)> Bands()
    {
        // owner/name to alias, for the repositories the workspace knows. Case-insensitive
        // on the full name, as GitHub itself is.
        var aliasOf = repositories.Repositories
            .GroupBy(repository => repository.FullName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Alias, StringComparer.OrdinalIgnoreCase);

        return repository =>
            string.IsNullOrWhiteSpace(repository) ? (RepositoryWeekly.UnrecordedName, RepositoryBandKind.Unrecorded)
            : aliasOf.TryGetValue(repository.Trim(), out var alias) ? (alias, RepositoryBandKind.Configured)
            : (RepositoryWeekly.OtherName, RepositoryBandKind.Other);
    }

    /// <summary>With repositories in focus only their configured bands are in, and the
    /// two folded bands are out — the Sessions list's treatment of a session it cannot
    /// place. With the Brain in focus (local ADR 0092 §9) the two folded bands are in: what
    /// resolves to no configured repository is the Brain's, as it is on the list.</summary>
    private static bool InRepositoryScope(InsightsScope scope, (string Name, RepositoryBandKind Kind) band) =>
        scope.IsAllRepositories
        || (band.Kind == RepositoryBandKind.Configured
            ? scope.Repositories.Contains(band.Name)
            : scope.Repositories.IncludesBrain);

    private static WeeklyBand Band(string name, RepositoryBandKind? kind, IReadOnlyList<InsightPoint> perWeek) =>
        new(name, kind, perWeek, perWeek.Sum(point => point.Value));

    /// <summary>Biggest first, ties by name so two refreshes of one profile list them
    /// in one order; a row of nothing in the window would be a legend entry for
    /// nothing, so it is left out.</summary>
    private static IReadOnlyList<WeeklyBand> Ranked(IEnumerable<WeeklyBand> bands) =>
        [.. bands
            .Where(band => band.Total > 0)
            .OrderByDescending(band => band.Total)
            .ThenBy(band => band.Name, StringComparer.Ordinal)];

    /// <summary>One pull request as the part counts it: where it lives and the instant
    /// that places it in a week.</summary>
    private sealed record LinkedPullRequest(string Repository, DateTimeOffset At);

    /// <summary>
    /// The distinct pull requests the sessions linked, each once. Matched on the URL,
    /// case-insensitively, because two sessions linking one pull request is the normal
    /// case — the one that opened it and the one that finished it. Placed at the
    /// earliest link, and at the linking session's last activity where the link was not
    /// dated, which is the one instant every session has.
    /// </summary>
    private static IReadOnlyList<LinkedPullRequest> Linked(IEnumerable<AssistantSession> sessions) =>
        [.. sessions
            .SelectMany(session => session.PullRequests!.Select(pr => (Pr: pr, At: pr.LinkedAt ?? session.LastActivityAt)))
            .GroupBy(
                pair => string.IsNullOrWhiteSpace(pair.Pr.Url) ? $"{pair.Pr.Repository}#{pair.Pr.Number}" : pair.Pr.Url.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .Select(same => same.OrderBy(pair => pair.At).First())
            .Select(pair => new LinkedPullRequest(pair.Pr.Repository, pair.At))];

    /// <summary>
    /// The refusals in the window, by allowance and by what overage did about each: an
    /// account already on overage, a wall for a reason the assistant named, or nothing
    /// said. A <c>rejected</c> status with no reason is a wall too, under that word.
    /// </summary>
    private static LimitHitCounts LimitHits(IReadOnlyList<AssistantLimitHit> hits)
    {
        static string? WallReason(AssistantLimitHit hit) =>
            hit.IsUsingOverage == true ? null
            : !string.IsNullOrWhiteSpace(hit.OverageDisabledReason) ? hit.OverageDisabledReason.Trim()
            : string.Equals(hit.OverageStatus, "rejected", StringComparison.OrdinalIgnoreCase) ? "rejected"
            : null;

        var walled = hits
            .Select(WallReason)
            .OfType<string>()
            .GroupBy(reason => reason, StringComparer.Ordinal)
            .Select(reason => new LimitWall(reason.Key, reason.Count()))
            .OrderByDescending(wall => wall.Count)
            .ThenBy(wall => wall.Reason, StringComparer.Ordinal)
            .ToList();

        var onOverage = hits.Count(hit => hit.IsUsingOverage == true);

        return new LimitHitCounts(
            hits.Count(hit => hit.Kind == AssistantLimitKind.FiveHour),
            hits.Count(hit => hit.Kind == AssistantLimitKind.SevenDay))
        {
            OnOverage = onOverage,
            Walled = walled,
            OverageUnrecorded = hits.Count - onOverage - walled.Sum(wall => wall.Count)
        };
    }

    private IReadOnlyList<RepositoryWeekly> ByRepository(
        IReadOnlyList<WeekBucket> buckets,
        UsageWeeks weeks,
        InsightsScope scope,
        Func<string?, (string Name, RepositoryBandKind Kind)> bandOf,
        IReadOnlyList<AssistantSession> sessions,
        IReadOnlyList<AssistantActivitySession> activity,
        IReadOnlyList<AssistantActivitySubagent> agents,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeZoneInfo zone)
    {
        if (buckets.Count == 0) return [];

        // Last one wins on a duplicate id, which the sessions list does not produce;
        // the dictionary is only refusing to throw on a fixture that does.
        var bandOfSession = new Dictionary<string, (string Name, RepositoryBandKind Kind)>(StringComparer.Ordinal);

        foreach (var session in sessions)
        {
            bandOfSession[session.Id] = bandOf(session.Repository);
        }

        (string Name, RepositoryBandKind Kind) BandOfId(string sessionId) =>
            bandOfSession.TryGetValue(sessionId, out var band) ? band : (RepositoryWeekly.UnrecordedName, RepositoryBandKind.Unrecorded);

        var rows = sessions
            .Select(session => bandOf(session.Repository))
            .Concat(activity.Select(session => BandOfId(session.Id)))
            .Distinct()
            .Where(band => InRepositoryScope(scope, band))
            .Select(band =>
            {
                var theirSessions = sessions.Where(session => bandOf(session.Repository) == band).ToList();
                var theirs = activity.Where(session => BandOfId(session.Id) == band).ToList();
                var theirAgents = agents.Where(agent => BandOfId(agent.SessionId) == band).ToList();
                var counted = theirSessions.Where(session => session.Prompts is not null).ToList();

                var active = LocalHourBuckets.Sweep(Intervals(theirs, session => session.Active), from, to, zone);
                var waiting = LocalHourBuckets.Sweep(Intervals(theirs, session => session.Waiting), from, to, zone);
                var spawned = LocalHourBuckets.Sweep(
                    theirAgents.SelectMany(agent => agent.Active).Select(interval => (interval.From, interval.To)),
                    from,
                    to,
                    zone);

                return (
                    Cells: active.Count + waiting.Count + spawned.Count + theirSessions.Count,
                    Total: Sum(active),
                    Row: new RepositoryWeekly(
                        band.Name,
                        band.Kind,
                        WeekBuckets.Count(buckets, theirSessions, session => session.LastActivityAt, weeks.KeyOf),
                        WeekBuckets.Reduce(buckets, counted, session => session.LastActivityAt, inWeek => MeanPrompts(inWeek) ?? 0m, weeks.KeyOf),
                        PerWeek(buckets, weeks, active, zone, Hours),
                        PerWeek(buckets, weeks, waiting, zone, Hours),
                        PerWeek(buckets, weeks, active, zone, Peak),
                        PerWeek(buckets, weeks, spawned, zone, Peak)));
            })
            // A band with nothing at all in the window — no session and no cell on any
            // sweep — would be a legend entry for a band of nothing.
            .Where(entry => entry.Cells > 0)
            .OrderByDescending(entry => entry.Total)
            .ThenBy(entry => entry.Row.Name, StringComparer.Ordinal)
            .Select(entry => entry.Row);

        return [.. rows];
    }

    /// <summary>The UTC instant a local hour cell begins at.</summary>
    private static DateTimeOffset StartOf(HourCell cell, TimeZoneInfo zone)
    {
        var local = cell.Day.ToDateTime(new TimeOnly(cell.Hour, 0));

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>What a week's cells add up to, in hours. Decimal from the total rather
    /// than from a rounded figure, so the columns sum to the tile to the tick.</summary>
    private static decimal Hours(IReadOnlyList<KeyValuePair<HourCell, HourReading>> inWeek) =>
        ExactDuration.Hours(inWeek.Aggregate(TimeSpan.Zero, (running, cell) => running + cell.Value.Total));

    /// <summary>The most at once in any of a week's cells, or zero for a week with none —
    /// a maximum, which is the one arithmetic a peak survives.</summary>
    private static decimal Peak(IReadOnlyList<KeyValuePair<HourCell, HourReading>> inWeek) =>
        inWeek.Count == 0 ? 0m : inWeek.Max(cell => cell.Value.Peak);

    /// <summary>
    /// The busiest cell of the sweep the grid is drawn from, or null when it found nothing;
    /// on a tie the earliest wins.
    /// <para>
    /// Ordered before it is maximised: dictionary order would name a different hour between
    /// two refreshes of an unchanged profile.
    /// </para>
    /// </summary>
    private static ConcurrencyPeak? Busiest(IReadOnlyDictionary<HourCell, HourReading> cells) =>
        cells
            .Where(cell => cell.Value.Peak > 0)
            .OrderByDescending(cell => cell.Value.Peak)
            .ThenBy(cell => cell.Key.Day)
            .ThenBy(cell => cell.Key.Hour)
            .Select(cell => new ConcurrencyPeak(cell.Value.Peak, cell.Key.Day, cell.Key.Hour))
            .FirstOrDefault();

    /// <summary>
    /// One grid per week: local calendar-day rows of hours 0–23, read out of the same
    /// sweeps the tiles are summed from, and the refusals that fell inside the week.
    /// Hours not handed in are drawn as not reported; empty when the sweeps found nothing.
    /// <para>
    /// On a daylight-saving day a row is an hour short or long: the cells are the local
    /// hours as <see cref="LocalHourBuckets"/> cut them.
    /// </para>
    /// </summary>
    private static IReadOnlyList<WeekGrid> Grids(
        IReadOnlyList<WeekBucket> buckets,
        IReadOnlyList<AssistantActivitySession> sessions,
        IReadOnlyList<AssistantLimitHit> limits,
        IReadOnlyDictionary<HourCell, HourReading> active,
        IReadOnlyDictionary<HourCell, HourReading> waiting,
        IReadOnlyDictionary<HourCell, HourReading> open,
        IReadOnlyDictionary<HourCell, HourReading> agents,
        WorkingHours week,
        TimeZoneInfo zone)
    {
        if (active.Count == 0 && waiting.Count == 0) return [];

        // Which distinct sessions touched which cell, once for every week, so a row's
        // count is a set size rather than a sum of peaks.
        var ran = new Dictionary<HourCell, HashSet<string>>();

        foreach (var session in sessions)
        {
            foreach (var interval in session.Active)
            {
                foreach (var (cell, length) in LocalHourBuckets.Pieces(interval.From, interval.To, zone))
                {
                    if (length <= TimeSpan.Zero) continue;

                    if (!ran.TryGetValue(cell, out var seen))
                    {
                        seen = new HashSet<string>(StringComparer.Ordinal);
                        ran[cell] = seen;
                    }

                    seen.Add(session.Id);
                }
            }
        }

        return
        [
            .. buckets.Select(bucket =>
            {
                var start = TimeZoneInfo.ConvertTime(bucket.Start, zone).DateTime;
                var end = bucket.Start.AddDays(LocalHourBuckets.Days);

                // Every local hour of the week, in order: 168 of them, from the reset
                // hour of the first day to the hour before it on the last.
                var cells = Enumerable.Range(0, LocalHourBuckets.Days * 24)
                    .Select(offset => start.AddHours(offset))
                    .Select(at => new HourCell(DateOnly.FromDateTime(at), at.Hour))
                    .ToList();

                var hours = cells.Select(cell =>
                {
                    var worked = At(active, cell);
                    var waited = At(waiting, cell);

                    return new ActivityHour(
                        cell.Day,
                        cell.Hour,
                        worked.Peak,
                        worked.Total,
                        waited.Total,
                        At(open, cell).Peak,
                        week.Covers(cell.Day.DayOfWeek, cell.Hour))
                    {
                        PeakAgents = At(agents, cell).Peak
                    };
                }).ToList();

                var days = cells
                    .GroupBy(cell => cell.Day)
                    .OrderBy(group => group.Key)
                    .Select(group =>
                    {
                        // Rule: .devbook/domain/insights/requirements.md#requirement-the-in-hours-and-outside-counts-do-not-sum-to-the-days-sessions
                        var all = new HashSet<string>(StringComparer.Ordinal);
                        var inHours = new HashSet<string>(StringComparer.Ordinal);
                        var outside = new HashSet<string>(StringComparer.Ordinal);

                        foreach (var cell in group)
                        {
                            if (!ran.TryGetValue(cell, out var seen)) continue;

                            all.UnionWith(seen);
                            (week.Covers(cell.Day.DayOfWeek, cell.Hour) ? inHours : outside).UnionWith(seen);
                        }

                        return new ActivityDay(group.Key, all.Count, inHours.Count, outside.Count);
                    })
                    .ToList();

                var marks = limits
                    .Where(hit => hit.At >= bucket.Start && hit.At < end)
                    .OrderBy(hit => hit.At)
                    .Select(hit =>
                    {
                        var local = TimeZoneInfo.ConvertTime(hit.At, zone).DateTime;

                        // How far the wall reached: to the hour the reset fell in, and
                        // no further than this week's last hour. A weekly refusal's reset
                        // is the next week, so it gets no reach at all.
                        DateTime? until = hit.Kind == AssistantLimitKind.FiveHour
                            ? TimeZoneInfo.ConvertTime(hit.ResetsAt < end ? hit.ResetsAt : end.AddSeconds(-1), zone).DateTime
                            : null;

                        return new LimitMark(DateOnly.FromDateTime(local), local.Hour, hit.Kind, hit.At, hit.ResetsAt)
                        {
                            UntilDay = until is { } reach ? DateOnly.FromDateTime(reach) : null,
                            UntilHour = until?.Hour
                        };
                    })
                    .ToList();

                return new WeekGrid(bucket.Key, bucket.Label, bucket.Start, hours, days, marks);
            })
        ];
    }

    private static HourReading At(IReadOnlyDictionary<HourCell, HourReading> cells, HourCell cell) =>
        cells.TryGetValue(cell, out var found) ? found : HourReading.Nothing;

    private static IEnumerable<(DateTimeOffset From, DateTimeOffset To)> Intervals(
        IEnumerable<AssistantActivitySession> sessions,
        Func<AssistantActivitySession, IReadOnlyList<AssistantActivityInterval>> of) =>
        sessions.SelectMany(of).Select(interval => (interval.From, interval.To));

    /// <summary>
    /// Whether any part of this session falls inside the window. Both halves are
    /// needed: the last activity has to have happened after the window opened, and the
    /// session has to have begun before it closed. A session with no recorded start is
    /// admitted on its last activity alone — it happened, and the only thing not known
    /// about it is how long it took.
    /// </summary>
    private static bool InWindow(AssistantSession session, DateTimeOffset from, DateTimeOffset to) =>
        session.LastActivityAt >= from && (session.StartedAt ?? session.LastActivityAt) < to;

    /// <summary>
    /// What a set of cells adds up to. The tile is the sum of the sweep rather than a
    /// second pass over the intervals, so the number above the grid and the numbers in
    /// it cannot have been measured two different ways.
    /// </summary>
    private static TimeSpan Sum(IReadOnlyDictionary<HourCell, HourReading> cells) =>
        cells.Values.Aggregate(TimeSpan.Zero, (running, cell) => running + cell.Total);

    /// <summary>
    /// The breakdown by machine while every machine is in view, by assistant once one is
    /// focused. Machines are grouped by id and labelled with their name.
    /// <para>
    /// The rows are the sessions' groups, not the activity's, so a machine whose
    /// transcripts could not be parsed still has its row.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.invariants.md#invariant-an-environment-is-told-apart-by-its-id</remarks>
    private static IReadOnlyList<AssistantSessionRow> Breakdown(
        IReadOnlyList<AssistantSession> scoped,
        IReadOnlyList<AssistantActivitySession> scopedActivity,
        InsightsScope scope,
        DateTimeOffset from,
        DateTimeOffset to,
        TimeZoneInfo zone)
    {
        var byKey = scopedActivity
            .GroupBy(session => Key(session, scope), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<AssistantActivitySession>)[.. group],
                StringComparer.Ordinal);

        return
        [
            .. scoped
                .GroupBy(session => scope.IsAllMachines ? session.MachineId : session.Assistant, StringComparer.Ordinal)
                .Select(group =>
                {
                    var theirs = byKey.TryGetValue(group.Key, out var found) ? found : [];

                    return new AssistantSessionRow(
                        group.Key,
                        scope.IsAllMachines ? group.First().MachineName : group.Key,
                        group.Count(),
                        Sum(LocalHourBuckets.Sweep(
                            Intervals(theirs, session => session.Active), from, to, zone)),
                        group.Max(session => session.LastActivityAt))
                    {
                        Waiting = Sum(LocalHourBuckets.Sweep(
                            Intervals(theirs, session => session.Waiting), from, to, zone))
                    };
                })
                // Busiest first, because that is the row the reader is looking for; ties
                // by name so the order does not move between two refreshes of the same
                // figures.
                .OrderByDescending(row => row.Sessions)
                .ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>
    /// The sessions an agent produced longest in, inside the window. Each session's own
    /// producing stretches, clipped to the window and summed — disjoint within one
    /// session, so a sum is the session's time and not an overlap count — which is the
    /// same measure the tile sums across sessions. Joined to the session records by id,
    /// because the record is where the title, the repository, the model and the prompt
    /// count live; a session with no activity record has no time to rank and is left out.
    /// </summary>
    private static IReadOnlyList<LongestSession> Longest(
        IReadOnlyList<AssistantSession> scoped,
        IReadOnlyList<AssistantActivitySession> scopedActivity,
        Func<string?, (string Name, RepositoryBandKind Kind)> bandOf,
        DateTimeOffset from,
        DateTimeOffset to)
    {
        // Keyed by machine and id together: an id is the assistant's, and two machines'
        // records sharing one are two sessions, not one session's time counted twice.
        var produced = scopedActivity
            .GroupBy(session => (session.MachineId, session.Id))
            .ToDictionary(
                group => group.Key,
                group => group
                    .SelectMany(session => session.Active)
                    .Aggregate(TimeSpan.Zero, (running, interval) => running + Clipped(interval, from, to)));

        return
        [
            .. scoped
                .Where(session => !string.IsNullOrEmpty(session.Id))
                .GroupBy(session => (session.MachineId, session.Id))
                .Select(group => group.MaxBy(session => session.LastActivityAt)!)
                .Select(session => (Session: session, Time: produced.TryGetValue((session.MachineId, session.Id), out var time) ? time : TimeSpan.Zero))
                .Where(pair => pair.Time > TimeSpan.Zero)
                .OrderByDescending(pair => pair.Time)
                .ThenByDescending(pair => pair.Session.LastActivityAt)
                .ThenBy(pair => pair.Session.Id, StringComparer.Ordinal)
                .Take(AssistantSessionsInsight.LongestSessionsLimit)
                .Select(pair => new LongestSession(
                    pair.Session.Id,
                    pair.Session.Title,
                    RepositoryOf(pair.Session.Repository, bandOf),
                    MainModel(pair.Session.ModelUsage),
                    pair.Session.Prompts,
                    pair.Time,
                    pair.Session.LastActivityAt))
        ];
    }

    /// <summary>The configured alias where the workspace knows the repository, the
    /// recorded <c>owner/name</c> where it does not — a row names one session, so folding
    /// it into the chart's "other" band would hide the one thing the row can say — and
    /// null where nothing is known.</summary>
    private static string? RepositoryOf(string? repository, Func<string?, (string Name, RepositoryBandKind Kind)> bandOf)
    {
        var band = bandOf(repository);

        return band.Kind switch
        {
            RepositoryBandKind.Configured => band.Name,
            RepositoryBandKind.Other => repository!.Trim(),
            _ => null
        };
    }

    /// <summary>The model the session spent the most output tokens on; ties to the name,
    /// so the answer does not depend on the order the source listed them in.</summary>
    private static string? MainModel(IReadOnlyList<AssistantModelUsage>? usage) =>
        usage is null || usage.Count == 0
            ? null
            : usage
                .OrderByDescending(entry => entry.OutputTokens)
                .ThenBy(entry => entry.Model, StringComparer.Ordinal)
                .First()
                .Model;

    private static TimeSpan Clipped(AssistantActivityInterval interval, DateTimeOffset from, DateTimeOffset to)
    {
        var start = interval.From > from ? interval.From : from;
        var end = interval.To < to ? interval.To : to;

        return end > start ? end - start : TimeSpan.Zero;
    }

    /// <summary>The same grouping key the session rows use, read off an activity record
    /// instead — so the two lists group on the same thing and a row finds its own
    /// activity rather than somebody else's.</summary>
    private static string Key(AssistantActivitySession session, InsightsScope scope) =>
        scope.IsAllMachines ? session.MachineId : session.Assistant;

    private static bool Matches(string? left, string? right) =>
        string.Equals(left, right, StringComparison.Ordinal);
}
