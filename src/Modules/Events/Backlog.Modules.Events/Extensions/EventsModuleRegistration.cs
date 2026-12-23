using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Mcp;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Events.Extensions;

/// <summary>
/// The module's composition root (guideline ADR 0003, local ADR 0101 §7). A host calls
/// <see cref="AddEventsModule"/> once. Registers every handler under its handler interface (local ADR 0085
/// §6): the pane's scoped, since they hold Work's scoped port through <see cref="IEventTaskTarget"/>; and
/// the ones the sync loop and the Calendar's join send from the root provider — the To Event route's
/// <see cref="SpotKnowledgeEvent"/>, the read contract's <see cref="ListDecidedEvents"/> and the phone's
/// <see cref="ApplyAttachmentRequest"/> — transient.
/// </summary>
public static class EventsModuleRegistration
{
    public static IServiceCollection AddEventsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);

        // The handlers are added, not tried, as each comes wrapped in its pipeline: a second call adds
        // none of them twice, as it adds nothing else twice.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>))) return services;

        // What every committed command that saved an event or a series raises, once, after the commit
        // (local ADR 0086 §6), forwarded to the sync loop through IKnowledgeEventReplication.Changed.
        // A singleton: the pane, the policy and the tool write from scopes of their own, the loop
        // from none, and they must meet on one notice. The event handler is transient, as the loop
        // sends ApplyAttachmentRequest from the root provider and its event raises one.
        services.TryAddSingleton<KnowledgeEventChangeNotice>();
        services.TryAddSingleton<IKnowledgeEventChangeNotice>(sp => sp.GetRequiredService<KnowledgeEventChangeNotice>());
        services.AddEventHandlers(handlers =>
        {
            handlers.AddTransient<IDomainEventHandler<KnowledgeEventChanged>, AnnounceKnowledgeEventChange>();
            handlers.AddTransient<IDomainEventHandler<EventSeriesChanged>, AnnounceEventSeriesChange>();
        });

        // The map's provider ports (local ADR 0101 §9): until the host registers the Azure Maps
        // adapter, a saved address is sent nowhere and the map has no tiles, as with no map key.
        // TryAdd, so a host that registered its adapter first keeps it.
        services.TryAddSingleton<IAddressGeocoder, NoAddressGeocoder>();
        services.TryAddSingleton<IEventMapTiles, NoEventMapTiles>();

        // What the pane's handlers share: the event as the pane reads it, and one edit of it. Scoped,
        // for the task target they read the event's tasks through.
        services.TryAddScoped<KnowledgeEventViews>();
        services.TryAddScoped<KnowledgeEventEdits>();

        // The Harvest Task Policy holds the task target, Scoped like the handlers that use it; the
        // worker is the Desktop clock, a singleton the desktop heads resolve at start, which
        // sends FileDueHarvestTasks from a scope per check.
        services.TryAddScoped<HarvestTaskPolicy>();
        services.TryAddSingleton<HarvestTaskWorker>();

        // The replication port the sync client's knowledge event exchange reads and writes
        // through (local ADR 0101 §2), over the host's replica stores when it registered them.
        services.TryAddSingleton<IKnowledgeEventReplication, KnowledgeEventReplication>();

        // The metadata of the [ValidatableType] commands Events.Contracts publishes, which the pipeline's
        // validation step reads (local ADR 0085 §12).
        services.AddEventsContractsValidation();

        services.AddHandlers(handlers =>
        {
            // The pane's reads and writes, sent by each window's EventsDesktopState.
            handlers.AddScoped<IQueryHandler<ListKnowledgeEvents.Query, ListKnowledgeEvents.Response>, ListKnowledgeEventsHandler>();
            handlers.AddScoped<IQueryHandler<GetKnowledgeEvent.Query, Result<KnowledgeEventDto>>, GetKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<AddKnowledgeEvent.Command, Result<KnowledgeEventDto>>, AddKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<AddDetailedKnowledgeEvent.Command, Result<KnowledgeEventDto>>, AddDetailedKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<RenameKnowledgeEvent.Command, Result<KnowledgeEventDto>>, RenameKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<MoveKnowledgeEvent.Command, Result<KnowledgeEventDto>>, MoveKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<SkipKnowledgeEvent.Command, Result<KnowledgeEventDto>>, SkipKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<RemoveKnowledgeEvent.Command, Result>, RemoveKnowledgeEventHandler>();
            handlers.AddScoped<ICommandHandler<SetEventDates.Command, Result<KnowledgeEventDto>>, SetEventDatesHandler>();
            handlers.AddScoped<ICommandHandler<SetEventPlace.Command, Result<KnowledgeEventDto>>, SetEventPlaceHandler>();
            handlers.AddScoped<ICommandHandler<SetEventLink.Command, Result<KnowledgeEventDto>>, SetEventLinkHandler>();
            handlers.AddScoped<ICommandHandler<SetEventWhatToLearn.Command, Result<KnowledgeEventDto>>, SetEventWhatToLearnHandler>();
            handlers.AddScoped<ICommandHandler<SetEventKeyDates.Command, Result<KnowledgeEventDto>>, SetEventKeyDatesHandler>();
            handlers.AddScoped<ICommandHandler<SetEventTicket.Command, Result<KnowledgeEventDto>>, SetEventTicketHandler>();
            handlers.AddScoped<ICommandHandler<SetEventCost.Command, Result<KnowledgeEventDto>>, SetEventCostHandler>();
            handlers.AddScoped<ICommandHandler<SetEventVerdict.Command, Result<KnowledgeEventDto>>, SetEventVerdictHandler>();
            handlers.AddScoped<IQueryHandler<ListEventSeries.Query, ListEventSeries.Response>, ListEventSeriesHandler>();
            handlers.AddScoped<ICommandHandler<StartEventSeries.Command, Result<EventSeriesDto>>, StartEventSeriesHandler>();
            handlers.AddScoped<ICommandHandler<SetEventSeries.Command, Result<KnowledgeEventDto>>, SetEventSeriesHandler>();
            handlers.AddScoped<ICommandHandler<LinkBrainNote.Command, Result<KnowledgeEventDto>>, LinkBrainNoteHandler>();
            handlers.AddScoped<ICommandHandler<RelinkBrainNote.Command, Result<KnowledgeEventDto>>, RelinkBrainNoteHandler>();
            handlers.AddScoped<ICommandHandler<UnlinkEventNote.Command, Result<KnowledgeEventDto>>, UnlinkEventNoteHandler>();
            handlers.AddScoped<ICommandHandler<AddPrepTask.Command, Result<KnowledgeEventDto>>, AddPrepTaskHandler>();
            handlers.AddScoped<ICommandHandler<LinkExistingTask.Command, Result<KnowledgeEventDto>>, LinkExistingTaskHandler>();
            handlers.AddScoped<IQueryHandler<ListBrainNoteCandidates.Query, ListBrainNoteCandidates.Response>, ListBrainNoteCandidatesHandler>();

            // The address lookup, split so the geocoder never runs inside a transaction: the query
            // sends the address and writes nothing, the command keeps the answer.
            handlers.AddScoped<IQueryHandler<ListPendingAddressLookups.Query, ListPendingAddressLookups.Response>, ListPendingAddressLookupsHandler>();
            handlers.AddScoped<IQueryHandler<GeocodeEventAddress.Query, GeocodeEventAddress.Response>, GeocodeEventAddressHandler>();
            handlers.AddScoped<ICommandHandler<RecordAddressLookup.Command, Result>, RecordAddressLookupHandler>();

            // The agent's add_knowledge_event, through the pane's own add.
            handlers.AddScoped<ICommandHandler<AddKnowledgeEventForAgent.Command, KnowledgeEventPayload>, AddKnowledgeEventForAgent.Handler>();

            // The Desktop clock's filing, sent from the worker's scope per check.
            handlers.AddScoped<ICommandHandler<FileDueHarvestTasks.Command, FileDueHarvestTasks.Response>, FileDueHarvestTasks.Handler>();

            // Transient, where everything above is scoped: the Inbox's To Event route, the Calendar's
            // join and the sync loop's attachment requests send these from the root provider, outside
            // any scope, and each takes only the host's singleton stores.
            handlers.AddTransient<ICommandHandler<SpotKnowledgeEvent.Command, Result<SpotKnowledgeEvent.Response>>, SpotKnowledgeEventHandler>();
            handlers.AddTransient<IQueryHandler<ListDecidedEvents.Query, ListDecidedEvents.Response>, ListDecidedEventsHandler>();
            handlers.AddTransient<ICommandHandler<ApplyAttachmentRequest.Command, ApplyAttachmentRequest.Response>, ApplyAttachmentRequest.Handler>();
        });

        return services;
    }
}
