using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Mcp;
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

        // The notice an open Inbox re-reads on, and what an InboxItemChanged sets off inside the
        // command's unit of work (local ADR 0086 §6): that notice, after the commit. One for the
        // process, so a capture the MCP server makes reaches every window's open Inbox. The handler
        // is transient, for the reason the intake below is: the sync loop sends ReceiveCapture,
        // ReceiveNote and MarkNotesPushed from the root provider, and their items raise the event.
        services.TryAddSingleton<InboxChangeNotice>();
        services.TryAddSingleton<IInboxChangeNotice>(sp => sp.GetRequiredService<InboxChangeNotice>());
        services.AddEventHandlers(handlers =>
            handlers.AddTransient<IDomainEventHandler<InboxItemChanged>, AnnounceInboxChange>());

        // The read side the queries project through (local ADR 0085 §6). Transient, for the
        // reason the intake below is: the sync loop resolves ListPendingNotes from the root provider.
        services.TryAddTransient<IInboxReads, InboxReads>();

        // The metadata of the [ValidatableType] commands Inbox.Contracts publishes, which the pipeline's
        // validation step reads (local ADR 0085 §12).
        services.AddInboxContractsValidation();

        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<IQueryHandler<GetInbox.Query, InboxSnapshotDto>, GetInboxHandler>();
            handlers.AddScoped<ICommandHandler<CaptureItem.Command, Result<InboxItemDto>>, CaptureItemHandler>();
            handlers.AddScoped<ICommandHandler<SetTags.Command, Result>, SetTagsHandler>();
            handlers.AddScoped<ICommandHandler<AssignRepositories.Command, Result>, AssignRepositoriesHandler>();
            handlers.AddScoped<ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>, RenameRepositoryHandler>();
            handlers.AddScoped<ICommandHandler<MoveToList.Command, Result>, MoveToListHandler>();
            handlers.AddScoped<ICommandHandler<ArchiveItem.Command, Result>, ArchiveItemHandler>();
            handlers.AddScoped<ICommandHandler<DeleteItem.Command, Result>, DeleteItemHandler>();
            handlers.AddScoped<ICommandHandler<DeferItem.Command, Result>, DeferItemHandler>();
            handlers.AddScoped<ICommandHandler<ResurfaceItem.Command, Result>, ResurfaceItemHandler>();
            handlers.AddScoped<ICommandHandler<RestoreItem.Command, Result>, RestoreItemHandler>();
            handlers.AddScoped<ICommandHandler<ReturnToInbox.Command, Result>, ReturnToInboxHandler>();
            handlers.AddScoped<ICommandHandler<ResurfaceDueItems.Command, Result<ResurfaceDueItems.Response>>, ResurfaceDueItemsHandler>();
            handlers.AddScoped<ICommandHandler<RouteToBacklog.Command, Result<InboxRoutedDto>>, RouteToBacklogHandler>();

            // To Brain. Its target is an optional constructor parameter: a host
            // without a Brain answers inbox.brain.unavailable.
            handlers.AddScoped<ICommandHandler<RouteToBrain.Command, Result<RouteToBrain.Response>>, RouteToBrainHandler>();

            // To Event, the same way: a host without Events, or with the Events area
            // off, answers inbox.events.unavailable.
            handlers.AddScoped<ICommandHandler<RouteToEvent.Command, Result<RouteToEvent.Response>>, RouteToEventHandler>();
            handlers.AddScoped<ICommandHandler<RouteBatchToBacklog.Command, Result<RouteBatchToBacklog.Response>>, RouteBatchToBacklogHandler>();

            // The batch's "Before you route" proposal. The task references it reads
            // are an optional constructor parameter, like the tag source below: a
            // host without them is proposed what the batch's own items state.
            handlers.AddScoped<IQueryHandler<ProposeBatch.Query, Result<InboxBatchProposalDto>>, ProposeBatchHandler>();
            handlers.AddScoped<ICommandHandler<CreateList.Command, Result<InboxListDto>>, CreateListHandler>();
            handlers.AddScoped<ICommandHandler<RenameList.Command, Result>, RenameListHandler>();
            handlers.AddScoped<ICommandHandler<DeleteList.Command, Result>, DeleteListHandler>();
            handlers.AddScoped<ICommandHandler<MoveListToGroup.Command, Result>, MoveListToGroupHandler>();
            handlers.AddScoped<ICommandHandler<CreateGroup.Command, Result<InboxGroupDto>>, CreateGroupHandler>();
            handlers.AddScoped<ICommandHandler<RenameGroup.Command, Result>, RenameGroupHandler>();
            handlers.AddScoped<ICommandHandler<UngroupLists.Command, Result>, UngroupListsHandler>();
            handlers.AddScoped<ICommandHandler<EnsureDefaultOrganizer.Command>, EnsureDefaultOrganizerHandler>();

            // The file acts on the pane. The two attachment ports they take are
            // optional constructor parameters the host may leave out — see
            // IInboxAttachmentSource — so a head without them still builds, and the
            // handlers answer inbox.attachment.unavailable.
            handlers.AddScoped<ICommandHandler<RetryAttachment.Command, Result>, RetryAttachmentHandler>();
            handlers.AddScoped<IQueryHandler<ReadAttachment.Query, Result<byte[]>>, ReadAttachmentHandler>();
            handlers.AddScoped<ICommandHandler<OpenAttachment.Command, Result>, OpenAttachmentHandler>();

            // Classification's suggestions. The tag source and the routing rules
            // the query reads are optional constructor parameters: a host without them is offered what the item's own text
            // supports.
            handlers.AddScoped<IQueryHandler<Suggest.Query, Result<IReadOnlyList<InboxSuggestionDto>>>, SuggestHandler>();
            handlers.AddScoped<IQueryHandler<SuggestMany.Query, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>, SuggestManyHandler>();
            handlers.AddScoped<ICommandHandler<DismissSuggestion.Command, Result>, DismissSuggestionHandler>();

            // What an item already has to do with the rest of the backlog, and the
            // act that follows from it. The task references both read are an
            // optional constructor parameter, like the proposal's: a host without
            // them relates items to items and takes a linked task's id as given.
            handlers.AddScoped<IQueryHandler<Related.Query, Result<InboxRelationsDto>>, RelatedHandler>();
            handlers.AddScoped<ICommandHandler<LinkToTask.Command, Result>, LinkToTaskHandler>();
            handlers.AddScoped<ICommandHandler<EditNote.Command, Result>, EditNoteHandler>();

            // The agent's four tools over the Inbox (local ADR 0100): two reads, and the archive
            // and the capture, each through the pane's own handler.
            handlers.AddScoped<IQueryHandler<ListInboxItems.Query, InboxItemsPayload>, ListInboxItems.Handler>();
            handlers.AddScoped<IQueryHandler<ReadInboxItem.Query, InboxItemPayload>, ReadInboxItem.Handler>();
            handlers.AddScoped<ICommandHandler<ArchiveInboxItem.Command, InboxItemSummaryPayload>, ArchiveInboxItem.Handler>();
            handlers.AddScoped<ICommandHandler<CaptureToInbox.Command, InboxItemSummaryPayload>, CaptureToInbox.Handler>();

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
            handlers.AddTransient<ICommandHandler<ReceiveCapture.Command, Result<InboxIntakeOutcome>>, ReceiveCapture.Handler>();

            // A note's two-way sync (.devbook/architecture/06-runtime-view.md#mobile-note-sync),
            // transient for the reason the intake is: the sync loop resolves it from
            // the root provider.
            handlers.AddTransient<ICommandHandler<ReceiveNote.Command, Result<InboxIntakeOutcome>>, ReceiveNote.Handler>();
            handlers.AddTransient<IQueryHandler<ListPendingNotes.Query, Result<IReadOnlyList<InboxNoteDto>>>, ListPendingNotes.Handler>();
            handlers.AddTransient<ICommandHandler<MarkNotesPushed.Command, Result>, MarkNotesPushed.Handler>();

            // The write-back of a note's meeting recordings (local ADR 0095 §8), kept as a seam
            // with nothing calling it: no transcriber is bound and a download queues nothing
            // (local ADR 0095 §6). The transcriber and its record store are optional ports, so
            // the handler leaves every recording on its note without them.
            handlers.AddTransient<ICommandHandler<TranscribeRecordings.Command, Result<TranscribeRecordings.Response>>, TranscribeRecordings.Handler>();
        });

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
