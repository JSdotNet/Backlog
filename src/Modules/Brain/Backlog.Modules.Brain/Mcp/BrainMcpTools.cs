using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Brain.Mcp;

/// <summary>
/// The Brain's MCP tool groups — writing a new note and listing the review dates — with the
/// scope each tool requires and the notice the write raises. The Brain's inbound surface, one
/// group per use case's tool (local ADR 0085 §6 and §8); the channel composes it into the catalog.
/// </summary>
public static class BrainMcpTools
{
    /// <summary>The notice a new Brain note raises.</summary>
    public const string BrainChanges = "BrainFolderSource.NotifyContentChanged, called by the note writer and the folder watcher: the Brain panels";

    /// <summary>What a Brain answer says when this host composed no Brain.</summary>
    internal const string NoBrainHere = "The Brain is not available in this host.";

    /// <summary>
    /// <c>capture_note</c> and <c>list_brain_reviews</c> (local ADR 0100 §6), one group each. Always
    /// listed: the Brain has no switch of its own — it is a scope of the devbook tools, behind the
    /// same (absent) key.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Brain { get; } =
    [
        new(FeatureKey: null, typeof(CaptureNote.Tool), [CaptureNote.Tool.Name]),
        new(FeatureKey: null, typeof(ListBrainReviews.Tool), [ListBrainReviews.Tool.Name]),
    ];

    /// <summary>Registers each tool's handler, which its <c>Tool</c> takes; called from the module's
    /// registration inside its <c>AddHandlers</c>.</summary>
    internal static void AddToolHandlers(IServiceCollection handlers)
    {
        handlers.AddTransient<ICommandHandler<CaptureNote.Command, CapturedNotePayload>, CaptureNote.Handler>();
        handlers.AddTransient<IQueryHandler<ListBrainReviews.Query, BrainReviewsPayload>, ListBrainReviews.Handler>();
    }

    /// <summary>The Brain's groups, scopes and notice.</summary>
    public static McpToolSet Tools { get; } = new(
        Brain,
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // A new note is the person's own work, as a backlog write is.
            [CaptureNote.Tool.Name] = McpScopes.WorkWrite,

            // Read beside the Devbook's reads, under the same scope.
            [ListBrainReviews.Tool.Name] = McpScopes.DevbookRead,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CaptureNote.Tool.Name] = BrainChanges,
        });
}
