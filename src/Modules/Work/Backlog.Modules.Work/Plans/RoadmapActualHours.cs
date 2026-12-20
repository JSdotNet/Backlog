using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Plans;

/// <summary>
/// Answers Work's <see cref="IRoadmapActualHours"/> out of the Sessions context's agent
/// activity, through the same merged <see cref="IAgentActivitySource"/> the Insights grid
/// asks, so both read one record. Local dates are the clock's <see cref="TimeProvider.LocalTimeZone"/>.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/work/domain.md#actual-hours (local ADR 0096 §11). The join lives in an
/// adapter, which alone may see both contexts. A failed read is not caught: an empty map would
/// say the hours were read and came to nothing.
/// </remarks>
public sealed class RoadmapActualHours : IRoadmapActualHours, IRoadmapHoursReport
{
    private readonly IAgentActivitySource? _activity;
    private readonly TimeProvider _time;
    private readonly IAppFeatureSettings? _features;
    private readonly IAgentSessionSource? _sessions;

    /// <param name="activity">Where each session's human turns and runs are read from,
    /// or null in a host that composed no Sessions activity — the hours are then not
    /// stated.</param>
    /// <param name="time">The clock that says what today is, how far into it now is, and
    /// which zone a date is local to.</param>
    /// <param name="features">The feature switches, read per call so switching the
    /// Sessions area off takes effect at once, or null in a host that has none.</param>
    /// <param name="sessions">Where the hours report reads each session's title and
    /// repository, or null in a host without one: the report then names a session by
    /// its id. Never read for the figures.</param>
    public RoadmapActualHours(
        IAgentActivitySource? activity,
        TimeProvider? time = null,
        IAppFeatureSettings? features = null,
        IAgentSessionSource? sessions = null)
    {
        _activity = activity;
        _time = time ?? TimeProvider.System;
        _features = features;
        _sessions = sessions;
    }

    public async Task<IReadOnlyDictionary<DateOnly, TimeSpan>?> ReadAsync(
        DateOnly from,
        DateOnly through,
        CancellationToken cancellationToken = default)
    {
        if (_activity is null) return null;
        if (_features is not null && !_features.IsEnabled(SessionFeatures.Sessions)) return null;

        var zone = _time.LocalTimeZone;
        var now = _time.GetUtcNow();
        var today = WorkingStretches.LocalDate(now, zone);

        if (through > today) through = today;

        // Nothing in the range has begun, so there is nothing to read.
        if (through < from) return new Dictionary<DateOnly, TimeSpan>();

        var start = WorkingStretches.StartOf(from, zone);
        var end = WorkingStretches.StartOf(through.AddDays(1), zone);

        var log = await _activity.GetActivityAsync(start - WorkingStretches.Lookback, cancellationToken).ConfigureAwait(false);

        var hours = new Dictionary<DateOnly, TimeSpan>();
        foreach (var (date, opened, closed) in WorkingStretches.ByLocalDate(WorkingStretches.Of(log, start, end, now), zone))
        {
            hours[date] = (hours.TryGetValue(date, out var sum) ? sum : TimeSpan.Zero) + (closed - opened);
        }

        return hours;
    }

    public async Task<IReadOnlyList<RoadmapWorkedDayDto>?> ReadDaysAsync(
        DateOnly from,
        DateOnly through,
        CancellationToken cancellationToken = default)
    {
        if (_activity is null) return null;
        if (_features is not null && !_features.IsEnabled(SessionFeatures.Sessions)) return null;

        var zone = _time.LocalTimeZone;
        var now = _time.GetUtcNow();
        var today = WorkingStretches.LocalDate(now, zone);

        if (through > today) through = today;
        if (through < from) return [];

        var start = WorkingStretches.StartOf(from, zone);
        var end = WorkingStretches.StartOf(through.AddDays(1), zone);

        var log = await _activity.GetActivityAsync(start - WorkingStretches.Lookback, cancellationToken).ConfigureAwait(false);
        var names = await NamesAsync(start - WorkingStretches.Lookback, cancellationToken).ConfigureAwait(false);

        var pieces = new Dictionary<DateOnly, List<RoadmapWorkedStretchDto>>();
        foreach (var stretch in WorkingStretches.Traced(log, start, end, now))
        {
            foreach (var (date, opened, closed) in WorkingStretches.ByLocalDate([(stretch.Start, stretch.End)], zone))
            {
                if (!pieces.TryGetValue(date, out var list)) pieces[date] = list = [];

                list.Add(new RoadmapWorkedStretchDto(
                    TimeZoneInfo.ConvertTime(opened, zone),
                    TimeZoneInfo.ConvertTime(closed, zone),
                    stretch.Turns.Count(turn => turn >= opened && turn < closed),
                    [.. WorkedIn(stretch, opened, closed).Select(session => Name(session, names))]));
            }
        }

        var days = new List<RoadmapWorkedDayDto>(through.DayNumber - from.DayNumber + 1);
        for (var date = from; date <= through; date = date.AddDays(1))
        {
            var stretches = pieces.TryGetValue(date, out var list) ? list : [];
            days.Add(new RoadmapWorkedDayDto(
                date,
                stretches.Aggregate(TimeSpan.Zero, (sum, stretch) => sum + stretch.Length),
                stretches));
        }

        return days;
    }

    /// <summary>
    /// The sessions of a stretch that were at work in one part of it: a turn of the
    /// person's or a run of the agent's inside that part. A part with neither, such as
    /// the gap the person spent moving between two sessions, names every session of the
    /// stretch.
    /// </summary>
    private static IReadOnlyList<AgentSessionActivity> WorkedIn(
        WorkingStretches.TracedStretch stretch,
        DateTimeOffset opened,
        DateTimeOffset closed)
    {
        var inside = stretch.Sessions
            .Where(session =>
                session.HumanTurns.Any(turn => turn >= opened && turn < closed)
                || session.Runs.Any(run => run.StartedAt < closed && run.EndedAt > opened))
            .ToList();

        return inside.Count > 0 ? inside : stretch.Sessions;
    }

    /// <summary>
    /// Each session's title and repository by its kind and id, or none where this host
    /// has no session source or it could not be read. A name is a convenience for the
    /// reader, and a report that names sessions by id is still a whole report.
    /// </summary>
    private async Task<IReadOnlyDictionary<(AgentSessionKind Kind, string Id), AgentSession>> NamesAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken)
    {
        if (_sessions is null) return new Dictionary<(AgentSessionKind, string), AgentSession>();

        try
        {
            var catalog = await _sessions.GetSessionsAsync(AgentSessionQuery.Since(since), cancellationToken).ConfigureAwait(false);
            return catalog.Sessions
                .GroupBy(session => (session.Kind, session.Id))
                .ToDictionary(group => group.Key, group => group.First());
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new Dictionary<(AgentSessionKind, string), AgentSession>();
        }
    }

    private static RoadmapStretchSessionDto Name(
        AgentSessionActivity session,
        IReadOnlyDictionary<(AgentSessionKind Kind, string Id), AgentSession> names) =>
        names.TryGetValue((session.Kind, session.Id), out var named)
            ? new RoadmapStretchSessionDto(
                string.IsNullOrWhiteSpace(named.Title) ? session.Id : named.Title,
                named.ResolvedRepository ?? named.Repository,
                session.Environment)
            : new RoadmapStretchSessionDto(session.Id, null, session.Environment);
}
