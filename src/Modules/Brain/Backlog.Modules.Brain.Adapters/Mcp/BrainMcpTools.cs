using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Brain.Adapters.Mcp;

/// <summary>
/// The Brain's MCP tool group — writing a new note and listing the review dates — with the
/// scope each tool requires and the notice the write raises. The Brain's inbound surface,
/// shipped from its adapters (local ADR 0074 §2); the channel composes it into the catalog.
/// </summary>
public static class BrainMcpTools
{
    /// <summary>The notice a new Brain note raises.</summary>
    public const string BrainChanges = "BrainFolderSource.NotifyContentChanged, called by the note writer and the folder watcher: the Brain panels";

    /// <summary>
    /// <c>capture_note</c> and <c>list_brain_reviews</c> (local ADR 0054 §6). Always listed:
    /// the Brain has no switch of its own — it is a scope of the devbook tools, behind the
    /// same (absent) key.
    /// </summary>
    public static McpToolGroup Brain { get; } = new(
        FeatureKey: null,
        typeof(BrainTools),
        [BrainTools.CaptureNote, BrainTools.ListBrainReviews]);

    /// <summary>The Brain's group, scopes and notice.</summary>
    public static McpToolSet Tools { get; } = new(
        [Brain],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // A new note is the person's own work, as a backlog write is.
            [BrainTools.CaptureNote] = McpScopes.WorkWrite,

            // Read beside the Devbook's reads, under the same scope.
            [BrainTools.ListBrainReviews] = McpScopes.DevbookRead,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BrainTools.CaptureNote] = BrainChanges,
        });
}
