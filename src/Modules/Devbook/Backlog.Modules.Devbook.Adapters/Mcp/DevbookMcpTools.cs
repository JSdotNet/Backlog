using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Devbook.Adapters.Mcp;

/// <summary>
/// The Devbook's MCP tool groups — reading chapters and their notes, the subjects' workflow
/// state, and the sync directions — with the scope each tool requires and the notice each
/// write raises. The Devbook's inbound surface, shipped from its adapters (local ADR 0085
/// §8); the channel composes it into the catalog. Always listed: the Devbook is not
/// switchable. The Brain is a scope of these tools (<c>#brain</c>), read through the personal
/// source; the Brain's own two tools ship from the Brain's adapters.
/// </summary>
public static class DevbookMcpTools
{
    /// <summary>The notice a reading-note write raises.</summary>
    public const string AnnotationChanges = "IDevbookAnnotationStore.Changed, a singleton raised on every write: the Devbook panels' notes";

    /// <summary>The notice a subject-state write raises.</summary>
    public const string SubjectStateChanges = "IDevbookSubjectStateStore.Changed, a singleton raised on every write: the Devbook panels' subject state";

    /// <summary>
    /// The devbook tools. Always listed: the Devbook is not switchable. The one write is in
    /// this group rather than a group of its own because §7's rule is one check per area, not
    /// one per verb: somebody who has switched the devbook off has switched off the notes it
    /// would resolve just as much as the chapters it would read.
    /// </summary>
    public static McpToolGroup Devbook { get; } = new(
        FeatureKey: null,
        typeof(DevbookTools),
        [
            DevbookTools.ListContexts,
            DevbookTools.ListChapters,
            DevbookTools.ReadChapter,
            DevbookTools.ListAnnotations,
            DevbookTools.ResolveAnnotation,
        ]);

    /// <summary>The subjects' workflow state and the notes the app keeps against a chapter.</summary>
    public static McpToolGroup Decisions => DecisionTools.Group;

    /// <summary>The per-unit sync directions.</summary>
    public static McpToolGroup SyncDirections => SyncDirectionTools.Group;

    /// <summary>The Devbook's groups, scopes and notices. No tool requires
    /// <c>devbook:decide</c>: approving and accepting are not served over MCP at all (local
    /// ADR 0093 §18).</summary>
    public static McpToolSet Tools { get; } = new(
        [Devbook, DecisionTools.Group, SyncDirectionTools.Group],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [DevbookTools.ListContexts] = McpScopes.DevbookRead,
            [DevbookTools.ListChapters] = McpScopes.DevbookRead,
            [DevbookTools.ReadChapter] = McpScopes.DevbookRead,
            [DevbookTools.ListAnnotations] = McpScopes.DevbookRead,
            [DecisionTools.GetState] = McpScopes.DevbookRead,
            [DecisionTools.ListNotes] = McpScopes.DevbookRead,
            [SyncDirectionTools.ListSyncDirections] = McpScopes.DevbookRead,

            // devbook_set_state is a write because over MCP it sets draft and nothing else (§18).
            [DevbookTools.ResolveAnnotation] = McpScopes.DevbookWrite,
            [DecisionTools.PostNote] = McpScopes.DevbookWrite,
            [DecisionTools.ResolveNote] = McpScopes.DevbookWrite,

            // Destructive, yet devbook:write like its siblings: it removes only resolved notes,
            // each a tombstone, and the removal is restorable through the change set (ADR 0086 §7).
            [DecisionTools.RemoveResolvedNotes] = McpScopes.DevbookWrite,
            [DecisionTools.SetState] = McpScopes.DevbookWrite,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [DevbookTools.ResolveAnnotation] = AnnotationChanges,

            [DecisionTools.SetState] = SubjectStateChanges,
            [DecisionTools.PostNote] = AnnotationChanges,
            [DecisionTools.ResolveNote] = AnnotationChanges,
            [DecisionTools.RemoveResolvedNotes] = AnnotationChanges,
        })
    {
        FormerNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["list_knowledge_contexts"] = DevbookTools.ListContexts,
            ["list_knowledge_chapters"] = DevbookTools.ListChapters,
            ["read_knowledge_chapter"] = DevbookTools.ReadChapter,
        },
    };
}
