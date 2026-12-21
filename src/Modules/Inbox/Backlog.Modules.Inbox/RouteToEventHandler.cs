using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.Domain;
using Backlog.Modules.Inbox.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>
/// Events is asked first and the item marked routed only once the event exists
/// (.devbook/domain/inbox/requirements.md#requirement-to-event-routes-once-after-the-event-exists);
/// the aggregate's refusals are checked before, so a second routing makes no second event. The target is
/// optional: without Events it answers <see cref="InboxErrors.EventsUnavailableCode"/>, as while the area is off.
/// </summary>
public sealed class RouteToEventHandler(
    IInboxItemRepository items,
    TimeProvider clock,
    IInboxEventTarget? target = null)
    : ICommandHandler<RouteToEvent.Command, Result<RouteToEvent.Response>>
{
    public async Task<Result<RouteToEvent.Response>> Handle(
        RouteToEvent.Command command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (target is not { IsOffered: true }) return InboxErrors.EventsUnavailable;

        var item = await items.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (item is null) return InboxErrors.ItemNotFound;

        // The item and the home it goes to are one change set (local ADR 0086 §7).
        using var change = TriageChangeSet.Begin(item.Title);

        if (RouteToBacklogHandler.Refusal(item) is { } refused) return refused;

        var spotted = await target
            .SpotEventAsync(new InboxEventRequestDto(item.Id, item.Title, item.SourceUrl, FactsOf(item.EventFacts)), cancellationToken)
            .ConfigureAwait(false);
        return spotted switch
        {
            Ok<Guid>(var eventId) => await RoutedAsync(eventId).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<RouteToEvent.Response>> RoutedAsync(Guid eventId)
        {
            item.RouteToEvent(eventId, clock.GetUtcNow()).Expect("the route To Event it was checked for");
            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);

            return new RouteToEvent.Response(item.Id, eventId);
        }
    }

    private static InboxEventFactsDto? FactsOf(InboxEventFacts? facts) => facts is null
        ? null
        : new InboxEventFactsDto(DateOf(facts.Start), DateOf(facts.End), facts.Place, facts.PageUrl, facts.PageTitle);

    private static InboxEventDateDto? DateOf(InboxEventDate? date) =>
        date is null ? null : new InboxEventDateDto(date.Date, date.Time, date.Offset);
}
