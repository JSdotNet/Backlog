using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Inbox;

/// <summary>
/// <c>list_inbox_items</c>: an agent lists the Inbox's captures, newest first, narrowed by status,
/// channel, kind and the days captured (local ADR 0100; .devbook/domain/inbox/features.md#work-the-queue-over-mcp).
/// </summary>
public static class ListInboxItems
{
    public sealed record Query(string? Status, string? Channel, string? Kind, DateOnly? From, DateOnly? To);

    /// <summary>Reads the snapshot's items through <see cref="IInboxReads"/>; a status the Inbox has not, or a
    /// window whose last day falls before its first, is refused as the tool's failure.</summary>
    public sealed class Handler(IInboxReads reads) : IQueryHandler<Query, InboxItemsPayload>
    {
        public async Task<InboxItemsPayload> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var wanted = InboxToolArguments.StatusFilter(query.Status).ValueOrThrow();

            if (query.From is { } first && query.To is { } last && last < first)
            {
                throw McpFailure.From(Error.Validation("inbox.window_reversed", "to falls before from."));
            }

            var all = await reads.ListItemsAsync(cancellationToken).ConfigureAwait(false);

            var items = all
                .Where(item => wanted is null || item.Status == wanted)
                .Where(item => query.Channel is null || string.Equals(item.Channel, query.Channel, StringComparison.OrdinalIgnoreCase))
                .Where(item => query.Kind is null || string.Equals(item.KindSlug, query.Kind, StringComparison.OrdinalIgnoreCase))
                .Where(item => query.From is null || DateOnly.FromDateTime(item.CapturedAt.UtcDateTime) >= query.From)
                .Where(item => query.To is null || DateOnly.FromDateTime(item.CapturedAt.UtcDateTime) <= query.To)
                .OrderByDescending(item => item.CapturedAt)
                .Select(InboxItemSummaryPayload.From)
                .ToList();

            return new InboxItemsPayload(items);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, InboxItemsPayload> handler)
    {
        public const string Name = "list_inbox_items";

    [McpServerTool(Name = Name, Title = "List the Inbox's captures", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "The Inbox's captures, newest first: id, title, kind, channel, captured_at, status, the body's length and a "
            + "short preview, how many attachments each holds, and a deferred item's review day (deferredUntil, "
            + "yyyy-MM-dd; null for any other item and for a deferral with no date). Unprocessed only unless status says otherwise. "
            + "Read one in full with read_inbox_item. Read-only.")]
        public Task<InboxItemsPayload> ListAsync(
            [Description("Optional. unprocessed (the default), triaged, deferred, archived, or all.")]
            string? status = null,
            [Description("Optional. Only captures from this channel, e.g. mobile, web, manual.")]
            string? channel = null,
            [Description("Optional. Only captures of this kind, e.g. note, youtube, link, image.")]
            string? kind = null,
            [Description("Optional. The first day captured, yyyy-MM-dd, in UTC, inclusive.")]
            DateOnly? from = null,
            [Description("Optional. The last day captured, yyyy-MM-dd, in UTC, inclusive.")]
            DateOnly? to = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(status, channel, kind, from, to), cancellationToken);
    }
}
