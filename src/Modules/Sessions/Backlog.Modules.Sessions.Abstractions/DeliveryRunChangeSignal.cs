using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// Says that a delivery run was written on this machine, so an open Sessions pane re-reads
/// the runs through <see cref="IDeliveryRunSource"/>. One per process, and the Sessions
/// module raises it after each run write that <see cref="IDeliverySurfaceLifecycle"/> makes,
/// never a storage adapter (local ADR 0085 §8). It is raised on a request
/// thread, possibly under the run's write gate, so a listener marshals onto its own thread
/// and returns at once.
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

    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}
