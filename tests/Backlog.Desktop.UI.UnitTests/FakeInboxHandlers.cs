using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.UI;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The fake answered through the handlers the pane sends to, one per use case, each a call to the
/// fake's own act — the same screen a host composes over the real module, over the fake.
/// </summary>
internal sealed partial class FakeInboxItems
{
    private InboxDesktopHandlers? _handlers;

    /// <summary>The handlers over this fake, as the pane takes them.</summary>
    public InboxDesktopHandlers Handlers => _handlers ??= BuildHandlers();

    /// <summary>So a test that composes the pane by hand passes the fake where its handlers go.</summary>
    public static implicit operator InboxDesktopHandlers(FakeInboxItems fake) => fake.Handlers;

    /// <summary>The single-item act a batch runs, refused first for an id in <see cref="Refuse"/> —
    /// the way a test makes one item of a selection fail its command — and recorded under
    /// <see cref="Batches"/> once per run of the pane's batch.</summary>
    private Task<Result> OneOfBatch(string act, Guid id, Func<Task<Result>> one)
    {
        RecordBatch(act, id);
        return Refuse.TryGetValue(id, out var error) ? Task.FromResult(Result.Failure(error)) : one();
    }

    private InboxDesktopHandlers BuildHandlers() => new()
    {
        GetInbox = Query<GetInbox.Query, InboxSnapshotDto>((_, ct) => GetSnapshotAsync(ct)),
        CaptureItem = Command<CaptureItem.Command, Result<InboxItemDto>>((c, ct) => CaptureAsync(c.Title, c.Notes, c.Channel, c.SourceUrl, ct)),
        SetTags = Command<SetTags.Command, Result>((c, ct) => OneOfBatch("tags", c.Id, () => SetTagsAsync(c.Id, c.Tags, ct))),
        AssignRepositories = Command<AssignRepositories.Command, Result>((c, ct) => OneOfBatch("repositories", c.Id, () => AssignRepositoriesAsync(c.Id, c.RepoIds, ct))),
        RenameRepository = Command<Backlog.Modules.Inbox.Contracts.RenameRepository.Command, Result<Backlog.Modules.Inbox.Contracts.RenameRepository.Response>>(async (c, ct) =>
            await RenameRepositoryAsync(c.OldId, c.NewId, ct) is Ok<int>(var changed)
                ? Result.Success(new Backlog.Modules.Inbox.Contracts.RenameRepository.Response(changed))
                : Result.Failure<Backlog.Modules.Inbox.Contracts.RenameRepository.Response>(InboxErrors.ItemNotFound)),
        MoveToList = Command<MoveToList.Command, Result>((c, ct) => OneOfBatch("move", c.Id, () => MoveToListAsync(c.Id, c.ListId, ct))),
        ArchiveItem = Command<ArchiveItem.Command, Result>((c, ct) => c.DuplicateOf is { } duplicateOf
            ? ArchiveAsDuplicateAsync(c.Id, duplicateOf, ct)
            : OneOfBatch("archive", c.Id, () => ArchiveAsync(c.Id, ct))),
        DeleteItem = Command<DeleteItem.Command, Result>((c, ct) => OneOfBatch("delete", c.Id, () => DeleteAsync(c.Id, ct))),
        DeferItem = Command<DeferItem.Command, Result>((c, ct) => DeferAsync(c.Id, c.Until, ct)),
        ResurfaceItem = Command<ResurfaceItem.Command, Result>((c, ct) => ResurfaceAsync(c.Id, ct)),
        RestoreItem = Command<RestoreItem.Command, Result>((c, ct) => RestoreAsync(c.Id, ct)),
        ReturnToInbox = Command<ReturnToInbox.Command, Result>((c, ct) => c.MadeDone
            ? ReturnDoneNowToInboxAsync(c.Id, ct)
            : ReturnToInboxAsync(c.Id, c.DeleteTasks, ct)),
        ResurfaceDueItems = Command<ResurfaceDueItems.Command, Result<ResurfaceDueItems.Response>>(async (_, ct) =>
            await ResurfaceDueAsync(ct) is Ok<int>(var resurfaced)
                ? Result.Success(new ResurfaceDueItems.Response(resurfaced))
                : Result.Failure<ResurfaceDueItems.Response>(InboxErrors.ItemNotFound)),
        RouteToBacklog = Command<RouteToBacklog.Command, Result<InboxRoutedDto>>((c, ct) => c switch
        {
            { DoneNow: true } => RouteDoneNowAsync(c.Id, ct),
            { WaitingFor: { } waitingFor } => RouteWaitingForAsync(c.Id, waitingFor, c.Schedule, ct),
            _ => RouteToBacklogAsync(c.Id, c.EntryType, c.Schedule, ct),
        }),
        RouteToBrain = Command<RouteToBrain.Command, Result<RouteToBrain.Response>>((c, ct) => RouteToBrainAsync(c.Id, c.Folder, ct)),
        RouteToEvent = Command<RouteToEvent.Command, Result<RouteToEvent.Response>>((c, ct) => RouteToEventAsync(c.Id, ct)),
        RouteBatchToBacklog = Command<RouteBatchToBacklog.Command, Result<RouteBatchToBacklog.Response>>((c, ct) =>
            RouteToBacklogAsync(c.Ids, c.ListId, c.Choices, c.PlanTitle, ct)),
        ProposeBatch = Query<ProposeBatch.Query, Result<InboxBatchProposalDto>>((q, ct) => ProposeBatchAsync(q.Ids, q.ListId, q.PlanTitle, ct)),
        CreateList = Command<CreateList.Command, Result<InboxListDto>>((c, ct) => CreateListAsync(c.Name, c.GroupId, ct)),
        RenameList = Command<RenameList.Command, Result>((c, ct) => RenameListAsync(c.ListId, c.Name, ct)),
        DeleteList = Command<DeleteList.Command, Result>((c, ct) => DeleteListAsync(c.ListId, ct)),
        MoveListToGroup = Command<MoveListToGroup.Command, Result>((c, ct) => MoveListToGroupAsync(c.ListId, c.GroupId, ct)),
        CreateGroup = Command<CreateGroup.Command, Result<InboxGroupDto>>((c, ct) => CreateGroupAsync(c.Name, ct)),
        RenameGroup = Command<RenameGroup.Command, Result>((c, ct) => RenameGroupAsync(c.GroupId, c.Name, ct)),
        UngroupLists = Command<UngroupLists.Command, Result>((c, ct) => UngroupAsync(c.GroupId, ct)),
        EnsureDefaultOrganizer = new NoAnswer<EnsureDefaultOrganizer.Command>((_, ct) => EnsureDefaultOrganizerAsync(ct)),
        RetryAttachment = Command<RetryAttachment.Command, Result>((c, ct) => RetryAttachmentAsync(c.Id, c.AttachmentId, ct)),
        ReadAttachment = Query<ReadAttachment.Query, Result<byte[]>>((q, ct) => ReadAttachmentAsync(q.Id, q.AttachmentId, ct)),
        OpenAttachment = Command<OpenAttachment.Command, Result>((c, ct) => OpenAttachmentAsync(c.Id, c.AttachmentId, ct)),
        Suggest = Query<Suggest.Query, Result<IReadOnlyList<InboxSuggestionDto>>>((q, ct) => SuggestAsync(q.Id, ct)),
        SuggestMany = Query<SuggestMany.Query, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>((q, ct) => SuggestManyAsync(q.Ids, ct)),
        DismissSuggestion = Command<DismissSuggestion.Command, Result>((c, ct) => DismissSuggestionAsync(c.Id, c.Key, ct)),
        Related = Query<Related.Query, Result<InboxRelationsDto>>((q, ct) => RelatedAsync(q.Id, ct)),
        LinkToTask = Command<LinkToTask.Command, Result>((c, ct) => LinkToTaskAsync(c.Id, c.TaskId, ct)),
        EditNote = Command<EditNote.Command, Result>((c, ct) => EditNoteAsync(c.Id, c.Title, c.BodyMd, ct)),
        BrainTarget = new FakeBrainTarget(this),
        EventTarget = new FakeEventTarget(this),
    };

