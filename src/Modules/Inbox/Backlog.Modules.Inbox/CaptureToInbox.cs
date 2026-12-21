using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Inbox;

/// <summary>
/// <c>capture_to_inbox</c>: an agent captures an action the person wants to act on into the Inbox, as
/// the Inbox's own Add by hand does, through the pane's <see cref="CaptureItem"/>, so it reaches
/// clarify (local ADR 0100). An open Inbox hears it on <c>IInboxChangeNotice</c>.
/// </summary>
public static class CaptureToInbox
{
    [OutsideUnitOfWork("Captures through the CaptureItem handler, whose command runs in its own unit of work.")]
    public sealed record Command(string Title, string? Body, string? SourceUrl);

    public sealed class Handler(ICommandHandler<CaptureItem.Command, Result<InboxItemDto>> capture)
        : ICommandHandler<Command, InboxItemSummaryPayload>
    {
        public async Task<InboxItemSummaryPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            // Manual: the domain's word for "by hand" — somebody deciding to capture, which an
            // assistant asked to remember something is, rather than a capture arriving from a
            // device or a feed. The title is the module's to trim and collapse, so the guard is
            // the one the capture field meets.
            var captured = await capture
                .Handle(new CaptureItem.Command(command.Title, command.Body, InboxEnumMap.ManualChannel, command.SourceUrl), cancellationToken)
                .ConfigureAwait(false);
            return captured switch
            {
                Ok<InboxItemDto>(var item) => InboxItemSummaryPayload.From(item),
                Failure { Error: var error } => throw McpFailure.From(error),
            };
        }
    }

    // Not idempotent: Add by hand keeps no key a second call could match on, so the
    // same title sent twice is two captures — a client must not retry one that may have
    // landed. Not destructive: nothing that was there changes. Closed: the Inbox is this
    // machine's, and a capture reaches the phone only through the sync it already has.
    /// <summary>The MCP tool: maps its arguments to the <see cref="Command"/>.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, InboxItemSummaryPayload> handler)
    {
        public const string Name = "capture_to_inbox";

    [McpServerTool(Name = Name, Title = "Capture into the Inbox", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Captures something the person wants to act on — a reminder, a to-do, a thing to look into — into the "
            + "Inbox as a new unprocessed item, as the Inbox's own Add by hand does, so the person clarifies it later: "
            + "what it is, and where it goes. Use capture_note instead for a note already judged worth keeping as "
            + "knowledge; that one goes straight into the Brain. Calling this twice captures twice. Answers the new "
            + "item, its id first. Refused for a blank title (inbox.item.needs_title) or a source link that is no "
            + "http or https address (inbox.capture.source_not_a_link).")]
        public Task<InboxItemSummaryPayload> CaptureAsync(
            [Description("The capture's title: one line, as the person would say it. Line breaks become spaces.")]
            string title,
            [Description("Optional. Notes under the title, in Markdown, kept as the item's body as text, trimmed.")]
            string? body = null,
            [Description("Optional. The link the capture is about, an absolute http or https address.")]
            string? sourceUrl = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(title, body, sourceUrl), cancellationToken);
    }
}
