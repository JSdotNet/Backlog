namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>CreateTaskIfAbsent</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>CreateTaskIfAbsentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateTaskIfAbsent
{
    /// <summary>
    /// Creates a task from one block of entry text under <paramref name="Id"/>, a caller's id, only
    /// when this machine holds no task with that id, live or deleted; a deleted one stays deleted.
    /// </summary>
    /// <remarks>
    /// For a caller that derives the id from what the task is for, so two machines file the same id
    /// and the replica's whole-document latest write folds the copies into one.
    /// </remarks>
    public sealed record Command(Guid Id, string RawText, int Order);

    /// <summary>Whether this call created the task: false when a task with the id was already
    /// held, live or deleted, and nothing was written.</summary>
    public sealed record Response(bool Created);
}
