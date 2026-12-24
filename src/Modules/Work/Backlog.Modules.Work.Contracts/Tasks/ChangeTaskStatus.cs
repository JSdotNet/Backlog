namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>ChangeTaskStatus</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ChangeTaskStatusHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ChangeTaskStatus
{
    /// <summary>
    /// Moves one task to <paramref name="To"/> along its lifecycle — an agent's move, which the task
    /// refuses with <c>work.task.status-lifecycle</c> when the lifecycle does not draw it. The
    /// person's free edit of the status token goes through the text save instead.
    /// </summary>
    /// <param name="ExpectedUpdatedAt">The version the caller read the task at, or null to move
    /// whatever the store holds. Another version refuses the move (<c>TaskItem.RequireLoadedAt</c>).</param>
    /// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-status-changes-follow-the-lifecycle</remarks>
    public sealed record Command(
        Guid TaskId,
        EntryStatus To,
        DateTimeOffset? ExpectedUpdatedAt = null) : IChangeTaskStatusSpec;

    /// <summary>The task as it stands once it has moved, or as it was when it already had the status.</summary>
    public sealed record Response(TaskView Entry);
}
