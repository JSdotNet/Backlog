using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.Features.ArchiveItem;
using Backlog.Modules.Inbox.Features.AssignRepositories;
using Backlog.Modules.Inbox.Features.RenameRepository;
using Backlog.Modules.Inbox.Features.CaptureItem;
using Backlog.Modules.Inbox.Features.CreateGroup;
using Backlog.Modules.Inbox.Features.CreateList;
using Backlog.Modules.Inbox.Features.CreatePlan;
using Backlog.Modules.Inbox.Features.DeferItem;
using Backlog.Modules.Inbox.Features.DeleteItem;
using Backlog.Modules.Inbox.Features.DeleteList;
using Backlog.Modules.Inbox.Features.DismissSuggestion;
using Backlog.Modules.Inbox.Features.EditNote;
using Backlog.Modules.Inbox.Features.EnsureDefaultOrganizer;
using Backlog.Modules.Inbox.Features.GetInbox;
using Backlog.Modules.Inbox.Features.LinkToTask;
using Backlog.Modules.Inbox.Features.MergeIntoTask;
using Backlog.Modules.Inbox.Features.MoveListToGroup;
using Backlog.Modules.Inbox.Features.MoveToList;
using Backlog.Modules.Inbox.Features.OpenAttachment;
using Backlog.Modules.Inbox.Features.AdviseTriage;
using Backlog.Modules.Inbox.Features.InferBatchOrder;
using Backlog.Modules.Inbox.Features.ProposeTriagePass;
using Backlog.Modules.Inbox.Features.ProposeBatch;
using Backlog.Modules.Inbox.Features.ReadAttachment;
using Backlog.Modules.Inbox.Features.ReceiveCapture;
using Backlog.Modules.Inbox.Features.ReceiveNote;
using Backlog.Modules.Inbox.Features.ListPendingNotes;
using Backlog.Modules.Inbox.Features.Related;
using Backlog.Modules.Inbox.Features.RenameGroup;
using Backlog.Modules.Inbox.Features.RenameList;
using Backlog.Modules.Inbox.Features.RetryAttachment;
using Backlog.Modules.Inbox.Features.RetryTranscription;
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
using Backlog.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Inbox.Extensions;

