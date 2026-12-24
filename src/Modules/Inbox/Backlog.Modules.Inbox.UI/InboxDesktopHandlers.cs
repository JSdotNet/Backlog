using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// The Inbox handlers the pane sends its commands and queries to, taken together so a window's
/// state holds one reference for them, with the two cross-context ports the pane asks whether a
/// route is offered.
/// <para>
/// A parameter object, not a façade (local ADR 0085 §6): it maps nothing and answers nothing of
/// its own. Each member is the handler the host registered for that use case, pipeline and all,
/// and the state builds the command and reads the use case's own answer.
/// </para>
/// </summary>
public sealed class InboxDesktopHandlers
{
    /// <summary>The snapshot: every item, list and group.</summary>
    public required IQueryHandler<GetInbox.Query, InboxSnapshotDto> GetInbox { get; init; }

    /// <summary>Captures by hand.</summary>
    public required ICommandHandler<CaptureItem.Command, Result<InboxItemDto>> CaptureItem { get; init; }

    /// <summary>Replaces an item's tags.</summary>
    public required ICommandHandler<SetTags.Command, Result> SetTags { get; init; }

    /// <summary>Replaces an item's repositories.</summary>
    public required ICommandHandler<AssignRepositories.Command, Result> AssignRepositories { get; init; }

    /// <summary>Re-points the items of a renamed repository.</summary>
    public required ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>> RenameRepository { get; init; }

    /// <summary>Files an item in a list, or takes it out of one.</summary>
    public required ICommandHandler<MoveToList.Command, Result> MoveToList { get; init; }

    /// <summary>Archives an item, as a duplicate or not.</summary>
    public required ICommandHandler<ArchiveItem.Command, Result> ArchiveItem { get; init; }

    /// <summary>Deletes an item.</summary>
    public required ICommandHandler<DeleteItem.Command, Result> DeleteItem { get; init; }

    /// <summary>Puts an item aside, until a day or not.</summary>
    public required ICommandHandler<DeferItem.Command, Result> DeferItem { get; init; }

    /// <summary>Brings a deferred item back.</summary>
    public required ICommandHandler<ResurfaceItem.Command, Result> ResurfaceItem { get; init; }

    /// <summary>Restores an archived item.</summary>
    public required ICommandHandler<RestoreItem.Command, Result> RestoreItem { get; init; }

    /// <summary>Takes a route back.</summary>
    public required ICommandHandler<ReturnToInbox.Command, Result> ReturnToInbox { get; init; }

    /// <summary>Brings back every deferred item whose day came.</summary>
    public required ICommandHandler<ResurfaceDueItems.Command, Result<ResurfaceDueItems.Response>> ResurfaceDueItems { get; init; }

    /// <summary>Routes an item to the backlog.</summary>
    public required ICommandHandler<RouteToBacklog.Command, Result<InboxRoutedDto>> RouteToBacklog { get; init; }

    /// <summary>Routes an item to the Brain.</summary>
    public required ICommandHandler<RouteToBrain.Command, Result<RouteToBrain.Response>> RouteToBrain { get; init; }

    /// <summary>Routes an item to an event.</summary>
    public required ICommandHandler<RouteToEvent.Command, Result<RouteToEvent.Response>> RouteToEvent { get; init; }

    /// <summary>Routes a batch to the backlog as one plan.</summary>
    public required ICommandHandler<RouteBatchToBacklog.Command, Result<RouteBatchToBacklog.Response>> RouteBatchToBacklog { get; init; }

    /// <summary>The batch's "Before you route" proposal.</summary>
    public required IQueryHandler<ProposeBatch.Query, Result<InboxBatchProposalDto>> ProposeBatch { get; init; }

    /// <summary>Creates a list.</summary>
    public required ICommandHandler<CreateList.Command, Result<InboxListDto>> CreateList { get; init; }

    /// <summary>Renames a list.</summary>
    public required ICommandHandler<RenameList.Command, Result> RenameList { get; init; }

    /// <summary>Deletes a list.</summary>
    public required ICommandHandler<DeleteList.Command, Result> DeleteList { get; init; }

    /// <summary>Moves a list into a group, or out of one.</summary>
    public required ICommandHandler<MoveListToGroup.Command, Result> MoveListToGroup { get; init; }

    /// <summary>Creates a group.</summary>
    public required ICommandHandler<CreateGroup.Command, Result<InboxGroupDto>> CreateGroup { get; init; }

    /// <summary>Renames a group.</summary>
    public required ICommandHandler<RenameGroup.Command, Result> RenameGroup { get; init; }

    /// <summary>Dissolves a group, keeping its lists.</summary>
    public required ICommandHandler<UngroupLists.Command, Result> UngroupLists { get; init; }

    /// <summary>Makes the first lists on a first run.</summary>
    public required ICommandHandler<EnsureDefaultOrganizer.Command> EnsureDefaultOrganizer { get; init; }

    /// <summary>Fetches a file again.</summary>
    public required ICommandHandler<RetryAttachment.Command, Result> RetryAttachment { get; init; }

    /// <summary>A downloaded file's bytes.</summary>
    public required IQueryHandler<ReadAttachment.Query, Result<byte[]>> ReadAttachment { get; init; }

    /// <summary>Opens a downloaded file.</summary>
    public required ICommandHandler<OpenAttachment.Command, Result> OpenAttachment { get; init; }

    /// <summary>One item's suggestions.</summary>
    public required IQueryHandler<Suggest.Query, Result<IReadOnlyList<InboxSuggestionDto>>> Suggest { get; init; }

