namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Where an agent session a task links to stands now, in the words the Sessions
/// context uses for it (<c>.devbook/domain/sessions/domain.session-log.md#session-state</c>).
/// Work's own copy, so a screen asks only its own module and an adapter translates.
/// <see cref="Waiting"/> comes from the question relay's open Waiting Question
/// (local ADR 0094 §8), which Sessions folds into the state before it crosses.
/// </summary>
public enum LinkedSessionState
{
    /// <summary>On the machine now, and something moved recently.</summary>
    Running,

    /// <summary>Still live, but nothing has moved for longer than the Sessions
    /// threshold (half an hour).</summary>
    Stalled,

    /// <summary>Over; only its record is left.</summary>
    Finished,

    /// <summary>Live, and holding a question for the person that no answer has reached
    /// yet (local ADR 0094 §8). Last, so the members before it keep their values; Tasks
    /// stores only the session id, never this state.</summary>
    Waiting
}

/// <summary>
/// What the Sessions record says about one session a task links to: where it stands
/// (<see cref="State"/>), and whether the Claude desktop app still holds it open.
/// </summary>
/// <param name="State">Running, stalled, finished or waiting, as the Sessions context decided.</param>
/// <param name="Archived">
/// True archived, false still open in the desktop app's sidebar, null where no desktop
/// record says — which is not open (<c>.devbook/domain/sessions/domain.md#session-view</c>).
/// Orthogonal to <paramref name="State"/>; read each time, never stored on the task.
/// </param>
public sealed record LinkedSession(LinkedSessionState State, bool? Archived);

/// <summary>
/// The state of the agent sessions a task links to, for the work badges that draw
/// them.
/// <para>
/// A port on Work's surface answered by an adapter over the Sessions context's
/// session source, the shape <see cref="IRoadmapTagSource"/> takes for the same
/// reason. A host that composes no Sessions answers nothing, and a badge with no
/// state draws as it did before it had one.
/// </para>
/// </summary>
public interface ILinkedSessionStates
{
    /// <summary>
    /// The state of each of <paramref name="sessionIds"/> the session record still
    /// holds, with whether the desktop app archived it, keyed by the id as asked
    /// (compared without regard to case). An id the record does not hold is absent
    /// rather than guessed. Never throws for an unreadable source: what could not be
    /// read is simply not in the answer.
    /// </summary>
    Task<IReadOnlyDictionary<string, LinkedSession>> StatesOfAsync(
        IReadOnlyCollection<string> sessionIds,
        CancellationToken cancellationToken = default);
}
