using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Domain;
using Backlog.Modules.Sync.Ports;
using Backlog.Modules.Sync.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sync;

/// <summary>The <c>ListInbox</c> use case: its query, and its handler, the module's own (local ADR 0085 §6).</summary>
public static class ListInbox
{
    /// <summary>The captures waiting for the calling owner. There is no filter and
    /// no paging parameter: the inbox is what has not been triaged yet, and a
    /// person who has thousands of those has a different problem.</summary>
    public sealed record Query(OwnerScope Scope);

    /// <summary>
    /// Projects the owner's live capture documents onto the inbox contract the
    /// phone, the desktop pane, and the editor extension read (local ADR 0087 §7).
    /// <para>
    /// The payload is copied, not understood: the one reading it does is handing the
    /// <c>@name</c> tag back as the person, so no reader has to know the convention.
    /// Rule: .devbook/domain/inbox/domain.invariants.md#invariant-the-captures-person-travels-as-its-one-name-tag
    /// </para>
    /// </summary>
    public sealed class Handler(ITaskReplica replica)
        : IQueryHandler<Query, Result<IReadOnlyList<InboxItem>>>
    {
        public async Task<Result<IReadOnlyList<InboxItem>>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var captures = await replica.ListCaptures(query.Scope.OwnerId, cancellationToken);

            IReadOnlyList<InboxItem> items =
            [
                .. captures.Select(record => Project(record.Change)),
            ];

            return Result.Success(items);
        }

        /// <summary>A capture document as the inbox contract reads it. Shared with
        /// the capture handler, which answers a retried id with the stored capture
        /// and must answer it in the same shape the list does.</summary>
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
}
