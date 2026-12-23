using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Mcp;
using Backlog.SharedKernel;

namespace Backlog.Modules.Work.UnitTests.Tasks.Mcp;

/// <summary>
/// The tracker's ten tools over one set of ports, each its use case's real <c>Tool</c> over its
/// real <c>Handler</c>, unwrapped: what a session calling the server reaches, minus the pipeline
/// (local ADR 0085 §6). The tests call a tool the way the SDK does, through its method, so an
/// argument the tool maps wrongly fails here.
/// </summary>
internal sealed class TrackerToolCalls(
    TaskHandlersDouble entries,
    IRepositoryDirectory repositories,
    IDevbookReferenceResolver devbookReferences,
    TimeProvider? clock = null,
    ISessionRequestStore? sessionRequests = null,
    IAppFeatureSettings? features = null,
    IAgentSessionSource? sessions = null)
{
    public const string FindItem = Work.Tasks.FindItem.Tool.Name;
    public const string ReadItem = Work.Tasks.ReadItem.Tool.Name;
    public const string Transition = TransitionItem.Tool.Name;
    public const string SetBlocked = SetItemBlocked.Tool.Name;
    public const string Comment = CommentOnItem.Tool.Name;
    public const string LinkChange = Work.Tasks.LinkChange.Tool.Name;
    public const string LinkSession = Work.Tasks.LinkSession.Tool.Name;
    public const string CreateItem = Work.Tasks.CreateItem.Tool.Name;
    public const string SetDevbookReferences = SetItemDevbookReferences.Tool.Name;
    public const string ListDevbookReferences = ListItemDevbookReferences.Tool.Name;

    /// <summary>What a comment records in the entry's usage history.</summary>
    public const string CommentUsageAction = CommentOnItem.UsageAction;

    public Task<EntryRefPayload> FindItemAsync(
        Guid? id = null,
        string? repoId = null,
        string? externalId = null,
        string? title = null,
        string? status = null,
        string? repository = null,
        string? tag = null,
        CancellationToken cancellationToken = default) =>
        new Work.Tasks.FindItem.Tool(new Work.Tasks.FindItem.Handler(new HandlerTaskReads(entries), repositories))
            .FindItemAsync(id, repoId, externalId, title, status, repository, tag, cancellationToken);

    public Task<Work.Tasks.ReadItem.Response> ReadItemAsync(Guid id, CancellationToken cancellationToken = default) =>
        new Work.Tasks.ReadItem.Tool(new Work.Tasks.ReadItem.Handler(new HandlerTaskReads(entries))).ReadItemAsync(id, cancellationToken);

    public Task<TransitionItem.Response> TransitionAsync(
        Guid id,
        string status,
        string? sessionId = null,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new TransitionItem.Tool(new TransitionItem.Handler(entries, entries, entries))
            .TransitionAsync(id, status, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<SetItemBlocked.Response> SetBlockedAsync(
        Guid id,
        bool blocked,
        string? sessionId = null,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new SetItemBlocked.Tool(new SetItemBlocked.Handler(entries, entries, entries, clock))
            .SetBlockedAsync(id, blocked, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<CommentOnItem.Response> CommentAsync(
        Guid id,
        string text,
        string? sessionId = null,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new CommentOnItem.Tool(new CommentOnItem.Handler(entries, entries, entries, entries, clock))
            .CommentAsync(id, text, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<Work.Tasks.LinkChange.Response> LinkChangeAsync(
        Guid id,
        string repository,
        string externalId,
        string? sessionId = null,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new Work.Tasks.LinkChange.Tool(new Work.Tasks.LinkChange.Handler(entries, repositories))
            .LinkChangeAsync(id, repository, externalId, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<Work.Tasks.LinkSession.Response> LinkSessionAsync(
        Guid id,
        string repository,
        string sessionId,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new Work.Tasks.LinkSession.Tool(new Work.Tasks.LinkSession.Handler(entries, entries, entries, repositories, sessionRequests, features, sessions))
            .LinkSessionAsync(id, repository, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<EntryRefPayload> CreateItemAsync(
        string rawText,
        string? repository = null,
        string? sessionId = null,
        CancellationToken cancellationToken = default) =>
        new Work.Tasks.CreateItem.Tool(new Work.Tasks.CreateItem.Handler(entries, entries, repositories))
            .CreateItemAsync(rawText, repository, sessionId, cancellationToken);

    public Task<DevbookReferencesPayload> SetDevbookReferencesAsync(
        Guid id,
        string repository,
        string[] references,
        string? sessionId = null,
        DateTimeOffset? expectedUpdatedAt = null,
        CancellationToken cancellationToken = default) =>
        new SetItemDevbookReferences.Tool(new SetItemDevbookReferences.Handler(entries, repositories, devbookReferences))
            .SetDevbookReferencesAsync(id, repository, references, sessionId, expectedUpdatedAt, cancellationToken);

    public Task<DevbookReferencesPayload> ListDevbookReferencesAsync(
        Guid id,
        string repository,
        CancellationToken cancellationToken = default) =>
        new ListItemDevbookReferences.Tool(new ListItemDevbookReferences.Handler(new HandlerTaskReads(entries), repositories, devbookReferences))
            .ListDevbookReferencesAsync(id, repository, cancellationToken);
}

/// <summary><c>list_entries</c> and <c>get_plan_items</c> over one port, each its real Tool over its real Handler.</summary>
internal sealed class WorkToolCalls(TaskHandlersDouble entries, IRepositoryDirectory repositories)
{
    public const string ListEntries = Work.Tasks.ListEntries.Tool.Name;
    public const string GetPlanItems = Work.Tasks.GetPlanItems.Tool.Name;

    public Task<Work.Tasks.ListEntries.Response> ListEntriesAsync(string repository, string[]? status = null, bool includeBody = false, CancellationToken cancellationToken = default) =>
        new Work.Tasks.ListEntries.Tool(new Work.Tasks.ListEntries.Handler(new HandlerTaskReads(entries), repositories)).ListEntriesAsync(repository, status, includeBody, cancellationToken);

    public Task<Work.Tasks.GetPlanItems.Response> GetPlanItemsAsync(string planId, string[]? status = null, bool includeBody = false, CancellationToken cancellationToken = default) =>
        new Work.Tasks.GetPlanItems.Tool(new Work.Tasks.GetPlanItems.Handler(new HandlerTaskReads(entries))).GetPlanItemsAsync(planId, status, includeBody, cancellationToken);
}

/// <summary><c>start_session</c> over its ports, its real Tool over its real Handler.</summary>
internal sealed class EntrySessionToolCalls(
    TaskHandlersDouble entries,
    IRepositoryDirectory repositories,
    IEntrySessionRequests requests,
    IRoadmapTagSource roadmap,
    IRegisteredClones? clones = null)
{
    public const string StartSession = StartEntrySession.Tool.Name;

    public Task<StartEntrySession.Response> StartSessionAsync(
        Guid id,
        string? repository = null,
        string? sessionId = null,
        CancellationToken cancellationToken = default) =>
        new StartEntrySession.Tool(new StartEntrySession.Handler(entries, repositories, requests, roadmap, clones))
            .StartSessionAsync(id, repository, sessionId, cancellationToken);
}

/// <summary>
/// The read port over the handlers double a tool test fakes the backlog with, so a query tool reads
/// the entries and versions its command tools read. The linked-source reads are no tool's.
/// </summary>
internal sealed class HandlerTaskReads(TaskHandlersDouble entries) : ITaskReads
{
    public Task<IReadOnlyList<TaskView>> ListAsync(CancellationToken cancellationToken = default) => entries.ListAsync(cancellationToken);

    public Task<TaskView?> GetAsync(Guid id, CancellationToken cancellationToken = default) => entries.GetAsync(id, cancellationToken);

    public Task<DateTimeOffset?> GetVersionAsync(Guid id, CancellationToken cancellationToken = default) => entries.GetUpdatedAtAsync(id, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => entries.CountAsync(cancellationToken);

    public Task<IReadOnlyList<ListDisconnectedSources.Row>> ListLinkedAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("No tool lists linked sources.");

    public Task<IReadOnlyList<ListDeletedLinkedSources.Row>> ListDeletedLinkedAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("No tool lists deleted linked sources.");
}
