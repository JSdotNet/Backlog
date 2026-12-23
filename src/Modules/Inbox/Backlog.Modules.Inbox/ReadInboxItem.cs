using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Inbox;

/// <summary>
/// <c>read_inbox_item</c>: an agent reads one capture in full, with its files' paths on this machine
/// (local ADR 0100; .devbook/domain/inbox/features.md#work-the-queue-over-mcp).
/// </summary>
public static class ReadInboxItem
{
    public sealed record Query(Guid Id);

    /// <summary>Reads the item through <see cref="IInboxReads"/>; an unknown id is refused as
    /// <c>inbox.item.not_found</c>.</summary>
    public sealed class Handler(IInboxReads reads) : IQueryHandler<Query, InboxItemPayload>
    {
        public async Task<InboxItemPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            return InboxItemPayload.From(await InboxToolArguments.FindAsync(reads, query.Id, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, InboxItemPayload> handler)
    {
        public const string Name = "read_inbox_item";

    [McpServerTool(Name = Name, Title = "Read an Inbox capture", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "One capture in full: its Markdown body, source URL, tags and status, a deferred item's review day "
            + "(deferredUntil; null when it has none), and each attachment's name, "
            + "content type, size and the file's path on this machine (null while it is not downloaded), so its "
            + "images can be read or copied. Refused for an unknown id (inbox.item.not_found). Read-only.")]
        public Task<InboxItemPayload> ReadAsync(
            [Description("The capture's id, as a GUID, from list_inbox_items.")]
            Guid id,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(id), cancellationToken);
    }
}
