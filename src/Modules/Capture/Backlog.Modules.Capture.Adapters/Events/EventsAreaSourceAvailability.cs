using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.Modules.Events.Abstractions;
using Backlog.SharedKernel;

namespace Backlog.Modules.Capture.Adapters.Events;

/// <summary>
/// Answers <see cref="ICaptureSourceAvailability"/> from the Events area's
/// flag: the event page source is offered while <see cref="EventsFeatures.Events"/>
/// is on, and every other kind always.
/// With no feature settings to ask, the event page stays withdrawn.
/// </summary>
/// <remarks>Rule: .devbook/domain/capture/requirements.md#requirement-no-event-page-source-while-the-area-is-off</remarks>
internal sealed class EventsAreaSourceAvailability(IAppFeatureSettings? features = null) : ICaptureSourceAvailability
{
    public event Action? Changed
    {
        add
        {
            if (features is not null) features.Changed += value;
        }
        remove
        {
            if (features is not null) features.Changed -= value;
        }
    }

    public bool IsOffered(CaptureSourceKind kind) =>
        kind != CaptureSourceKind.EventPage
        || (features is not null && features.IsEnabled(EventsFeatures.Events));
}