    /// <summary>What the module's own batch query does: one suggestion read per distinct id, an
    /// item that is gone left out.</summary>
    private async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>> SuggestManyAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken)
    {
        var answers = new Dictionary<Guid, IReadOnlyList<InboxSuggestionDto>>();
        foreach (var id in ids.Distinct())
        {
            if (await SuggestAsync(id, cancellationToken) is Ok<IReadOnlyList<InboxSuggestionDto>>(var suggestions)) answers[id] = suggestions;
        }

        return Result.Success<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>(answers);
    }

    /// <summary>Run after every command the pane sends, inside its call — where a test stands in for
    /// the module announcing its own commit on the change notice.</summary>
    public Action? AfterCommand { get; set; }

    private Answer<TCommand, TResult> Command<TCommand, TResult>(Func<TCommand, CancellationToken, Task<TResult>> handle) =>
        new(async (command, cancellationToken) =>
        {
            var result = await handle(command, cancellationToken);
            AfterCommand?.Invoke();
            return result;
        });

    private static Read<TQuery, TResult> Query<TQuery, TResult>(Func<TQuery, CancellationToken, Task<TResult>> handle) => new(handle);

    private sealed class Answer<TCommand, TResult>(Func<TCommand, CancellationToken, Task<TResult>> handle) : ICommandHandler<TCommand, TResult>
    {
        public Task<TResult> Handle(TCommand command, CancellationToken cancellationToken = default) => handle(command, cancellationToken);
    }

    private sealed class NoAnswer<TCommand>(Func<TCommand, CancellationToken, Task> handle) : ICommandHandler<TCommand>
    {
        public Task Handle(TCommand command, CancellationToken cancellationToken = default) => handle(command, cancellationToken);
    }

    private sealed class Read<TQuery, TResult>(Func<TQuery, CancellationToken, Task<TResult>> handle) : IQueryHandler<TQuery, TResult>
    {
        public Task<TResult> Handle(TQuery query, CancellationToken cancellationToken = default) => handle(query, cancellationToken);
    }

    /// <summary>The Brain as the fake answers it: its reason, its inbox area and its folders, read
    /// live so a test may change them after the pane is composed. It writes nothing; To Brain is
    /// the fake's own <see cref="RouteToBrainAsync"/>.</summary>
    private sealed class FakeBrainTarget(FakeInboxItems inbox) : IInboxBrainTarget
    {
        public string? UnavailableReason => inbox.BrainUnavailableReason;

        public Task<Result<InboxBrainNoteWrittenDto>> WriteNoteAsync(InboxBrainNoteRequestDto request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The pane routes to the Brain through RouteToBrain, not the target.");

        public Task<IReadOnlyList<InboxBrainDestinationDto>> ListDestinationsAsync(CancellationToken cancellationToken = default) =>
            inbox.ListBrainDestinationsAsync(cancellationToken);

        public Task<InboxBrainUnfiledDto?> UnfiledNotesAsync(CancellationToken cancellationToken = default) =>
            inbox.BrainUnfiledNotesAsync(cancellationToken);
    }

    /// <summary>The Events area as the fake answers it: offered or not, read live.</summary>
    private sealed class FakeEventTarget(FakeInboxItems inbox) : IInboxEventTarget
    {
        public bool IsOffered => inbox.ToEventOffered;

        public Task<Result<Guid>> SpotEventAsync(InboxEventRequestDto request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The pane routes to an event through RouteToEvent, not the target.");
    }
}
