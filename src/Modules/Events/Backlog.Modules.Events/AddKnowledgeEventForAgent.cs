using System.ComponentModel;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Mcp;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Events;

/// <summary>
/// <c>add_knowledge_event</c>: an agent adds a knowledge event through the pane's own
/// <see cref="AddDetailedKnowledgeEvent"/>, never the database, so the pane's rules refuse with the same
/// code; this use case only reads the text arguments a model sends. Its own group behind <c>events</c>
/// (local ADR 0101 §6). An open Events pane hears it on <c>IKnowledgeEventChangeNotice</c>.
/// </summary>
/// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-assistant-adds-an-event-in-one-write</remarks>
public static class AddKnowledgeEventForAgent
{
    /// <summary>The tool's arguments as a model sent them, read in <see cref="Handler"/>.</summary>
    [OutsideUnitOfWork("Adds the event through the AddDetailedKnowledgeEvent handler, whose command runs in its own unit of work.")]
    public sealed record Command(
        string Title,
        string? Series = null,
        string? Start = null,
        string? End = null,
        bool? Online = null,
        string? Venue = null,
        string? Link = null,
        string? WhatToLearn = null,
        string? Ticket = null,
        decimal? CostAmount = null,
        string? CostCurrency = null);

    /// <summary>Reads the arguments — a time with no offset in this machine's zone — and adds the event in one
    /// request; a word that reads as nothing, or the pane's refusal, is the tool's error with its code.</summary>
    public sealed class Handler(ICommandHandler<AddDetailedKnowledgeEvent.Command, Result<KnowledgeEventDto>> add, TimeProvider? clock = null)
        : ICommandHandler<Command, KnowledgeEventPayload>
    {
        public async Task<KnowledgeEventPayload> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            var zone = (clock ?? TimeProvider.System).LocalTimeZone;

            var request = new NewKnowledgeEventDto(
                command.Title,
                command.Series,
                EventToolArguments.ReadDate(command.Start, "start", zone).ValueOrThrow(),
                EventToolArguments.ReadDate(command.End, "end", zone).ValueOrThrow(),
                EventToolArguments.PlaceOf(command.Online, command.Venue),
                command.Link,
                command.WhatToLearn,
                EventToolArguments.ReadTicket(command.Ticket).ValueOrThrow(),
                EventToolArguments.CostOf(command.CostAmount, command.CostCurrency).ValueOrThrow());

            // The pane's write is the person's change set (local ADR 0086 §7), unless the MCP call
            // already named an agent's, as the pane's own Add opened one.
            using var change = ChangeContext.BeginIfNone(ChangeActor.Person, "Events pane edit");
            var added = await add.Handle(new AddDetailedKnowledgeEvent.Command(request), cancellationToken).ConfigureAwait(false);

            return KnowledgeEventPayload.From(added.ValueOrThrow());
        }
    }

    /// <summary>The MCP tool: hands its arguments to the <see cref="Command"/> as they came.</summary>
    [McpServerToolType]
    public sealed class Tool(ICommandHandler<Command, KnowledgeEventPayload> handler)
    {
        public const string Name = "add_knowledge_event";

        // Not idempotent: the pane's Add keeps no key a second call could match on, so the same
        // title sent twice is two events. Not destructive: nothing that was there changes. Closed:
        // the events are this machine's, and reach the phone only through the sync it has.
        [McpServerTool(Name = Name, Title = "Add a knowledge event", ReadOnly = false, Idempotent = false, Destructive = false, OpenWorld = false)]
        [Description(
            "Adds a knowledge event — a conference, meetup or course the person might go to, to learn something — as the "
            + "Events pane's Add does. It lands Spotted, whatever else is given, and dates given here carry the date source "
            + "Typed. Only the title is required. A series is named by its name: an existing series (matched without regard "
            + "to case) is joined, and an unknown name starts a new series. Calling this twice adds two events. Answers the "
            + "new event's id, title, state, series and dates. Refused, with nothing written, for a blank title "
            + "(events.knowledge-event.has-a-title), an end before the start or an end with no start "
            + "(events.knowledge-event.end-not-before-start), a venue and online together (events.knowledge-event.place-is-venue-or-online), a negative cost or one "
            + "with no currency or no amount (events.knowledge-event.cost-not-negative-with-currency), a series name two series share (event_series.ambiguous), a "
            + "date that is not ISO 8601 (events.date_unreadable) and an unknown ticket word (events.unknown_ticket).")]
        public Task<KnowledgeEventPayload> AddAsync(
            [Description("The event's title, as the person would say it, e.g. Techorama Belgium 2027.")]
            string title,
            [Description("Optional. The series' name, e.g. Techorama: an existing series is joined, a new name starts one.")]
            string? series = null,
            [Description("Optional. The first day, ISO 8601: yyyy-MM-dd, or with a time, yyyy-MM-ddTHH:mm with an offset "
                + "(+01:00 or Z). A time with no offset is read in this machine's time zone.")]
            string? start = null,
            [Description("Optional. The last day, in the same form as start; needs a start, on or after it.")]
            string? end = null,
            [Description("Optional. True for an online event. Not together with a venue.")]
            bool? online = null,
            [Description("Optional. Where the event happens, in free text, e.g. Kinepolis Antwerp. Not together with online.")]
            string? venue = null,
            [Description("Optional. The event's page.")]
            string? link = null,
            [Description("Optional. What the person hopes to learn there, in free text.")]
            string? whatToLearn = null,
            [Description("Optional. not_bought, bought, or not_needed.")]
            string? ticket = null,
            [Description("Optional. What going costs, zero or more; needs costCurrency.")]
            decimal? costAmount = null,
            [Description("Optional. The cost's currency code, e.g. EUR; needs costAmount.")]
            string? costCurrency = null,
            [Description("Your Claude session id, so this write joins your session's change set. Optional.")]
            string? sessionId = null,
            CancellationToken cancellationToken = default) =>
            handler.Handle(new Command(title, series, start, end, online, venue, link, whatToLearn, ticket, costAmount, costCurrency), cancellationToken);
    }
}
