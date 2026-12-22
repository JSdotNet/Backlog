using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Events;

/// <summary>
/// Sends the event's address to the geocoder and answers what it said, writing nothing: a query, so the call
/// never runs inside a transaction, however long the network takes (local ADR 0101 §10).
/// <see cref="RecordAddressLookupHandler"/> keeps the answer.
/// </summary>
public sealed partial class GeocodeEventAddressHandler(
    IKnowledgeEventRepository events,
    IAddressGeocoder geocoder,
    ILogger<GeocodeEventAddressHandler>? log = null)
    : IQueryHandler<GeocodeEventAddress.Query, GeocodeEventAddress.Response>
{
    private static readonly GeocodeEventAddress.Response NothingSent = new(Sent: null, AddressLookup.NotLookedUpYet, Point: null);

    private readonly ILogger _log = log ?? NullLogger<GeocodeEventAddressHandler>.Instance;

    public async Task<GeocodeEventAddress.Response> Handle(GeocodeEventAddress.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await events.GetAsync(query.Id, cancellationToken).ConfigureAwait(false) is not { } current) return NothingSent;

        var address = current.Place switch
        {
            { Lookup: AddressLookup.NotLookedUpYet, Address: { } due } => due,
            { Lookup: AddressLookup.NotFound, Address: { } again } when query.Retry => again,
            _ => null
        };
        if (address is null) return NothingSent;

        var answer = await GeocodeAsync(address, cancellationToken).ConfigureAwait(false);

        return new GeocodeEventAddress.Response(
            KnowledgeEventViews.AddressDtoOf(address),
            answer.Lookup,
            answer.Point is { } point ? new MapPointDto(point.Latitude, point.Longitude) : null);
    }

    /// <summary>The geocoder's answer, or no answer when it throws: a geocoder that breaks its
    /// contract fails no save. Only the exception's type is logged, never its message, which
    /// may carry the request and with it the address (local ADR 0101 §10, guideline 0004).</summary>
    private async Task<GeocodeAnswer> GeocodeAsync(Address address, CancellationToken cancellationToken)
    {
        try
        {
            return await geocoder.GeocodeAsync(address, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // No answer back is Not looked up yet, whatever the adapter threw.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogGeocodingFailed(_log, exception.GetType().Name);
            return GeocodeAnswer.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Geocoding an event's address failed with {ExceptionType}.")]
    private static partial void LogGeocodingFailed(ILogger logger, string exceptionType);
}
