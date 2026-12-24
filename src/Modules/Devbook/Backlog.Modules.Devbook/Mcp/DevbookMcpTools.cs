using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Handlers;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Devbook.Mcp;

/// <summary>
/// The Devbook's MCP tools — reading chapters and their notes, the subjects' workflow state, and
/// the sync directions — each its use case's <c>Tool</c>, with the scope each tool requires and
/// the notice each write raises. The Devbook's inbound surface (local ADR 0085 §8); the channel
/// composes it into the catalog. Always listed: the Devbook is not switchable. The Brain is a
/// scope of these tools (<c>#brain</c>), read through the personal source; the Brain's own two
/// tools ship from the Brain module.
/// </summary>
public static class DevbookMcpTools
{
    /// <summary>The notice a reading-note write raises.</summary>
    public const string AnnotationChanges = "IDevbookAnnotationStore.Changed, a singleton raised on every write: the Devbook panels' notes";

    /// <summary>The notice a subject-state write raises.</summary>
    public const string SubjectStateChanges = "IDevbookSubjectStateStore.Changed, a singleton raised on every write: the Devbook panels' subject state";

    /// <summary>
    /// The chapter tools. Always listed: the Devbook is not switchable. The one write is among
    /// them because §7's rule is one check per area, not one per verb: somebody who has switched
    /// the devbook off has switched off the notes it would resolve just as much as the chapters it
    /// would read.
    /// </summary>
    public static IReadOnlyList<McpToolGroup> Devbook { get; } =
    [
        new(FeatureKey: null, typeof(ListContexts.Tool), [ListContexts.Tool.Name]),
        new(FeatureKey: null, typeof(ListChapters.Tool), [ListChapters.Tool.Name]),
        new(FeatureKey: null, typeof(ReadChapter.Tool), [ReadChapter.Tool.Name]),
        new(FeatureKey: null, typeof(ListAnnotations.Tool), [ListAnnotations.Tool.Name]),
        new(FeatureKey: null, typeof(ResolveAnnotation.Tool), [ResolveAnnotation.Tool.Name]),
    ];

    /// <summary>The subjects' workflow state and the notes the app keeps against a chapter:
    /// five of the seven operations of <c>devbook.decision@1</c> plus
    /// <c>devbook_remove_resolved_notes</c>.</summary>
    public static IReadOnlyList<McpToolGroup> Decisions { get; } =
    [
        new(FeatureKey: null, typeof(GetDecisionState.Tool), [GetDecisionState.Tool.Name]),
        new(FeatureKey: null, typeof(SetDecisionState.Tool), [SetDecisionState.Tool.Name]),
        new(FeatureKey: null, typeof(ListNotes.Tool), [ListNotes.Tool.Name]),
        new(FeatureKey: null, typeof(PostNote.Tool), [PostNote.Tool.Name]),
        new(FeatureKey: null, typeof(ResolveNote.Tool), [ResolveNote.Tool.Name]),
        new(FeatureKey: null, typeof(RemoveResolvedNotes.Tool), [RemoveResolvedNotes.Tool.Name]),
    ];

    /// <summary>The per-unit sync directions.</summary>
    public static IReadOnlyList<McpToolGroup> SyncDirections { get; } =
    [
        new(FeatureKey: null, typeof(ListSyncDirections.Tool), [ListSyncDirections.Tool.Name]),
    ];

    /// <summary>Each tool's handler, under the interface its <c>Tool</c> takes, inside the
    /// module's <c>AddHandlers</c> so a call runs through the pipeline (local ADR 0085 §12).</summary>
    internal static void AddToolHandlers(IServiceCollection handlers)
    {
        handlers.AddTransient<IQueryHandler<ListContexts.Query, KnowledgeContextsPayload>, ListContexts.Handler>();
        handlers.AddTransient<IQueryHandler<ListChapters.Query, KnowledgeChaptersPayload>, ListChapters.Handler>();
        handlers.AddTransient<IQueryHandler<ReadChapter.Query, ChapterPayload>, ReadChapter.Handler>();
        handlers.AddTransient<IQueryHandler<ListAnnotations.Query, AnnotationsPayload>, ListAnnotations.Handler>();
        handlers.AddTransient<ICommandHandler<ResolveAnnotation.Command, ChapterNotePayload>, ResolveAnnotation.Handler>();
        handlers.AddTransient<IQueryHandler<GetDecisionState.Query, DevbookStatePayload>, GetDecisionState.Handler>();
        handlers.AddTransient<ICommandHandler<SetDecisionState.Command, DevbookStatePayload>, SetDecisionState.Handler>();
        handlers.AddTransient<IQueryHandler<ListNotes.Query, DevbookNotesPayload>, ListNotes.Handler>();
        handlers.AddTransient<ICommandHandler<PostNote.Command, DevbookNoteAnswer>, PostNote.Handler>();
        handlers.AddTransient<ICommandHandler<ResolveNote.Command, DevbookNoteAnswer>, ResolveNote.Handler>();
        handlers.AddTransient<ICommandHandler<RemoveResolvedNotes.Command, DevbookRemovedNotesPayload>, RemoveResolvedNotes.Handler>();
        handlers.AddTransient<IQueryHandler<ListSyncDirections.Query, SyncDirectionsPayload>, ListSyncDirections.Handler>();
    }

    /// <summary>The Devbook's groups, scopes and notices. No tool requires
    /// <c>devbook:decide</c>: approving and accepting are not served over MCP at all (local
    /// ADR 0093 §18).</summary>
    public static McpToolSet Tools { get; } = new(
        [.. Devbook, .. Decisions, .. SyncDirections],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ListContexts.Tool.Name] = McpScopes.DevbookRead,
            [ListChapters.Tool.Name] = McpScopes.DevbookRead,
            [ReadChapter.Tool.Name] = McpScopes.DevbookRead,
            [ListAnnotations.Tool.Name] = McpScopes.DevbookRead,
            [GetDecisionState.Tool.Name] = McpScopes.DevbookRead,
            [ListNotes.Tool.Name] = McpScopes.DevbookRead,
            [ListSyncDirections.Tool.Name] = McpScopes.DevbookRead,

            // devbook_set_state is a write because over MCP it sets draft and nothing else (§18).
            [ResolveAnnotation.Tool.Name] = McpScopes.DevbookWrite,
            [PostNote.Tool.Name] = McpScopes.DevbookWrite,
            [ResolveNote.Tool.Name] = McpScopes.DevbookWrite,

            // Destructive, yet devbook:write like its siblings: it removes only resolved notes,
            // each a tombstone, and the removal is restorable through the change set (ADR 0086 §7).
            [RemoveResolvedNotes.Tool.Name] = McpScopes.DevbookWrite,
            [SetDecisionState.Tool.Name] = McpScopes.DevbookWrite,
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ResolveAnnotation.Tool.Name] = AnnotationChanges,

            [SetDecisionState.Tool.Name] = SubjectStateChanges,
            [PostNote.Tool.Name] = AnnotationChanges,
            [ResolveNote.Tool.Name] = AnnotationChanges,
            [RemoveResolvedNotes.Tool.Name] = AnnotationChanges,
        })
    {
        FormerNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["list_knowledge_contexts"] = ListContexts.Tool.Name,
            ["list_knowledge_chapters"] = ListChapters.Tool.Name,
            ["read_knowledge_chapter"] = ReadChapter.Tool.Name,
        },
    };
}
