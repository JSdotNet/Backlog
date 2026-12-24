using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The one projection of a task into <see cref="TaskView"/>, the read record the module
/// publishes (local ADR 0085 §6). One place, so a field added to the task is a deliberate
/// decision to publish it rather than something that leaks out of whichever handler happened
/// to be edited.
/// </summary>
internal static class TaskViewProjection
{
    public static TaskView ToView(this TaskItem entry) => new(
        entry.Id,
        entry.Title,
        entry.ContentMd,
        entry.Type,
        entry.Priority,
        entry.Status,
        entry.Area,
        [.. entry.Tags],
        entry.Order,
        entry.TotalSubItemCount,
        entry.CompletedSubItemCount,
        [.. entry.ProjectionRefs.Select(p => new EntryProjectionDto(p.RepoId, p.ExternalId, p.TargetType))],
        entry.DueOn,
        entry.RemindAt,
        entry.Recurrence,
        entry.InMyDayOn,
        entry.CompletedOn,
        [.. entry.DependsOn],
        entry.View,
        entry.Attachment,
        entry.Effort,
        [.. entry.RepoIds],
        entry.ImportPlanId,
        entry.ImportItemId,
        entry.CreatedAt,
        entry.StartedOn,
        entry.SourceInboxId,
        [.. entry.DevbookReferences],
        entry.BlockedSince,
        entry.SourceRef,
        entry.AgendaTime,
        [.. entry.PlannedHours.Select(block => new PlannedHoursDto(block.On, block.Hours))],
        entry.SourceNotificationId,
        entry.WaitingFor);
}
