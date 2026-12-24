using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Work.Tasks;

/// <summary>
/// <c>set_blocked</c>: marks an entry blocked by hand as of today's local date, or unblocks it.
/// Only the stored block: the status and the derived Blocked readiness are left alone, so nothing
/// is refused. Asking for the state the entry already has saves nothing, and a marked entry keeps
/// its day.
/// </summary>
/// <remarks>Term: .devbook/domain/work/domain.task.md#readiness</remarks>
public static class SetItemBlocked
{
    [OutsideUnitOfWork("Saves the entry's text through the SaveTaskFromText handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id, bool Blocked, DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>
    /// Whether an entry is marked blocked after a <c>set_blocked</c> call, and whether the call
    /// changed anything.
    /// </summary>
    /// <param name="Status">The lifecycle status, which marking an entry blocked never moves.</param>
    /// <param name="BlockedSince">The day the entry was marked blocked, or null when it is not marked;
    /// an entry already marked keeps its original day.</param>
    /// <param name="Changed">False when the entry was already where the call asked; nothing was saved.</param>
    public sealed record Response(
        Guid Id,
        string Title,
        string Status,
        DateOnly? BlockedSince,
        bool Changed);

    /// <param name="versions">The version the store holds of a task, which the save is pinned to.</param>
    /// <param name="get">One task by its id.</param>
    /// <param name="save">The text save, through which the write goes as entry text (local ADR 0096).</param>
    /// <param name="clock">Dates the block; null for <see cref="TimeProvider.System"/>.</param>
    public sealed class Handler(
        IQueryHandler<GetTaskVersion.Query, DateTimeOffset?> versions,
        IQueryHandler<GetTask.Query, TaskView?> get,
        ICommandHandler<SaveTaskFromText.Command, Result<SaveTaskFromText.Response>> save,
        TimeProvider? clock = null) : ICommandHandler<Command, Response>
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;

        public async Task<Response> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var (entry, version) = await versions.ReadPinnedAsync(get, command.Id, command.ExpectedUpdatedAt, cancellationToken).ConfigureAwait(false);

            // Already where the call asked. Saving anyway would restamp the entry and
            // push an edit nobody made to every other device - and on the marking side
            // it would re-date a block that already had its day.
            if ((entry.BlockedSince is not null) == command.Blocked)
            {
                return new Response(entry.Id, entry.Title, EnumMap.ToWire(entry.Status), entry.BlockedSince, Changed: false);
            }

            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
            var rewritten = EntryTextParser.WithBlocked(EntryTextParser.ToRawText(entry), command.Blocked ? today : null);

            var saved = await save.SavePinnedAsync(entry, rewritten, version, cancellationToken).ConfigureAwait(false);

            var result = saved.ValueOrThrow().Entry;

            return new Response(result.Id, result.Title, EnumMap.ToWire(result.Status), result.BlockedSince, Changed: true);
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, Response> handler)
    {
        public const string Name = "set_blocked";

        [McpServerTool(Name = Name, Title = "Mark a backlog entry blocked, or unblock it", ReadOnly = false, Idempotent = true, Destructive = false, OpenWorld = false)]
        [Description(
            "Marks one backlog entry blocked as of today, or unblocks it. Use it when something outside the backlog is "
            + "in the way; waiting on another entry is said with that entry's id instead. The status, the sub-items and "
            + "the dependencies are left alone. Asking for the state the entry already has changes nothing, and an "
            + "entry already marked keeps its day.")]
        public Task<Response> SetBlockedAsync(
            [Description("The entry's id, as a GUID.")]
            Guid id,
            [Description("True to mark the entry blocked, false to unblock it.")]
            bool blocked,
            [Description(ToolSupport.SessionIdDescription)]
            string? sessionId = null,
            [Description(ToolSupport.ExpectedUpdatedAtDescription)]
            DateTimeOffset? expectedUpdatedAt = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id, blocked, expectedUpdatedAt), cancellationToken);
    }
}
