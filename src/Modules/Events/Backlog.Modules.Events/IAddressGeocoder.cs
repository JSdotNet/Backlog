using Backlog.Modules.Events.Abstractions;
using Backlog.Modules.Events.DomainModels;

namespace Backlog.Modules.Events;

/// <summary>
/// The geocoder an in-person event's address is sent to, once, when the person saves it new or
/// changed or presses Look up now (local ADR 0101 §9 and §10). Only the address's four parts go out:
/// never the venue name, the title or anything else about the event.
/// Offline, no key, a timeout, a <c>429</c> or a <c>5xx</c> is <see cref="GeocodeAnswer.Failed"/>, never
/// <see cref="GeocodeAnswer.NotFound"/>, answered rather than thrown; an adapter never logs the address
/// or the point. The module's default sends nothing, as a desktop with no map key.
/// </summary>
public interface IAddressGeocoder
{
    Task<GeocodeAnswer> GeocodeAsync(Address address, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a geocoder answered for one address, as the <see cref="AddressLookup"/> it leaves the
/// event in: Placed with its point, Address not found, or Not looked up yet when no answer came
/// back. A Placed answer always carries its point, and no other answer carries one.
/// </summary>
public sealed record GeocodeAnswer
{
    private GeocodeAnswer(AddressLookup lookup, MapPoint? point)
    {
        Lookup = lookup;
        Point = point;
    }

    public AddressLookup Lookup { get; }

    /// <summary>The point found; set exactly when <see cref="Lookup"/> is Placed.</summary>
    public MapPoint? Point { get; }

    /// <summary>A usable match: the first answer of High or Medium confidence finer than a
    /// province (ADR 0101 §10), at <paramref name="point"/>.</summary>
    public static GeocodeAnswer Placed(MapPoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return new GeocodeAnswer(AddressLookup.Placed, point);
    }

    /// <summary>The geocoder answered, with no usable match.</summary>
    public static GeocodeAnswer NotFound { get; } = new(AddressLookup.NotFound, point: null);

    /// <summary>No answer came back: offline, no key, or the call failed.</summary>
    public static GeocodeAnswer Failed { get; } = new(AddressLookup.NotLookedUpYet, point: null);
}
