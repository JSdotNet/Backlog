using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// A save refused because somebody else saved the task after it was read at
/// <see cref="Domain.TaskItem.LoadedUpdatedAt"/>. Nothing was written.
/// </summary>
/// <remarks>
/// An exception so a writer that ignores it fails loudly; each task handler answers it as
/// <c>tasks.stale_write</c> (<c>StaleWriteRefusal</c>) and the usage record retries once, and the handler pipeline's errors
/// step lets it through (<see cref="IExpectedHandlerException"/>).
/// Rule: .devbook/domain/work/requirements.task.md#requirement-a-write-made-on-an-older-version-is-refused
/// </remarks>
public sealed class StaleTaskWriteException(Guid taskId)
    : InvalidOperationException($"Task {taskId} changed in the store after it was read; the save was refused."),
    IExpectedHandlerException
{
    /// <summary>The task whose save was refused.</summary>
    public Guid TaskId { get; } = taskId;
}
