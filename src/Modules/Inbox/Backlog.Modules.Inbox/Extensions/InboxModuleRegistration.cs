using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Features.ArchiveItem;
using Backlog.Modules.Inbox.Features.AssignRepositories;
using Backlog.Modules.Inbox.Features.RenameRepository;
using Backlog.Modules.Inbox.Features.CaptureItem;
using Backlog.Modules.Inbox.Features.CreateGroup;
using Backlog.Modules.Inbox.Features.CreateList;
using Backlog.Modules.Inbox.Features.DeferItem;
using Backlog.Modules.Inbox.Features.DeleteItem;
using Backlog.Modules.Inbox.Features.DeleteList;
using Backlog.Modules.Inbox.Features.DismissSuggestion;
using Backlog.Modules.Inbox.Features.EditNote;
using Backlog.Modules.Inbox.Features.EnsureDefaultOrganizer;
using Backlog.Modules.Inbox.Features.GetInbox;
using Backlog.Modules.Inbox.Features.LinkToTask;
using Backlog.Modules.Inbox.Features.MoveListToGroup;
using Backlog.Modules.Inbox.Features.MoveToList;
using Backlog.Modules.Inbox.Features.OpenAttachment;
using Backlog.Modules.Inbox.Features.ProposeBatch;
using Backlog.Modules.Inbox.Features.ReadAttachment;
using Backlog.Modules.Inbox.Features.ReceiveCapture;
using Backlog.Modules.Inbox.Features.ReceiveNote;
using Backlog.Modules.Inbox.Features.ListPendingNotes;
using Backlog.Modules.Inbox.Features.Related;
using Backlog.Modules.Inbox.Features.RenameGroup;
using Backlog.Modules.Inbox.Features.RenameList;
using Backlog.Modules.Inbox.Features.RetryAttachment;
using Backlog.Modules.Inbox.Features.ResurfaceDueItems;
using Backlog.Modules.Inbox.Features.ResurfaceItem;
using Backlog.Modules.Inbox.Features.RestoreItem;
using Backlog.Modules.Inbox.Features.ReturnToInbox;
using Backlog.Modules.Inbox.Features.RouteBatchToBacklog;
using Backlog.Modules.Inbox.Features.RouteToBacklog;
using Backlog.Modules.Inbox.Features.RouteToBrain;
using Backlog.Modules.Inbox.Features.RouteToEvent;
using Backlog.Modules.Inbox.Features.SetTags;
using Backlog.Modules.Inbox.Features.TranscribeRecordings;
using Backlog.Modules.Inbox.Features.Suggest;
using Backlog.Modules.Inbox.Features.UngroupLists;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Inbox.Extensions;

/// <summary>
/// The module's composition root: a host calls this once and gets every Inbox use case. The repository ports
/// (<see cref="IInboxItemRepository"/>, <see cref="IInboxOrganizerRepository"/>) and the outward
/// <see cref="IInboxBacklogTarget"/> are not registered here: their adapters are the host's to compose.
/// </summary>
public static class InboxModuleRegistration
{
    public static IServiceCollection AddInboxModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The handlers stamp with an injected clock so a test can place a
        // decision in time. TryAdd, so a host that already chose one keeps it.
        services.TryAddSingleton(TimeProvider.System);

        // One for the process, so a capture the MCP server makes reaches every
        // window's open Inbox (see IInboxChangeSignal).
        services.TryAddSingleton<IInboxChangeSignal, InboxChangeSignal>();

        // A write from outside the pane — a tool, the Brain's journal, an event's Talk note —
        // goes through this, which raises the signal above once it lands.
        services.AddScoped<IInboxOutsideWrites, InboxOutsideWrites>();

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<IQueryHandler<GetInboxQuery, InboxSnapshotDto>, GetInboxQueryHandler>();
            handlers.AddScoped<ICommandHandler<CaptureItemCommand, Result<InboxItemDto>>, CaptureItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<SetTagsCommand, Result>, SetTagsCommandHandler>();
            handlers.AddScoped<ICommandHandler<AssignRepositoriesCommand, Result>, AssignRepositoriesCommandHandler>();
            handlers.AddScoped<ICommandHandler<RenameRepositoryCommand, Result<int>>, RenameRepositoryCommandHandler>();
            handlers.AddScoped<ICommandHandler<MoveToListCommand, Result>, MoveToListCommandHandler>();
            handlers.AddScoped<ICommandHandler<ArchiveItemCommand, Result>, ArchiveItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<DeleteItemCommand, Result>, DeleteItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<DeferItemCommand, Result>, DeferItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<ResurfaceItemCommand, Result>, ResurfaceItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<RestoreItemCommand, Result>, RestoreItemCommandHandler>();
            handlers.AddScoped<ICommandHandler<ReturnToInboxCommand, Result>, ReturnToInboxCommandHandler>();
            handlers.AddScoped<ICommandHandler<ResurfaceDueItemsCommand, Result<int>>, ResurfaceDueItemsCommandHandler>();
            handlers.AddScoped<ICommandHandler<RouteToBacklogCommand, Result<InboxRoutedDto>>, RouteToBacklogCommandHandler>();

            // To Brain. Its target is an optional constructor parameter: a host
            // without a Brain answers inbox.brain.unavailable.
            handlers.AddScoped<ICommandHandler<RouteToBrainCommand, Result<InboxBrainRoutedDto>>, RouteToBrainCommandHandler>();

            // To Event, the same way: a host without Events, or with the Events area
            // off, answers inbox.events.unavailable.
            handlers.AddScoped<ICommandHandler<RouteToEventCommand, Result<InboxEventRoutedDto>>, RouteToEventCommandHandler>();
            handlers.AddScoped<ICommandHandler<RouteBatchToBacklogCommand, Result<InboxBatchRoutedDto>>, RouteBatchToBacklogCommandHandler>();

