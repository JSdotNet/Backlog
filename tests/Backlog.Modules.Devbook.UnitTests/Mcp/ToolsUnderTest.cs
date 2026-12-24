using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;

namespace Backlog.Modules.Devbook.UnitTests.Mcp;

// The Devbook's MCP tools these tests call, each its use case's Tool over its Handler as the
// module composes them, grouped as the tests group them and built from the ports the tests hand
// in. The pipeline is left out: what it adds is the HostComposition tests' (local ADR 0085 §12).
// The sync tools answer through the handler's completed task, so a refusal still throws at the call.

/// <summary>The chapter tools: <c>devbook_list_contexts</c>, <c>devbook_list_chapters</c>,
/// <c>devbook_read_chapter</c>, <c>list_annotations</c> and <c>resolve_annotation</c>.</summary>
internal sealed class DevbookToolsUnderTest(
    IDevbookFolderSource folders,
    IDevbookAnnotationStore annotations,
    IRepositoryDirectory repositories,
    IDevbookPersonalSource? brain = null)
{
    public KnowledgeContextsPayload ListContextsFor(string repository) =>
        new ListContexts.Tool(new ListContexts.Handler(folders, repositories, brain)).ListContextsFor(repository).GetAwaiter().GetResult();

    public Task<KnowledgeChaptersPayload> ListChaptersAsync(string repository, CancellationToken cancellationToken = default) =>
        new ListChapters.Tool(new ListChapters.Handler(folders, annotations, repositories)).ListChaptersAsync(repository, cancellationToken);

    public Task<ChapterPayload> ReadChapterAsync(string repository, string chapterPath, bool review = false, CancellationToken cancellationToken = default) =>
        new ReadChapter.Tool(new ReadChapter.Handler(folders, annotations, repositories, brain)).ReadChapterAsync(repository, chapterPath, review, cancellationToken);

    public AnnotationsPayload ListAnnotationsOn(string repository, string chapterPath) =>
        new ListAnnotations.Tool(new ListAnnotations.Handler(folders, annotations, repositories)).ListAnnotationsOn(repository, chapterPath).GetAwaiter().GetResult();

    public ChapterNotePayload ResolveAnnotationFor(string repository, Guid note, string? sessionId = null) =>
        new ResolveAnnotation.Tool(new ResolveAnnotation.Handler(annotations, repositories)).ResolveAnnotationFor(repository, note, sessionId).GetAwaiter().GetResult();
}

/// <summary>The <c>devbook.decision@1</c> tools and <c>devbook_remove_resolved_notes</c>.</summary>
internal sealed class DecisionToolsUnderTest(
    IDevbookSubjectStateStore subjects,
    IRepositoryDirectory repositories,
    IDevbookFolderSource folders,
    IDevbookAnnotationStore annotations,
    TimeProvider? clock = null)
{
    public DevbookStatePayload GetStateOf(string repository, DevbookSubjectArgument subject) =>
        new GetDecisionState.Tool(new GetDecisionState.Handler(subjects, repositories, folders)).GetStateOf(repository, subject).GetAwaiter().GetResult();

    public DevbookStatePayload SetStateOf(string repository, DevbookSubjectArgument subject, string state, string? sessionId = null) =>
        new SetDecisionState.Tool(new SetDecisionState.Handler(subjects, repositories, folders)).SetStateOf(repository, subject, state, sessionId).GetAwaiter().GetResult();

    public DevbookNotesPayload ListNotesOn(string repository, string address) =>
        new ListNotes.Tool(new ListNotes.Handler(repositories, folders, annotations)).ListNotesOn(repository, address).GetAwaiter().GetResult();

    public DevbookNoteAnswer PostNoteOn(string repository, string address, string body, string? kind = null, string? replyTo = null, string? sessionId = null) =>
        new PostNote.Tool(new PostNote.Handler(repositories, folders, annotations, clock)).PostNoteOn(repository, address, body, kind, replyTo, sessionId).GetAwaiter().GetResult();

    public DevbookNoteAnswer ResolveNoteFor(string repository, string id, string? sessionId = null) =>
        new ResolveNote.Tool(new ResolveNote.Handler(repositories, folders, annotations)).ResolveNoteFor(repository, id, sessionId).GetAwaiter().GetResult();

    public DevbookRemovedNotesPayload RemoveResolvedNotesOn(string repository, string address, string? sessionId = null) =>
        new RemoveResolvedNotes.Tool(new RemoveResolvedNotes.Handler(repositories, folders, annotations)).RemoveResolvedNotesOn(repository, address, sessionId).GetAwaiter().GetResult();
}

/// <summary><c>list_sync_directions</c>.</summary>
internal sealed class SyncDirectionToolsUnderTest(IDevbookSyncDirectionStore directions, IRepositoryDirectory repositories)
{
    public SyncDirectionsPayload ListSyncDirectionsOf(string repository, IReadOnlyList<string>? units = null) =>
        new ListSyncDirections.Tool(new ListSyncDirections.Handler(directions, repositories)).ListSyncDirectionsOf(repository, units).GetAwaiter().GetResult();
}
