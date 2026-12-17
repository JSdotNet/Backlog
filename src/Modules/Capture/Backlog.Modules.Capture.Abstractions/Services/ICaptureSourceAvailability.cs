namespace Backlog.Modules.Capture.Abstractions.Services;

/// <summary>
/// Whether a monitorable source is offered on this device right now: listed in the Sources panel and
/// read by the Capture button's run. Not the person's choice, which is <see cref="ICaptureSourceSettings"/>'s;
/// a withdrawn source keeps what was stored for it.
/// </summary>
/// <remarks>Rule: .devbook/domain/capture/requirements.md#requirement-no-event-page-source-while-the-area-is-off</remarks>
public interface ICaptureSourceAvailability
{
    /// <summary>Raised after the answer may have changed — a flag switched —
    /// so a panel listing the sources can redraw.</summary>
    event Action? Changed;

    /// <summary>Whether the kind is offered now. A host that cannot say is
    /// expected to withdraw what depends on it rather than offer it.</summary>
    bool IsOffered(CaptureSourceKind kind);
}
