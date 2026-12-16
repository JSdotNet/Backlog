namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// A save refused because somebody else saved the task after it was read at
/// <see cref="DomainModels.TaskItem.LoadedUpdatedAt"/>. Nothing was written.
/// </summary>
/// <remarks>
/// An exception so a writer that ignores it fails loudly; <c>TaskItems</c> answers it as
/// <c>tasks.stale_write</c> and retries a usage record once.
/// Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused
/// </remarks>
public sealed class StaleTaskWriteException(Guid taskId)
    : InvalidOperationException($"Task {taskId} changed in the store after it was read; the save was refused.")
{
    /// <summary>The task whose save was refused.</summary>
    public Guid TaskId { get; } = taskId;
}
