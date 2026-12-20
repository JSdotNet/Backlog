namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// The person's working stretches, drawn from the Sessions context's activity: each
/// session's human turns and the agent's runs (ADR 0096 §11). Pure: no I/O, and the
/// clock arrives as a parameter. Published here because Work's actual hours and
/// Insights' hours worked both count these same stretches.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.md#working-stretch</remarks>
public static class WorkingStretches
{
    /// <summary>A stretch with what it was made of: the sessions worked in it and the
    /// person's turns inside it, ascending.</summary>
    public sealed record TracedStretch(
        DateTimeOffset Start,
        DateTimeOffset End,
        IReadOnlyList<AgentSessionActivity> Sessions,
        IReadOnlyList<DateTimeOffset> Turns);

    /// <summary>
    /// Thirty minutes. A turn closer than this to the end of a stretch, in its own
    /// session or another, continues it; one this far or further starts a new one, and
    /// the gap between them belongs to neither.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#working-stretch</remarks>
    public static readonly TimeSpan JoinWithin = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Four in the morning, local: where one working day ends and the next begins. It
    /// also keeps the cut clear of the hour a European clock change skips or repeats.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.md#actual-hours</remarks>
    public static readonly TimeSpan DayStartsAt = TimeSpan.FromHours(4);

    /// <summary>
    /// How far before the first date the activity is read. A stretch that began before
    /// that date and runs into it is only whole when its earlier turns are read too: a
    /// turn at 04:10 belongs to the stretch a turn at 03:50 began. A day is longer than
    /// any run of turns less than half an hour apart that anybody keeps up.
    /// </summary>
    public static readonly TimeSpan Lookback = TimeSpan.FromDays(1);

