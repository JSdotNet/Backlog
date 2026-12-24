using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.UI;

/// <summary>
/// The Events handlers the pane sends its commands and queries to, taken together so a window's
/// <see cref="EventsDesktopState"/> holds one reference for them, with the ports the pane hears a change on:
/// the task target and the Brain notes it reads an event's chips through, and the module's change notice.
/// <para>
/// A parameter object, not a façade (local ADR 0085 §6): it maps nothing and answers nothing of
/// its own. Each member is the handler the host registered for that use case, pipeline and all,
/// and the state builds the command and reads the use case's own answer.
/// </para>
/// </summary>
public sealed class EventsDesktopHandlers
{
    /// <summary>The list, in its two sections.</summary>
    public required IQueryHandler<ListKnowledgeEvents.Query, ListKnowledgeEvents.Response> ListKnowledgeEvents { get; init; }

    /// <summary>One event as the editor reads it.</summary>
    public required IQueryHandler<GetKnowledgeEvent.Query, Result<KnowledgeEventDto>> GetKnowledgeEvent { get; init; }

    /// <summary>Adds an event by its title.</summary>
    public required ICommandHandler<AddKnowledgeEvent.Command, Result<KnowledgeEventDto>> AddKnowledgeEvent { get; init; }

    /// <summary>Adds an event with every field the editor sets.</summary>
    public required ICommandHandler<AddDetailedKnowledgeEvent.Command, Result<KnowledgeEventDto>> AddDetailedKnowledgeEvent { get; init; }

    /// <summary>Renames an event.</summary>
    public required ICommandHandler<RenameKnowledgeEvent.Command, Result<KnowledgeEventDto>> RenameKnowledgeEvent { get; init; }

    /// <summary>Moves an event forward.</summary>
    public required ICommandHandler<MoveKnowledgeEvent.Command, Result<KnowledgeEventDto>> MoveKnowledgeEvent { get; init; }

    /// <summary>Skips an event.</summary>
    public required ICommandHandler<SkipKnowledgeEvent.Command, Result<KnowledgeEventDto>> SkipKnowledgeEvent { get; init; }

    /// <summary>Removes an event added by mistake.</summary>
    public required ICommandHandler<RemoveKnowledgeEvent.Command, Result> RemoveKnowledgeEvent { get; init; }

    /// <summary>Sets the typed dates.</summary>
    public required ICommandHandler<SetEventDates.Command, Result<KnowledgeEventDto>> SetEventDates { get; init; }

    /// <summary>Sets where the event happens.</summary>
    public required ICommandHandler<SetEventPlace.Command, Result<KnowledgeEventDto>> SetEventPlace { get; init; }

    /// <summary>Sets the edition's page.</summary>
    public required ICommandHandler<SetEventLink.Command, Result<KnowledgeEventDto>> SetEventLink { get; init; }

    /// <summary>Sets what the person wants to learn.</summary>
    public required ICommandHandler<SetEventWhatToLearn.Command, Result<KnowledgeEventDto>> SetEventWhatToLearn { get; init; }

    /// <summary>Replaces the key dates.</summary>
    public required ICommandHandler<SetEventKeyDates.Command, Result<KnowledgeEventDto>> SetEventKeyDates { get; init; }

    /// <summary>Sets the ticket.</summary>
    public required ICommandHandler<SetEventTicket.Command, Result<KnowledgeEventDto>> SetEventTicket { get; init; }

    /// <summary>Sets the cost.</summary>
    public required ICommandHandler<SetEventCost.Command, Result<KnowledgeEventDto>> SetEventCost { get; init; }

    /// <summary>Writes the verdict.</summary>
    public required ICommandHandler<SetEventVerdict.Command, Result<KnowledgeEventDto>> SetEventVerdict { get; init; }

    /// <summary>Every series.</summary>
    public required IQueryHandler<ListEventSeries.Query, ListEventSeries.Response> ListEventSeries { get; init; }

    /// <summary>Starts a series.</summary>
    public required ICommandHandler<StartEventSeries.Command, Result<EventSeriesDto>> StartEventSeries { get; init; }

    /// <summary>Names an event's series.</summary>
    public required ICommandHandler<SetEventSeries.Command, Result<KnowledgeEventDto>> SetEventSeries { get; init; }

    /// <summary>Links a Brain note.</summary>
    public required ICommandHandler<LinkBrainNote.Command, Result<KnowledgeEventDto>> LinkBrainNote { get; init; }

    /// <summary>Links a missing Brain note again.</summary>
    public required ICommandHandler<RelinkBrainNote.Command, Result<KnowledgeEventDto>> RelinkBrainNote { get; init; }

    /// <summary>Removes a note link.</summary>
    public required ICommandHandler<UnlinkEventNote.Command, Result<KnowledgeEventDto>> UnlinkEventNote { get; init; }

    /// <summary>Files and links a prep task.</summary>
    public required ICommandHandler<AddPrepTask.Command, Result<KnowledgeEventDto>> AddPrepTask { get; init; }

    /// <summary>Links a task the backlog holds.</summary>
    public required ICommandHandler<LinkExistingTask.Command, Result<KnowledgeEventDto>> LinkExistingTask { get; init; }

    /// <summary>The Brain notes the picker offers.</summary>
    public required IQueryHandler<ListBrainNoteCandidates.Query, ListBrainNoteCandidates.Response> ListBrainNoteCandidates { get; init; }

    /// <summary>The events whose address is Not looked up yet.</summary>
    public required IQueryHandler<ListPendingAddressLookups.Query, ListPendingAddressLookups.Response> ListPendingAddressLookups { get; init; }

