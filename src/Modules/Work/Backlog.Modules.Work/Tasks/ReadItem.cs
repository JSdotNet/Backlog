using System.ComponentModel;

using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>read_item</c>: one entry as its text, byte for byte what the pane would save, with the
/// version read, which a write hands back as <c>expectedUpdatedAt</c>.
/// </summary>
/// <remarks>Rules: .devbook/domain/work/context.md#over-mcp</remarks>
public static class ReadItem
{
    public sealed record Query(Guid Id);

    /// <summary>One entry as its text, which in this product is the entry itself.</summary>
    /// <param name="Markdown">Exactly what <c>EntryTextParser.ToRawText</c> composes, metadata line
    /// and all: byte for byte what the pane would save.</param>
    /// <param name="DevbookReferences">The Devbook pages and chapters the entry points at, as stored
    /// (<c>path</c> or <c>path#anchor</c>). Never part of the text: saving the markdown leaves them
    /// alone, and <c>set_devbook_references</c> changes them.</param>
    public sealed record Response(Guid Id, string Title, string Status, string Markdown, IReadOnlyList<string> DevbookReferences)
    {
        /// <summary>Who the entry waits on, or null — the <c>waiting:</c> token the
        /// markdown already carries, read out so a session need not parse the line.</summary>
        public string? WaitingFor { get; init; }

        /// <summary>The day to follow up, or null — the <c>followup:</c> token.</summary>
        public DateOnly? FollowUpOn { get; init; }

        /// <summary>The version of the entry this read is — when the store last wrote
        /// it. A write tool given it back as <c>expectedUpdatedAt</c> is refused with
        /// <c>tasks.stale_write</c> once somebody has saved the entry since, so a change
        /// built on this read never overwrites one it did not see. Null where the store
        /// keeps no versions.</summary>
        public DateTimeOffset? UpdatedAt { get; init; }
    }

    /// <param name="versions">The version the store holds of a task.</param>
    /// <param name="get">One task by its id.</param>
    public sealed class Handler(IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> versions, IQueryHandler<GetTask.Query, TaskView?> get) : IQueryHandler<Query, Response>
    {
        public async Task<Response> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            // The version before the entry, so a save landing between the two reads
            // leaves the answer pinned to the older version: a write built on it is
            // refused rather than allowed to overwrite the save it never saw.
            var version = await versions.Handle(new GetTaskVersion.Query(query.Id), cancellationToken).ConfigureAwait(false);
            var entry = await get.RequireAsync(query.Id, cancellationToken).ConfigureAwait(false);

            // ToRawText and not the Body alone. The body omits the title and the
            // metadata line, so a session editing what it was given here would hand
            // back an entry with no status, no priority and no repository - and the
            // grammar would read that as an edit that removed them.
            return new Response(
                entry.Id,
                entry.Title,
                EnumMap.ToWire(entry.Status),
                EntryTextParser.ToRawText(entry),
                entry.DevbookReferences)
            {
                WaitingFor = entry.WaitingFor?.Who,
                FollowUpOn = entry.WaitingFor?.FollowUpOn,
                UpdatedAt = version
            };
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Query"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(IQueryHandler<Query, Response> handler)
    {
        public const string Name = "read_item";

        [McpServerTool(Name = Name, Title = "Read a backlog entry", ReadOnly = true, Idempotent = true, OpenWorld = false)]
        [Description(
            "One backlog entry as its markdown, metadata line and sub-items included - byte for byte what the app "
            + "would save - plus the Devbook pages and chapters it points at, which are not part of the markdown - and "
            + "updatedAt, the version read: hand it back to a write tool as expectedUpdatedAt so the write is refused "
            + "if the entry changed since. Read-only.")]
        public Task<Response> ReadItemAsync(
            [Description("The entry's id, as a GUID. find_item is how you get one.")]
            Guid id,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Query(id), cancellationToken);
    }
}
