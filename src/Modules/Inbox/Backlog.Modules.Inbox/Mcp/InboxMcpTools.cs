using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Inbox.Mcp;

/// <summary>
/// The Inbox's MCP tool group, with the scope each tool requires and the notice each write
/// raises. The Inbox's inbound surface, shipped from the module (local ADR 0085 §8); the
/// channel composes it into the catalog.
/// </summary>
public static class InboxMcpTools
{
    /// <summary>The notice an Inbox write raises.</summary>
    public const string InboxChanges = "IInboxChangeNotice, raised by the Inbox module once an item write commits: the Inbox pane and surface";

    /// <summary>The Inbox's captures, and capturing into it: no flag gates them, so they are
    /// always listed. One group per use case, because a group is a tool class and each tool
    /// sits in its use case's file (local ADR 0085 §6).</summary>
    public static IReadOnlyList<McpToolGroup> Inbox { get; } =
    [
        Group(typeof(ListInboxItems.Tool), ListInboxItems.Tool.Name),
        Group(typeof(ReadInboxItem.Tool), ReadInboxItem.Tool.Name),
        Group(typeof(ArchiveInboxItem.Tool), ArchiveInboxItem.Tool.Name),
        Group(typeof(CaptureToInbox.Tool), CaptureToInbox.Tool.Name),
    ];

    /// <summary>The Inbox's groups, scopes and notices. A capture is write-only
    /// (<c>inbox:capture</c>); the Inbox's reads and its archive are the backlog's.</summary>
    public static McpToolSet Tools { get; } = new(
        [.. Inbox],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ListInboxItems.Tool.Name] = McpScopes.WorkRead,
            [ReadInboxItem.Tool.Name] = McpScopes.WorkRead,
            [ArchiveInboxItem.Tool.Name] = McpScopes.WorkWrite,
            [CaptureToInbox.Tool.Name] = McpScopes.InboxCapture,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CaptureToInbox.Tool.Name] = InboxChanges,
            [ArchiveInboxItem.Tool.Name] = InboxChanges,
        });

    private static McpToolGroup Group(Type tool, string name) => new(FeatureKey: null, tool, [name]);
}
