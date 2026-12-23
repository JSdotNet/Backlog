using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventPlace</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventPlaceHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventPlace
{
    /// <summary>Sets where the event happens, or clears it with null, and answers the event as saved, before any
    /// geocoder call. An address still Not looked up yet is then sent once by the pane's state, outside the
    /// caller's call (local ADR 0101 §10).
    /// </summary>
    /// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-an-address-is-geocoded-once-when-it-is-saved</remarks>
    [ValidatableType]
    public sealed record Command(Guid Id, PlaceDto? Place);
}
