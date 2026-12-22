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
/// One thing a transcript recorded happening, reduced to what the fold needs — when, and
/// whether a prompt arrived — plus two facts it ignores and the source lifts off after:
/// a usage-limit refusal, and whether the person made it. The same fold serves both agents.
/// <para>
/// <paramref name="IsHumanTurn"/> is not <paramref name="IsPrompt"/>: a prompt is anything
/// that ended a wait, a human turn is the person (local ADR 0096 §11).
/// </para>
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
internal readonly record struct ActivityEvent(
    DateTimeOffset At,
    bool IsPrompt,
    AgentLimitHit? Limit = null,
    bool IsHumanTurn = false);

/// <summary>
/// Turning a stream of recorded instants into the stretches an agent was working and
/// the stretches it was waiting on somebody. Pure: no I/O, no clock, no state.
/// </summary>
internal static class AgentActivityRuns
{
    /// <summary>
    /// Five minutes. The gap that ends a run. The 99th-percentile gap inside agent work is
    /// 15.5 seconds; the figure moves with this constant, so it travels out on
    /// <see cref="AgentActivityLog.IdleAfter"/> to be named on screen.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#activity-run</remarks>
    internal static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The runs and waits a stream of events implies. A gap larger than
    /// <paramref name="idleAfter"/> closes the run, and opens a wait only when a prompt ended
    /// it. Zero-length runs are dropped. Events are sorted first: a transcript is only nearly
    /// ordered, which would produce a negative-length run.
    /// </summary>
    /// <remarks>Term: .devbook/domain/sessions/domain.md#wait</remarks>
    internal static (IReadOnlyList<AgentActivityRun> Runs, IReadOnlyList<AgentActivityWait> Waits) Fold(
        IEnumerable<ActivityEvent> events,
        TimeSpan idleAfter)
    {
        ArgumentNullException.ThrowIfNull(events);

        var sorted = events.OrderBy(activity => activity.At).ToList();

        if (sorted.Count == 0) return ([], []);

        var runs = new List<AgentActivityRun>();
        var waits = new List<AgentActivityWait>();

        var runStart = sorted[0].At;
        var previous = sorted[0].At;

        foreach (var activity in sorted.Skip(1))
        {
            if (activity.At - previous <= idleAfter)
            {
                previous = activity.At;

                continue;
            }

            // The run ends at the last thing that happened, not at the threshold. A run
            // that ran on for five more minutes than the transcript records would be
            // five minutes this class invented.
            if (previous > runStart) runs.Add(new AgentActivityRun(runStart, previous));

            // And the wait, when there is one, is the whole gap: from the agent's last
            // event to the person's answer. Starting it after the threshold would shave
            // the same five minutes off every wait for no reason a reader could see.
            if (activity.IsPrompt) waits.Add(new AgentActivityWait(previous, activity.At));

            runStart = activity.At;
            previous = activity.At;
        }

        if (previous > runStart) runs.Add(new AgentActivityRun(runStart, previous));

        return (runs, waits);
    }
}
