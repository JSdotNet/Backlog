using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>From the aggregate to what a caller receives, and back for an item.</summary>
public static class GoalMapper
{
    public static GoalDto ToDto(this Goal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);

        return new GoalDto(
            goal.Id.Value,
            goal.Title,
            goal.Outcome,
            goal.DueDate,
            [.. goal.Attachments.Select(attachment => new GoalAttachmentDto(attachment.ToItem(), attachment.AttachedOn))]);
    }

    public static GoalItemDto ToItem(this GoalAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        return new GoalItemDto(attachment.Kind, attachment.Plan, attachment.TaskId, attachment.Repository, attachment.Number);
    }

    public static GoalProgressDto ToDto(this GoalProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);

        return new GoalProgressDto(progress.Done, progress.Total, progress.Doing, progress.Blocked, progress.ToDo, progress.DoneInWindow);
    }
}
