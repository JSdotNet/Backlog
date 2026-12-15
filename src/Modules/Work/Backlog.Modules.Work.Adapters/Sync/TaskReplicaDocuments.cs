using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.Modules.Work.Tasks.DomainModels;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// How a task is written on the task feed, in both directions (local ADR 0074 §2): the one
/// place the wire shape and the aggregate meet, so "what leaves this machine" and "what is
/// written into it" are read together. Which copy wins is not decided here but by
/// <see cref="Backlog.Modules.Work.Tasks.Services.TaskReplicaMerge"/>.
/// </summary>
public static class TaskReplicaDocuments
{
    /// <summary>The task as it crosses the wire. The inverse of
    /// <see cref="ToTaskItem"/>, and the two are read together: a field added to
    /// one and forgotten in the other is a field that survives the push and
    /// vanishes on the pull.</summary>
    public static TaskChange ToChange(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);

        return new TaskChange(task.Id, task.UpdatedAt, task.DeletedAt, ToPayload(task));
    }

    /// <summary>The wire shape of a task's fields, without its id or its stamps —
    /// those are the change's, because they are what the exchange is ordered
    /// by rather than what the task says about itself.</summary>
    public static TaskPayload ToPayload(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);

        return new TaskPayload(
            task.Title,
            task.ContentMd,
            EnumMap.ToWire(task.Type),
            EnumMap.ToWire(task.Status),
            EnumMap.ToWire(task.Priority),
            task.Order,
            task.Area,
            task.CreatedAt,
            task.SourceInboxId,
            task.RecurrenceSourceId,
            task.DueOn,
            task.RemindAt,
            task.Recurrence is { } recurrence ? EntryTextParser.RepeatToken(recurrence) : null,
            task.InMyDayOn,
            task.View is { } view ? EntryTextParser.ViewToken(view) : null,
            task.Effort,
            task.ImportPlanId,
            task.ImportItemId,
            task.Attachment?.Path,
            [.. task.Tags],
            [.. task.RepoIds],
            [.. task.DependsOn],
            [.. task.SubItems.Select(s => new SubItemPayload(s.Id, s.Title, EnumMap.ToWire(s.Status), s.Notes, s.Order))],
            [.. task.UsageEvents.Select(u => new UsageEventPayload(u.Timestamp, u.Action))],
            [.. task.ProjectionRefs.Select(p => new ProjectionPayload(p.RepoId, p.ExternalId, p.TargetType))],
            task.CompletedOn,
            StartedOn: task.StartedOn,
            DevbookReferences: task.DevbookReferences.Count == 0 ? null : [.. task.DevbookReferences],
            BlockedSince: task.BlockedSince,
            SourceRef: task.SourceRef is { } source
                ? new SourceRefPayload(
                    source.ConnectorId,
                    source.Target,
                    source.ExternalId,
                    source.Url,
                    source.DisplayKey,
                    source.Assignee,
                    source.SourceState,
                    source.SourceUpdatedAt,
                    source.Flags.Count == 0 ? null : [.. source.Flags],
                    source.NormalisedState is { } state ? NormalisedSourceStates.ToWire(state) : null,
                    source.SourceTitle,
                    source.Blocked ? true : null,
                    source.BlockedReason,
                    source.WaitsOn.Count == 0 ? null : [.. source.WaitsOn],
                    source.WriteBackRefusal)
                : null,
            AgendaAt: task.AgendaTime?.StartToken,
            AgendaMinutes: task.AgendaTime?.DurationMinutes,
            PlannedHours: task.PlannedHours.Count == 0
                ? null
                : [.. task.PlannedHours.Select(block => new PlannedHoursPayload(block.On, block.Hours))],
            SourceNotificationId: task.SourceNotificationId,
            WaitingFor: task.WaitingFor?.Who,
            FollowUpOn: task.WaitingFor?.FollowUpOn);
    }

    /// <summary>The source reference a document carries, or null. One that names no
    /// connector or item is read as none, for the reason a Devbook reference the
    /// aggregate would refuse is filtered: it costs that link, not the
    /// document.</summary>
    private static SourceRef? ToSourceRef(SourceRefPayload? payload) =>
        payload is null
        || string.IsNullOrWhiteSpace(payload.ConnectorId)
        || string.IsNullOrWhiteSpace(payload.ExternalId)
            ? null
            : new SourceRef(
                payload.ConnectorId,
                payload.Target,
                payload.ExternalId,
                payload.Url,
                payload.DisplayKey,
                payload.Assignee,
                payload.SourceState,
                payload.SourceUpdatedAt,
                payload.Flags,
                NormalisedSourceStates.FromWire(payload.NormalisedState),
                payload.SourceTitle)
            {
                Blocked = payload.Blocked == true,
                BlockedReason = payload.BlockedReason,
                WaitsOn = payload.WaitsOn ?? [],
                WriteBackRefusal = payload.WriteBackRefusal,
            };

    /// <summary>
    /// The aggregate a change describes.
    /// <para>
    /// Built the way <c>SqliteTaskRepository.Read</c> builds one, and for the
    /// same reason: there is no load-only path onto the aggregate, so every
    /// setter below is an ordinary command-side mutator that restamps
    /// <c>UpdatedAt</c> to now. <see cref="TaskItem.LoadStamps"/> is therefore
    /// called <b>last</b>, and moving it — or adding a setter after it — would
    /// give every arriving task this machine's clock instead of the stamp the
    /// exchange is ordered by, which quietly destroys last-write-wins in both
    /// directions.
    /// </para>
    /// </summary>
    public static TaskItem ToTaskItem(TaskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var payload = change.Task;

        var task = new TaskItem(
            change.Id,
            payload.Title,
            payload.ContentMd,
            EnumMap.ParseType(payload.Type),
            EnumMap.ParseStatus(payload.Status),
            EnumMap.ParsePriority(payload.Priority),
            payload.RepoIds,
            payload.Tags,
            payload.SourceInboxId,
            payload.CreatedAt,
            payload.RecurrenceSourceId,
            payload.SourceNotificationId);

        task.SetOrder(payload.Order);
        task.SetArea(payload.Area);
        task.SetDueOn(payload.DueOn);
        task.SetReminder(payload.RemindAt);
        task.SetRecurrence(EntryTextParser.ParseRepeat(payload.Recurrence));
        task.SetInMyDayOn(payload.InMyDayOn);
        // After the day it borrows its date from: the aggregate holds an agenda
        // time only beside a My Day date.
        task.SetAgendaTime(AgendaTime.FromWire(payload.AgendaAt, payload.AgendaMinutes));
        task.SetCompletedOn(payload.CompletedOn);
        task.SetStartedOn(payload.StartedOn);
        task.SetBlockedSince(payload.BlockedSince);
        task.SetWaitingFor(WaitingFor.From(payload.WaitingFor, payload.FollowUpOn));
        task.SetView(EntryTextParser.ParseView(payload.View));
        task.SetDependsOn(payload.DependsOn);
        // Filtered for the reason the local store filters them: one value the
        // aggregate would refuse costs that reference, not the whole document.
        task.SetDevbookReferences((payload.DevbookReferences ?? [])
            .Where(reference => TaskDevbookReference.TryParse(reference, out _)));
        _ = task.SetEffort(payload.Effort) switch
        {
            Ok => true,
            Error refused => throw new InvalidDataException($"Task {task.Id} arrived with an effort the task refuses: {refused}"),
            Failure { Error: var refused } => throw new InvalidDataException($"Task {task.Id} arrived with an effort the task refuses: {refused}"),
        };
        task.SetImportPlanId(payload.ImportPlanId);
        task.SetImportItemId(payload.ImportItemId);
        task.SetAttachment(Attachment.From(payload.AttachmentPath));
        task.SetSourceRef(ToSourceRef(payload.SourceRef));
        // Filtered for the same reason: one block out of range costs that block.
        task.SetPlannedHours((payload.PlannedHours ?? [])
            .Select(block => PlannedHoursBlock.TryCreate(block.On, block.Hours))
            .OfType<PlannedHoursBlock>());

        foreach (var subItem in payload.SubItems.OrderBy(s => s.Order))
        {
            task.LoadSubItem(task.CreateSubItemForLoad(
                subItem.Id,
                subItem.Title,
                EnumMap.ParseSubItemStatus(subItem.Status),
                subItem.Notes,
                subItem.Order));
        }

        foreach (var usage in payload.UsageEvents)
        {
            task.LoadUsageEvent(new UsageEvent(usage.Timestamp, usage.Action));
        }

        foreach (var projection in payload.ProjectionRefs)
        {
            task.AddProjectionRef(new ProjectionRef(projection.RepoId, projection.ExternalId, projection.TargetType));
        }

        // LAST, and it has to be last. See the remarks above.
        task.LoadStamps(change.UpdatedAt, change.DeletedAt);

        return task;
    }
}
