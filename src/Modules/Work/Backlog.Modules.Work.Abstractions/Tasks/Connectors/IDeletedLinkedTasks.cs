
namespace Backlog.Modules.Work.Abstractions.Tasks.Connectors;

/// <summary>
/// The deleted linked tasks of a source, as the connector settings page reaches
/// them: which sources have tasks deleted, and bringing one connected target's back
/// in one step. Restoring writes nothing to the source.
/// </summary>
/// <remarks>
/// Apart from <see cref="IDisconnectedLinkedTasks"/>, which is about disconnected sources; the sync
/// restores <see cref="LinkedTaskFlags.DeletedWithSource"/> tasks itself.
/// Feature: .devbook/domain/work/features.task.md#restoring-deleted-tasks
/// </remarks>
public interface IDeletedLinkedTasks
{
    /// <summary>Every connector-and-target pair with a deleted linked task, connected
    /// or not, ordered by connector id and then target.</summary>
    Task<IReadOnlyList<DeletedLinkedSource>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Restores every deleted task the pair brought in, however it was deleted, and
    /// answers how many. Refused, with nothing restored, when the pair is not
    /// connected by the time this runs: the tasks would come back as a disconnected
    /// source's, which is not what was confirmed.
    /// </summary>
    Task<Result<int>> RestoreAsync(string connectorId, string target, CancellationToken cancellationToken = default);
}

/// <summary>One source with deleted linked tasks.</summary>
/// <param name="ConnectorId">The connector the tasks came through, as stored on
/// them.</param>
/// <param name="Target">The repository or product they came from, in the spelling
/// of its most recently deleted task.</param>
/// <param name="TaskCount">How many of its tasks are deleted.</param>
public sealed record DeletedLinkedSource(string ConnectorId, string Target, int TaskCount);
