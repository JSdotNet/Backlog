using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Inbox;

/// <summary>
/// <c>archive_inbox_item</c>: an agent archives a capture it filed elsewhere, through the pane's own
/// <see cref="ArchiveItem"/>, so the write meets the pane's rules, save and replica outbox; nothing
/// here deletes (local ADR 0100). An open Inbox hears it on <c>IInboxChangeNotice</c>.
/// </summary>
public static class ArchiveInboxItem
{
    [OutsideUnitOfWork("Archives the capture through the ArchiveItem handler, whose command runs in its own unit of work.")]
    public sealed record Command(Guid Id);

    public sealed class Handler(ICommandHandler<ArchiveItem.Command, Result> archive, IInboxReads reads)
        : ICommandHandler<Command, InboxItemSummaryPayload>
    {
        public async Task<InboxItemSummaryPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var archived = await archive.Handle(new ArchiveItem.Command(command.Id), cancellationToken).ConfigureAwait(false);
            if (archived is Failure { Error: var firstError }) throw McpFailure.From(firstError);

            return InboxItemSummaryPayload.From(await InboxToolArguments.FindAsync(reads, command.Id, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, InboxItemSummaryPayload> handler)
    {
        public const string Name = "archive_inbox_item";

    [McpServerTool(Name = Name, Title = "Archive an Inbox capture", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Archives a capture once it has been filed elsewhere, as the Inbox's own Archive does: it leaves the "
            + "unprocessed list, stays restorable, and syncs to the other devices. Never deletes. Refused for an unknown "
            + "id (inbox.item.not_found) or a capture already archived (inbox.item.invalid_transition).")]
        public Task<InboxItemSummaryPayload> ArchiveAsync(
            [Description("The capture's id, as a GUID.")]
            Guid id,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(id), cancellationToken);
    }
}