    /// <summary>Sends one event's address to the geocoder, writing nothing.</summary>
    public required IQueryHandler<GeocodeEventAddress.Query, GeocodeEventAddress.Response> GeocodeEventAddress { get; init; }

    /// <summary>Keeps the geocoder's answer on the event.</summary>
    public required ICommandHandler<RecordAddressLookup.Command, Result> RecordAddressLookup { get; init; }

    /// <summary>The tasks an event links, which raise their own change.</summary>
    public required IEventTaskTarget TaskTarget { get; init; }

    /// <summary>The Brain notes an event links, which raise their own change and say why none can be linked.</summary>
    public required IEventBrainNotes BrainNotes { get; init; }

    /// <summary>Where a committed event or series write is announced, or null in a host that composes none.</summary>
    public IKnowledgeEventChangeNotice? ChangeNotice { get; init; }

    /// <summary>The handlers and ports as the host registered them, for a window's scope.</summary>
    public static EventsDesktopHandlers From(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return new EventsDesktopHandlers
        {
            ListKnowledgeEvents = services.GetRequiredService<IQueryHandler<ListKnowledgeEvents.Query, ListKnowledgeEvents.Response>>(),
            GetKnowledgeEvent = services.GetRequiredService<IQueryHandler<GetKnowledgeEvent.Query, Result<KnowledgeEventDto>>>(),
            AddKnowledgeEvent = services.GetRequiredService<ICommandHandler<AddKnowledgeEvent.Command, Result<KnowledgeEventDto>>>(),
            AddDetailedKnowledgeEvent = services.GetRequiredService<ICommandHandler<AddDetailedKnowledgeEvent.Command, Result<KnowledgeEventDto>>>(),
            RenameKnowledgeEvent = services.GetRequiredService<ICommandHandler<RenameKnowledgeEvent.Command, Result<KnowledgeEventDto>>>(),
            MoveKnowledgeEvent = services.GetRequiredService<ICommandHandler<MoveKnowledgeEvent.Command, Result<KnowledgeEventDto>>>(),
            SkipKnowledgeEvent = services.GetRequiredService<ICommandHandler<SkipKnowledgeEvent.Command, Result<KnowledgeEventDto>>>(),
            RemoveKnowledgeEvent = services.GetRequiredService<ICommandHandler<RemoveKnowledgeEvent.Command, Result>>(),
            SetEventDates = services.GetRequiredService<ICommandHandler<SetEventDates.Command, Result<KnowledgeEventDto>>>(),
            SetEventPlace = services.GetRequiredService<ICommandHandler<SetEventPlace.Command, Result<KnowledgeEventDto>>>(),
            SetEventLink = services.GetRequiredService<ICommandHandler<SetEventLink.Command, Result<KnowledgeEventDto>>>(),
            SetEventWhatToLearn = services.GetRequiredService<ICommandHandler<SetEventWhatToLearn.Command, Result<KnowledgeEventDto>>>(),
            SetEventKeyDates = services.GetRequiredService<ICommandHandler<SetEventKeyDates.Command, Result<KnowledgeEventDto>>>(),
            SetEventTicket = services.GetRequiredService<ICommandHandler<SetEventTicket.Command, Result<KnowledgeEventDto>>>(),
            SetEventCost = services.GetRequiredService<ICommandHandler<SetEventCost.Command, Result<KnowledgeEventDto>>>(),
            SetEventVerdict = services.GetRequiredService<ICommandHandler<SetEventVerdict.Command, Result<KnowledgeEventDto>>>(),
            ListEventSeries = services.GetRequiredService<IQueryHandler<ListEventSeries.Query, ListEventSeries.Response>>(),
            StartEventSeries = services.GetRequiredService<ICommandHandler<StartEventSeries.Command, Result<EventSeriesDto>>>(),
            SetEventSeries = services.GetRequiredService<ICommandHandler<SetEventSeries.Command, Result<KnowledgeEventDto>>>(),
            LinkBrainNote = services.GetRequiredService<ICommandHandler<LinkBrainNote.Command, Result<KnowledgeEventDto>>>(),
            RelinkBrainNote = services.GetRequiredService<ICommandHandler<RelinkBrainNote.Command, Result<KnowledgeEventDto>>>(),
            UnlinkEventNote = services.GetRequiredService<ICommandHandler<UnlinkEventNote.Command, Result<KnowledgeEventDto>>>(),
            AddPrepTask = services.GetRequiredService<ICommandHandler<AddPrepTask.Command, Result<KnowledgeEventDto>>>(),
            LinkExistingTask = services.GetRequiredService<ICommandHandler<LinkExistingTask.Command, Result<KnowledgeEventDto>>>(),
            ListBrainNoteCandidates = services.GetRequiredService<IQueryHandler<ListBrainNoteCandidates.Query, ListBrainNoteCandidates.Response>>(),
            ListPendingAddressLookups = services.GetRequiredService<IQueryHandler<ListPendingAddressLookups.Query, ListPendingAddressLookups.Response>>(),
            GeocodeEventAddress = services.GetRequiredService<IQueryHandler<GeocodeEventAddress.Query, GeocodeEventAddress.Response>>(),
            RecordAddressLookup = services.GetRequiredService<ICommandHandler<RecordAddressLookup.Command, Result>>(),
            TaskTarget = services.GetRequiredService<IEventTaskTarget>(),
            BrainNotes = services.GetRequiredService<IEventBrainNotes>(),
            ChangeNotice = services.GetService<IKnowledgeEventChangeNotice>(),
        };
    }
}