            // The batch's "Before you route" proposal. The task references it reads
            // are an optional constructor parameter, like the tag source below: a
            // host without them is proposed what the batch's own items state.
            handlers.AddScoped<IQueryHandler<ProposeBatchQuery, Result<InboxBatchProposalDto>>, ProposeBatchQueryHandler>();
            handlers.AddScoped<ICommandHandler<CreateListCommand, Result<InboxListDto>>, CreateListCommandHandler>();
            handlers.AddScoped<ICommandHandler<RenameListCommand, Result>, RenameListCommandHandler>();
            handlers.AddScoped<ICommandHandler<DeleteListCommand, Result>, DeleteListCommandHandler>();
            handlers.AddScoped<ICommandHandler<MoveListToGroupCommand, Result>, MoveListToGroupCommandHandler>();
            handlers.AddScoped<ICommandHandler<CreateGroupCommand, Result<InboxGroupDto>>, CreateGroupCommandHandler>();
            handlers.AddScoped<ICommandHandler<RenameGroupCommand, Result>, RenameGroupCommandHandler>();
            handlers.AddScoped<ICommandHandler<UngroupListsCommand, Result>, UngroupListsCommandHandler>();
            handlers.AddScoped<ICommandHandler<EnsureDefaultOrganizerCommand>, EnsureDefaultOrganizerCommandHandler>();

            // The file acts on the pane. The two attachment ports they take are
            // optional constructor parameters the host may leave out — see
            // IInboxAttachmentSource — so a head without them still builds, and the
            // handlers answer inbox.attachment.unavailable.
            handlers.AddScoped<ICommandHandler<RetryAttachmentCommand, Result>, RetryAttachmentCommandHandler>();
            handlers.AddScoped<IQueryHandler<ReadAttachmentQuery, Result<byte[]>>, ReadAttachmentQueryHandler>();
            handlers.AddScoped<ICommandHandler<OpenAttachmentCommand, Result>, OpenAttachmentCommandHandler>();

            // Classification's suggestions. The tag source and the routing rules
            // the query reads are optional constructor parameters: a host without them is offered what the item's own text
            // supports.
            handlers.AddScoped<IQueryHandler<SuggestQuery, Result<IReadOnlyList<InboxSuggestionDto>>>, SuggestQueryHandler>();
            handlers.AddScoped<IQueryHandler<SuggestManyQuery, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>, SuggestQueryHandler>();
            handlers.AddScoped<ICommandHandler<DismissSuggestionCommand, Result>, DismissSuggestionCommandHandler>();

            // What an item already has to do with the rest of the backlog, and the
            // act that follows from it. The task references both read are an
            // optional constructor parameter, like the proposal's: a host without
            // them relates items to items and takes a linked task's id as given.
            handlers.AddScoped<IQueryHandler<RelatedQuery, Result<InboxRelationsDto>>, RelatedQueryHandler>();
            handlers.AddScoped<ICommandHandler<LinkToTaskCommand, Result>, LinkToTaskCommandHandler>();
            handlers.AddScoped<ICommandHandler<EditNoteCommand, Result>, EditNoteCommandHandler>();

            // The intake's slice, and the two sync-facing ports registered after this
            // block (IInboxIntake, IInboxCaptureOutbox), are transient where everything
            // above is scoped. The task sync loop is a
            // singleton that resolves its session from the root provider, outside
            // any scope, and a scoped registration there is an InvalidOperationException
            // the loop reads as "this host does not replicate" — captures would stop
            // arriving with nothing on screen to say so. Transient is safe because all
            // three capture only the item repository and the clock, which a host
            // registers as singletons the way it does Work's repository — and the
            // two optional attachment ports the intake fetches files through, which a
            // host registers as singletons or transients for the same reason.
            handlers.AddTransient<ICommandHandler<ReceiveCaptureCommand, Result<InboxIntakeOutcome>>, ReceiveCaptureCommandHandler>();

            // A note's two-way sync (.devbook/arc42/06-runtime-view.md#mobile-note-sync),
            // transient for the reason the intake is: the sync loop resolves it from
            // the root provider.
            handlers.AddTransient<ICommandHandler<ReceiveNoteCommand, Result<InboxIntakeOutcome>>, ReceiveNoteCommandHandler>();
            handlers.AddTransient<IQueryHandler<ListPendingNotesQuery, Result<IReadOnlyList<InboxNoteDto>>>, ListPendingNotesQueryHandler>();
            handlers.AddTransient<ICommandHandler<MarkNotesPushedCommand, Result>, MarkNotesPushedCommandHandler>();

            // The write-back of a note's meeting recordings (local ADR 0095 §8), kept as a seam
            // with nothing calling it: no transcriber is bound and a download queues nothing
            // (local ADR 0095 §6). The transcriber and its record store are optional ports, so
            // the handler leaves every recording on its note without them.
            handlers.AddTransient<ICommandHandler<TranscribeRecordingsCommand, Result<int>>, TranscribeRecordingsCommandHandler>();
        });

        services.AddScoped<IInboxItems, InboxItems>();

        services.AddTransient<IInboxIntake, InboxIntake>();
        services.AddTransient<IInboxCaptureOutbox, InboxCaptureOutbox>();

        services.AddTransient<IInboxNoteReplication, InboxNoteReplication>();

        // Every journal note handed to the Brain once more on start (local ADR 0092 §15),
        // so lines held back while no Brain was set or an append failed do not wait for
        // the phone's next line. The host starts it.
        services.TryAddSingleton<InboxJournalCatchUp>();

        return services;
    }
}
