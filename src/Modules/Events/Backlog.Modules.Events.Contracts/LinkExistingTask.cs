namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>LinkExistingTask</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>LinkExistingTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class LinkExistingTask
{
    /// <summary>Links a task this backlog holds, by id, as purpose Linked. Writes nothing to the
    /// task. Refused for an id the backlog does not hold (<c>event_task.not_in_backlog</c>).</summary>
    public sealed record Command(Guid Id, string TaskId);
}