    /// <summary>Several items' suggestions.</summary>
    public required IQueryHandler<SuggestMany.Query, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>> SuggestMany { get; init; }

    /// <summary>Turns a suggestion down.</summary>
    public required ICommandHandler<DismissSuggestion.Command, Result> DismissSuggestion { get; init; }

    /// <summary>What an item has to do with the rest of the backlog.</summary>
    public required IQueryHandler<Related.Query, Result<InboxRelationsDto>> Related { get; init; }

    /// <summary>Links an item to a task it already is.</summary>
    public required ICommandHandler<LinkToTask.Command, Result> LinkToTask { get; init; }

    /// <summary>Edits a note's title and body.</summary>
    public required ICommandHandler<EditNote.Command, Result> EditNote { get; init; }

    /// <summary>The Brain a To Brain route writes into, or null in a host that composes none: the
    /// route is then refused, and the pane says why.</summary>
    public IInboxBrainTarget? BrainTarget { get; init; }

    /// <summary>The events a To Event route makes one in, or null in a host that composes none.</summary>
    public IInboxEventTarget? EventTarget { get; init; }

    /// <summary>The handlers <paramref name="services"/> composes for the Inbox.</summary>
    public static InboxDesktopHandlers From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return new InboxDesktopHandlers
        {
            GetInbox = services.GetRequiredService<IQueryHandler<GetInbox.Query, InboxSnapshotDto>>(),
            CaptureItem = services.GetRequiredService<ICommandHandler<CaptureItem.Command, Result<InboxItemDto>>>(),
            SetTags = services.GetRequiredService<ICommandHandler<SetTags.Command, Result>>(),
            AssignRepositories = services.GetRequiredService<ICommandHandler<AssignRepositories.Command, Result>>(),
            RenameRepository = services.GetRequiredService<ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>>(),
            MoveToList = services.GetRequiredService<ICommandHandler<MoveToList.Command, Result>>(),
            ArchiveItem = services.GetRequiredService<ICommandHandler<ArchiveItem.Command, Result>>(),
            DeleteItem = services.GetRequiredService<ICommandHandler<DeleteItem.Command, Result>>(),
            DeferItem = services.GetRequiredService<ICommandHandler<DeferItem.Command, Result>>(),
            ResurfaceItem = services.GetRequiredService<ICommandHandler<ResurfaceItem.Command, Result>>(),
            RestoreItem = services.GetRequiredService<ICommandHandler<RestoreItem.Command, Result>>(),
            ReturnToInbox = services.GetRequiredService<ICommandHandler<ReturnToInbox.Command, Result>>(),
            ResurfaceDueItems = services.GetRequiredService<ICommandHandler<ResurfaceDueItems.Command, Result<ResurfaceDueItems.Response>>>(),
            RouteToBacklog = services.GetRequiredService<ICommandHandler<RouteToBacklog.Command, Result<InboxRoutedDto>>>(),
            RouteToBrain = services.GetRequiredService<ICommandHandler<RouteToBrain.Command, Result<RouteToBrain.Response>>>(),
            RouteToEvent = services.GetRequiredService<ICommandHandler<RouteToEvent.Command, Result<RouteToEvent.Response>>>(),
            RouteBatchToBacklog = services.GetRequiredService<ICommandHandler<RouteBatchToBacklog.Command, Result<RouteBatchToBacklog.Response>>>(),
            ProposeBatch = services.GetRequiredService<IQueryHandler<ProposeBatch.Query, Result<InboxBatchProposalDto>>>(),
            CreateList = services.GetRequiredService<ICommandHandler<CreateList.Command, Result<InboxListDto>>>(),
            RenameList = services.GetRequiredService<ICommandHandler<RenameList.Command, Result>>(),
            DeleteList = services.GetRequiredService<ICommandHandler<DeleteList.Command, Result>>(),
            MoveListToGroup = services.GetRequiredService<ICommandHandler<MoveListToGroup.Command, Result>>(),
            CreateGroup = services.GetRequiredService<ICommandHandler<CreateGroup.Command, Result<InboxGroupDto>>>(),
            RenameGroup = services.GetRequiredService<ICommandHandler<RenameGroup.Command, Result>>(),
            UngroupLists = services.GetRequiredService<ICommandHandler<UngroupLists.Command, Result>>(),
            EnsureDefaultOrganizer = services.GetRequiredService<ICommandHandler<EnsureDefaultOrganizer.Command>>(),
            RetryAttachment = services.GetRequiredService<ICommandHandler<RetryAttachment.Command, Result>>(),
            ReadAttachment = services.GetRequiredService<IQueryHandler<ReadAttachment.Query, Result<byte[]>>>(),
            OpenAttachment = services.GetRequiredService<ICommandHandler<OpenAttachment.Command, Result>>(),
            Suggest = services.GetRequiredService<IQueryHandler<Suggest.Query, Result<IReadOnlyList<InboxSuggestionDto>>>>(),
            SuggestMany = services.GetRequiredService<IQueryHandler<SuggestMany.Query, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>>(),
            DismissSuggestion = services.GetRequiredService<ICommandHandler<DismissSuggestion.Command, Result>>(),
            Related = services.GetRequiredService<IQueryHandler<Related.Query, Result<InboxRelationsDto>>>(),
            LinkToTask = services.GetRequiredService<ICommandHandler<LinkToTask.Command, Result>>(),
            EditNote = services.GetRequiredService<ICommandHandler<EditNote.Command, Result>>(),
            BrainTarget = services.GetService<IInboxBrainTarget>(),
            EventTarget = services.GetService<IInboxEventTarget>(),
        };
    }
}
