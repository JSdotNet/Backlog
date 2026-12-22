using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

/// <summary>
/// Keeps what <see cref="GeocodeEventAddressHandler"/> answered, on the event as it is now. The event decides
/// whether the answer still applies, and a save is made only when it did; an event that is gone keeps nothing.
/// Refused, with the event's code, for an answer whose point disagrees with its lookup.
/// </summary>
public sealed class RecordAddressLookupHandler(IKnowledgeEventRepository events)
    : ICommandHandler<RecordAddressLookup.Command, Result>
{
    public async Task<Result> Handle(RecordAddressLookup.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(command.Address);

        if (await events.GetAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } current) return Result.Success();

        if (EventInput.AddressOf(command.Address) is not Ok<Address>(var address))
            throw new ArgumentException("The address a lookup answered is one the event held.", nameof(command));

        MapPoint? point = null;
        if (command.Point is { } sent)
        {
            if (MapPoint.Create(sent.Latitude, sent.Longitude) is not Ok<MapPoint>(var made))
                throw new ArgumentException("The point a lookup answered lies on the globe.", nameof(command));
            point = made;
        }

        var before = current.Place;
        var recorded = current.RecordLookup(address, command.Lookup, point);
        if (recorded is Failure) return recorded;

        if (current.Place != before) await events.SaveAsync(current, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
