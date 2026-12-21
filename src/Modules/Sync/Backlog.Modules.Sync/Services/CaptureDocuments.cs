using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Modules.Sync.Services;

/// <summary>
/// A capture as the exchange stores it: a task-shaped document of its own kind, and the inbox
/// contract every reader is answered in. Shared by the capture, list, acknowledge, edit and push
/// use cases and the in-memory replica, so no use case owns it (local ADR 0085 §6).
/// </summary>
internal static class CaptureDocuments
{
    /// <summary>The document kind of a capture. Not a task type: the desktop's
    /// Tasks vocabulary has no member for it, on purpose (see the remarks of <c>CaptureInboxItem.Handler</c>).
    /// The same literal is read in <c>InMemoryTaskReplica</c>, in
    /// <c>CosmosTaskReplica</c>, in <c>TaskChangePrecedence</c>, and in the
    /// desktop's <c>TaskFeedMerge</c>.</summary>
    internal const string Type = "capture";

    /// <summary>A capture document as the inbox contract reads it: the list, the
    /// capture that answers a retried id with the stored capture, and the edit all
    /// answer it in this one shape.</summary>
    internal static InboxItem Project(TaskChange change)
    {
        var task = change.Task;
        var tags = new List<string>();
        string? person = null;

        foreach (var tag in task.Tags)
        {
            // The first @name is the person; the endpoint refuses a tag that
            // reads as one, so there is only ever the one the handler wrote.
            if (person is null && tag.StartsWith('@') && tag.Length > 1) person = tag[1..];
            else tags.Add(tag);
        }

        return new InboxItem(
            change.Id,
            task.Title,
            task.SourceInboxId ?? string.Empty,
            task.CreatedAt,
            string.IsNullOrEmpty(task.ContentMd) ? null : task.ContentMd,
            tags,
            person,
            task.Attachments);
    }
}
