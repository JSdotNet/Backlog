namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// Says that a delivery run was written on this machine, so an open Sessions pane re-reads
/// the runs through <see cref="IDeliveryRunSource"/>. <see cref="IDeliverySurfaceLifecycle"/>
/// is its only raiser; hook telemetry does not raise it, since its figures show on the next
/// lifecycle write.
/// <para>
/// One per process (local ADR 0043, §5). It is raised on a request thread, possibly under
/// the run's write gate, so a listener marshals onto its own thread and returns at once.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-a-run-recorded-here-shows-in-an-open-list-without-refresh</remarks>
public interface IDeliveryRunChangeSignal
{
    /// <summary>Raised after a run file was written, on whatever thread wrote it.</summary>
    event Action? Changed;

    /// <summary>Tells the listeners a run was written.</summary>
    void Raise();
}

/// <summary>The one <see cref="IDeliveryRunChangeSignal"/>: an event, raised as asked.</summary>
public sealed class DeliveryRunChangeSignal : IDeliveryRunChangeSignal
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
