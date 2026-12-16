namespace Backlog.Modules.Work.Abstractions.Tasks.Connectors;

/// <summary>
/// Finishing a linked task's item at its source, as the save that finished the task
/// asks for it: once, and without waiting. The implementation decides whether the source is
/// asked, from <see cref="ConnectedTarget.CompleteAtSource"/>,
/// <see cref="TaskConnectorCapabilities.CanComplete"/> and the source's own state.
/// </summary>
/// <remarks>A port rather than a call on <see cref="ITaskConnector"/>: connectors exist only on the
/// desktop heads, so a head without them registers nothing and the save asks nobody.</remarks>
public interface ILinkedTaskWriteBack
{
    /// <summary>
    /// Asks for <paramref name="taskId"/>'s item to be finished at its source, off
    /// the caller's path: returns at once, never throws, and never waits on the
    /// network. A refusal is recorded on the task's <see cref="SourceRef"/>, not
    /// reported here.
    /// </summary>
    void Request(Guid taskId);
}