    /// <summary>
    /// Every session's stretches in a log, joined where one starts less than
    /// <see cref="JoinWithin"/> after another ended, so time two sessions shared counts
    /// once, clipped to the window and to now, in order. Sessions from every source count
    /// alike; the log's subagents not at all.
    /// </summary>
    /// <param name="log">The activity read, with each session's human turns.</param>
    /// <param name="from">The start of the window.</param>
    /// <param name="to">The end of the window, exclusive. Clipped to
    /// <paramref name="now"/>.</param>
    /// <param name="now">What time it is.</param>
    /// <returns>Disjoint, ascending, non-empty intervals.</returns>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> Of(
        AgentActivityLog log,
        DateTimeOffset from,
        DateTimeOffset to,
        DateTimeOffset now) =>
        [.. Traced(log, from, to, now).Select(stretch => (stretch.Start, stretch.End))];

    /// <summary>
    /// The same stretches as <see cref="Of(AgentActivityLog, DateTimeOffset, DateTimeOffset, DateTimeOffset)"/>,
    /// each with the sessions it was worked in and the human turns inside it, for the
    /// hours report that lets the person check a head's figure. One code path, so the
    /// report and the figure never disagree.
    /// </summary>
    public static IReadOnlyList<TracedStretch> Traced(
        AgentActivityLog log,
        DateTimeOffset from,
        DateTimeOffset to,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(log);

        if (to > now) to = now;

        var idleAfter = log.IdleAfter > TimeSpan.Zero ? log.IdleAfter : DefaultIdleAfter;

        var clipped = log.Sessions
            .SelectMany(session => Of(session, now, idleAfter).Select(stretch => (Session: session, stretch.Start, stretch.End)))
            .Select(stretch => (
                stretch.Session,
                Start: stretch.Start > from ? stretch.Start : from,
                End: stretch.End < to ? stretch.End : to))
            .Where(stretch => stretch.End >= stretch.Start)
            .OrderBy(stretch => stretch.Start)
            .ToList();

        // An empty stretch, a lone turn nobody answered, still bridges the gap it falls
        // in, and is dropped only once it has had the chance to.
        var merged = new List<(DateTimeOffset Start, DateTimeOffset End, List<AgentSessionActivity> Sessions)>();
        foreach (var (session, start, end) in clipped)
        {
            if (merged.Count > 0 && start - merged[^1].End < JoinWithin)
            {
                var last = merged[^1];
                if (!last.Sessions.Contains(session)) last.Sessions.Add(session);
                if (end > last.End) merged[^1] = (last.Start, end, last.Sessions);
                continue;
            }

            merged.Add((start, end, [session]));
        }

        return
        [
            .. merged
                .Where(stretch => stretch.End > stretch.Start)
                .Select(stretch => new TracedStretch(
                    stretch.Start,
                    stretch.End,
                    stretch.Sessions,
                    [.. stretch.Sessions
                        .SelectMany(session => session.HumanTurns)
                        .Where(turn => turn >= stretch.Start && turn <= stretch.End)
                        .Distinct()
                        .Order()]))
        ];
    }

    /// <summary>
    /// One session's stretches, unclipped and in order. A stretch with a lone turn and
    /// no run after it starts and ends at that turn, so it may be empty. A stretch whose
    /// end lies less than <paramref name="idleAfter"/> before now is open and counts up to
    /// now; one that ends after now (a skewed clock) ends at now.
    /// </summary>
    /// <param name="session">One session's activity.</param>
    /// <param name="now">What time it is.</param>
    /// <param name="idleAfter">The gap that ends a run, as the fold used it.</param>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> Of(
        AgentSessionActivity session,
        DateTimeOffset now,
        TimeSpan idleAfter)
    {
        ArgumentNullException.ThrowIfNull(session);

        var turns = session.HumanTurns.Distinct().Order().ToList();

        if (turns.Count == 0) return [];

        var runs = session.Runs.OrderBy(run => run.StartedAt).ToList();
        var stretches = new List<(DateTimeOffset Start, DateTimeOffset End)>();

        var start = turns[0];
        var end = EndOf(turns[0], runs, now, idleAfter);

        foreach (var turn in turns.Skip(1))
        {
            if (turn - end < JoinWithin)
            {
                var answered = EndOf(turn, runs, now, idleAfter);
                if (answered > end) end = answered;
                continue;
            }

            stretches.Add((start, end));
            start = turn;
            end = EndOf(turn, runs, now, idleAfter);
        }

        stretches.Add((start, end));

        return stretches;
    }

    /// <summary>
    /// Each stretch cut at every start of a working day it crosses, <see cref="DayStartsAt"/>
    /// local, each part on its own date. A working day runs from one such start to the
    /// next, so the one the clocks go back in holds twenty-five hours and the one they go
    /// forward in twenty-three.
    /// </summary>
    public static IEnumerable<(DateOnly Date, DateTimeOffset Start, DateTimeOffset End)> ByLocalDate(
        IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> stretches,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(stretches);
        ArgumentNullException.ThrowIfNull(zone);

        foreach (var (start, end) in stretches)
        {
            var cursor = start;
            while (cursor < end)
            {
                var date = LocalDate(cursor, zone);
                var next = StartOf(date.AddDays(1), zone);

                // A zone whose day start is skipped can name a next start at or before
                // the cursor; the rest of the stretch then stays on this date rather than
                // looping.
                if (next <= cursor || next > end) next = end;

                yield return (date, cursor, next);
                cursor = next;
            }
        }
    }

    /// <summary>The working day an instant falls in: its local date, or the date before
    /// when it is earlier than <see cref="DayStartsAt"/>.</summary>
    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime - DayStartsAt);

    /// <summary>The instant a working day begins at, <see cref="DayStartsAt"/> on its
    /// date, the way the Insights view's grid turns a local cell back into an instant.</summary>
    public static DateTimeOffset StartOf(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.FromTimeSpan(DayStartsAt));
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>
    /// The fold's own gap, for a log composed only of sources that folded nothing
    /// themselves and so state none — the replicated records say
    /// <see cref="TimeSpan.Zero"/>.
    /// </summary>
    private static readonly TimeSpan DefaultIdleAfter = TimeSpan.FromMinutes(5);

    /// <summary>Where the stretch whose last turn this is ends: the end of the run that
    /// contains the turn or begins at it, else the turn, then open up to now.</summary>
    private static DateTimeOffset EndOf(
        DateTimeOffset turn,
        List<AgentActivityRun> runs,
        DateTimeOffset now,
        TimeSpan idleAfter)
    {
        var end = turn;

        foreach (var run in runs)
        {
            if (run.StartedAt > turn) break;
            if (run.EndedAt > end) end = run.EndedAt;
        }

        if (end > now || now - end < idleAfter) end = now > turn ? now : turn;

        return end;
    }
}