/// <summary>
/// The module's composition root. A host calls this once and gets every use
/// case the Inbox context offers; it never registers a handler itself, and
/// never sees the aggregate.
/// <para>
/// Five things are deliberately not registered here. The two repository ports
/// (<see cref="IInboxItemRepository"/>, <see cref="IInboxOrganizerRepository"/>)
/// are internal ports whose adapter is the host's decision, as Work's is. The
/// three outward ports (<see cref="IInboxBacklogTarget"/>,
/// <see cref="IInboxPlanDrafter"/>, <see cref="IInboxTriageAdvisor"/>) are
/// answered by adapters that see other contexts, which only a host may compose
/// — and the drafter and the advisor may be left out altogether, in which case
/// the handlers answer <c>inbox.plan.not_configured</c> or
/// <c>inbox.triage.not_configured</c>.
/// </para>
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

        services.AddScoped<IQueryHandler<GetInboxQuery, InboxSnapshotDto>, GetInboxQueryHandler>();
        services.AddScoped<ICommandHandler<CaptureItemCommand, Result<InboxItemDto>>, CaptureItemCommandHandler>();
        services.AddScoped<ICommandHandler<SetTagsCommand, Result>, SetTagsCommandHandler>();
        services.AddScoped<ICommandHandler<AssignRepositoriesCommand, Result>, AssignRepositoriesCommandHandler>();
        services.AddScoped<ICommandHandler<RenameRepositoryCommand, Result<int>>, RenameRepositoryCommandHandler>();
        services.AddScoped<ICommandHandler<MoveToListCommand, Result>, MoveToListCommandHandler>();
        services.AddScoped<ICommandHandler<ArchiveItemCommand, Result>, ArchiveItemCommandHandler>();
        services.AddScoped<ICommandHandler<DeleteItemCommand, Result>, DeleteItemCommandHandler>();
        services.AddScoped<ICommandHandler<DeferItemCommand, Result>, DeferItemCommandHandler>();
        services.AddScoped<ICommandHandler<ResurfaceItemCommand, Result>, ResurfaceItemCommandHandler>();
        services.AddScoped<ICommandHandler<RestoreItemCommand, Result>, RestoreItemCommandHandler>();
        services.AddScoped<ICommandHandler<ReturnToInboxCommand, Result>, ReturnToInboxCommandHandler>();
        services.AddScoped<ICommandHandler<ResurfaceDueItemsCommand, Result<int>>, ResurfaceDueItemsCommandHandler>();
        services.AddScoped<ICommandHandler<RouteToBacklogCommand, Result<InboxRoutedDto>>, RouteToBacklogCommandHandler>();

        // To Brain. Its target is an optional constructor parameter, like the
        // drafter: a host without a Brain answers inbox.brain.unavailable.
        services.AddScoped<ICommandHandler<RouteToBrainCommand, Result<InboxBrainRoutedDto>>, RouteToBrainCommandHandler>();

        // To Event, the same way: a host without Events, or with the Events area
        // off, answers inbox.events.unavailable.
        services.AddScoped<ICommandHandler<RouteToEventCommand, Result<InboxEventRoutedDto>>, RouteToEventCommandHandler>();
        services.AddScoped<ICommandHandler<CreatePlanCommand, Result<InboxRoutedDto>>, CreatePlanCommandHandler>();
        services.AddScoped<ICommandHandler<RouteBatchToBacklogCommand, Result<InboxBatchRoutedDto>>, RouteBatchToBacklogCommandHandler>();

        // The batch's "Before you route" proposal. The task references it reads
        // are an optional constructor parameter, like the tag source below: a
        // host without them is proposed what the batch's own items state.
        services.AddScoped<IQueryHandler<ProposeBatchQuery, Result<InboxBatchProposalDto>>, ProposeBatchQueryHandler>();

        // Its opt-in third tier: the plan drafter's order for the batch. The
        // drafter is optional here as it is for Create plan.
        services.AddScoped<IQueryHandler<InferBatchOrderQuery, Result<IReadOnlyList<ProposedDependency>>>, InferBatchOrderQueryHandler>();
        // The AI triage of local ADR 0023: the cards over one item, and the
        // pass over a slice. The advisor is optional, as the drafter is, and so
        // are the task references the context reads: a host without an advisor
        // answers inbox.triage.not_configured and the pane shows no AI surface.
        services.AddScoped<IQueryHandler<AdviseTriageQuery, Result<InboxTriageAdviceDto>>, AdviseTriageQueryHandler>();
        services.AddScoped<IQueryHandler<ProposeTriagePassQuery, Result<InboxTriagePassDto>>, ProposeTriagePassQueryHandler>();
        services.AddScoped<ICommandHandler<CreateListCommand, Result<InboxListDto>>, CreateListCommandHandler>();
        services.AddScoped<ICommandHandler<RenameListCommand, Result>, RenameListCommandHandler>();
        services.AddScoped<ICommandHandler<DeleteListCommand, Result>, DeleteListCommandHandler>();
        services.AddScoped<ICommandHandler<MoveListToGroupCommand, Result>, MoveListToGroupCommandHandler>();
        services.AddScoped<ICommandHandler<CreateGroupCommand, Result<InboxGroupDto>>, CreateGroupCommandHandler>();
        services.AddScoped<ICommandHandler<RenameGroupCommand, Result>, RenameGroupCommandHandler>();
        services.AddScoped<ICommandHandler<UngroupListsCommand, Result>, UngroupListsCommandHandler>();
        services.AddScoped<ICommandHandler<EnsureDefaultOrganizerCommand>, EnsureDefaultOrganizerCommandHandler>();

        // The file acts on the pane. The two attachment ports they take are
        // optional constructor parameters the host may leave out — see
        // IInboxAttachmentSource — so a head without them still builds, and the
        // handlers answer inbox.attachment.unavailable.
        services.AddScoped<ICommandHandler<RetryAttachmentCommand, Result>, RetryAttachmentCommandHandler>();
        services.AddScoped<IQueryHandler<ReadAttachmentQuery, Result<byte[]>>, ReadAttachmentQueryHandler>();
        services.AddScoped<ICommandHandler<OpenAttachmentCommand, Result>, OpenAttachmentCommandHandler>();

        // Classification's suggestions. The tag source and the routing rules
        // the query reads are optional constructor parameters, like the plan
        // drafter: a host without them is offered what the item's own text
        // supports.
        services.AddScoped<IQueryHandler<SuggestQuery, Result<IReadOnlyList<InboxSuggestionDto>>>, SuggestQueryHandler>();
        services.AddScoped<IQueryHandler<SuggestManyQuery, Result<IReadOnlyDictionary<Guid, IReadOnlyList<InboxSuggestionDto>>>>, SuggestQueryHandler>();
        services.AddScoped<ICommandHandler<DismissSuggestionCommand, Result>, DismissSuggestionCommandHandler>();

        // What an item already has to do with the rest of the backlog, and the
        // two acts that follow from it. The task references both read are an
        // optional constructor parameter, like the proposal's: a host without
        // them relates items to items and takes a linked task's id as given.
        services.AddScoped<IQueryHandler<RelatedQuery, Result<InboxRelationsDto>>, RelatedQueryHandler>();
        services.AddScoped<ICommandHandler<LinkToTaskCommand, Result>, LinkToTaskCommandHandler>();
        services.AddScoped<ICommandHandler<MergeIntoTaskCommand, Result>, MergeIntoTaskCommandHandler>();
        services.AddScoped<ICommandHandler<EditNoteCommand, Result>, EditNoteCommandHandler>();

        services.AddScoped<IInboxItems, InboxItems>();

        // The two sync-facing ports, and the one slice behind them, are
        // transient where everything above is scoped. The task sync loop is a
        // singleton that resolves its session from the root provider, outside
        // any scope, and a scoped registration there is an InvalidOperationException
        // the loop reads as "this host does not replicate" — captures would stop
        // arriving with nothing on screen to say so. Transient is safe because all
        // three capture only the item repository and the clock, which a host
        // registers as singletons the way it does Work's repository — and the
        // two optional attachment ports the intake fetches files through, which a
        // host registers as singletons or transients for the same reason.
        services.AddTransient<ICommandHandler<ReceiveCaptureCommand, Result<InboxIntakeOutcome>>, ReceiveCaptureCommandHandler>();
        services.AddTransient<IInboxIntake, InboxIntake>();
        services.AddTransient<IInboxCaptureOutbox, InboxCaptureOutbox>();

        // A note's two-way sync (.devbook/arc42/06-runtime-view.md#mobile-note-sync),
        // transient for the reason the intake is: the sync loop resolves it from
        // the root provider.
        services.AddTransient<ICommandHandler<ReceiveNoteCommand, Result<InboxIntakeOutcome>>, ReceiveNoteCommandHandler>();
        services.AddTransient<IQueryHandler<ListPendingNotesQuery, Result<IReadOnlyList<InboxNoteDto>>>, ListPendingNotesQueryHandler>();
        services.AddTransient<ICommandHandler<MarkNotesPushedCommand, Result>, MarkNotesPushedCommandHandler>();
        services.AddTransient<IInboxNoteReplication, InboxNoteReplication>();

        // A note's meeting recordings, transcribed in the background once they have come
        // down (local ADR 0049). The transcriber and its record store are optional ports, as
        // the drafter is: a host without them leaves every recording on its note. The
        // handler is transient for the worker, which resolves it from the root provider;
        // the worker is the queue the note pull hands notes to, and the host starts it.
        services.AddTransient<ICommandHandler<TranscribeRecordingsCommand, Result<int>>, TranscribeRecordingsCommandHandler>();
        services.AddScoped<ICommandHandler<RetryTranscriptionCommand, Result>, RetryTranscriptionCommandHandler>();
        services.TryAddSingleton<InboxRecordingTranscriptionWorker>();
        services.TryAddSingleton<IInboxRecordingQueue>(provider => provider.GetRequiredService<InboxRecordingTranscriptionWorker>());

        // Every journal note handed to the Brain once more on start (local ADR 0076 §7),
        // so lines held back while no Brain was set or an append failed do not wait for
        // the phone's next line. The host starts it, as it starts the worker above.
        services.TryAddSingleton<InboxJournalCatchUp>();

        return services;
    }
}
