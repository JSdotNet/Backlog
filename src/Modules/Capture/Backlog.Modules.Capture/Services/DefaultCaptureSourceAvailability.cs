using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.Services;

namespace Backlog.Modules.Capture.Services;

/// <summary>
/// The fallback <see cref="ICaptureSourceAvailability"/> for a host that does not say whether the
/// Events area is on: every kind is offered but the event page. Fails closed, as a fresh device starts
/// with the area off; the adapter reading the <c>events</c> flag replaces it.
/// </summary>
/// <remarks>Rule: .devbook/domain/capture/requirements.md#requirement-no-event-page-source-while-the-area-is-off</remarks>
internal sealed class DefaultCaptureSourceAvailability : ICaptureSourceAvailability
{
    /// <summary>Never raised: this answer never changes.</summary>
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public bool IsOffered(CaptureSourceKind kind) => kind != CaptureSourceKind.EventPage;
}
