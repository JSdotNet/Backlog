namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// Says that a task was written on this machine, to whatever wants to act soon after
/// rather than on its own schedule: sync pushes within seconds, the roadmap re-reads its
/// rollups and the desktop's task list reloads.
/// </summary>
/// <remarks>
/// A signal with no payload: a listener reads what changed through the repository, so a
/// payload would be a second description to disagree with. <see cref="Suppress"/> is for
/// the pull's writes, which must not start another sync cycle; its scope is async-local.
/// </remarks>
public interface ITaskChangeSignal
{
    /// <summary>Raised after a task was written locally, unless the write ran
    /// inside a <see cref="Suppress"/> scope. On whatever thread wrote it.</summary>
    event Action? Changed;

    /// <summary>Tells the listeners a task was written. A no-op inside a
    /// <see cref="Suppress"/> scope.</summary>
    void Raise();

    /// <summary>Silences <see cref="Raise"/> for the rest of the current
    /// asynchronous flow, until the returned scope is disposed. Nests.</summary>
    IDisposable Suppress();
}
