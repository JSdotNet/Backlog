using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Inbox.Adapters.Mcp;

/// <summary>
/// The Inbox's MCP tool group, with the scope each tool requires and the notice each write
/// raises. The Inbox's inbound surface, shipped from its adapters (local ADR 0074 §2); the
/// channel composes it into the catalog.
/// </summary>
public static class InboxMcpTools
{
    /// <summary>The notice an Inbox write raises.</summary>
    public const string InboxChanges = "IInboxChangeSignal, raised by InboxTools once a write lands: the Inbox pane and surface";

    /// <summary>The Inbox's captures, and capturing into it: no flag gates them, so they are
    /// always listed.</summary>
    public static McpToolGroup Inbox { get; } = new(
        FeatureKey: null,
        typeof(InboxTools),
        [InboxTools.ListInboxItems, InboxTools.ReadInboxItem, InboxTools.ArchiveInboxItem, InboxTools.CaptureToInbox]);

    /// <summary>The Inbox's group, scopes and notices. A capture is write-only
    /// (<c>inbox:capture</c>); the Inbox's reads and its archive are the backlog's.</summary>
    public static McpToolSet Tools { get; } = new(
        [Inbox],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [InboxTools.ListInboxItems] = McpScopes.WorkRead,
            [InboxTools.ReadInboxItem] = McpScopes.WorkRead,
            [InboxTools.ArchiveInboxItem] = McpScopes.WorkWrite,
            [InboxTools.CaptureToInbox] = McpScopes.InboxCapture,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [InboxTools.CaptureToInbox] = InboxChanges,
            [InboxTools.ArchiveInboxItem] = InboxChanges,
        });
}
