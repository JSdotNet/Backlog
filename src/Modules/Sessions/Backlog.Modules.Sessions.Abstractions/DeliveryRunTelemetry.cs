using System.Text.Json;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// Where a coding session's own hook events land: the measured half of a delivery run
/// that <see cref="IDeliverySurfaceLifecycle"/> cannot supply, forwarded by the
/// <c>backlog-tools</c> plugin's hook and attributed to the session's run in progress.
/// Best effort: a payload it cannot attribute or read is recorded as nothing, never
/// raised, because the caller is a hook that must never fail its tool call.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#delivery-run-telemetry</remarks>
public interface IDeliveryRunTelemetry
{
    /// <summary>Records one hook event, given as the host sent it —
    /// <c>hook_event_name</c>, <c>session_id</c>, <c>cwd</c>,
    /// <c>transcript_path</c> and the event's own fields.</summary>
    Task RecordAsync(JsonElement hookEvent, CancellationToken cancellationToken = default);
}
