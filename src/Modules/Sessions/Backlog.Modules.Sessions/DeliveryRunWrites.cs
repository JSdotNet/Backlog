using System.Text.Json.Nodes;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Sessions;

/// <summary>
/// How <c>IDeliverySurfaceLifecycle</c> writes a delivery run: through <see cref="IDeliveryRunFiles"/>, then
/// <see cref="IDeliveryRunChangeSignal.Raise"/> once the write has landed, so a listener that re-reads at once finds
/// the new file. The module raises its own signal after the save, as Work's <c>ImpedimentChanges</c> does, and never the
/// storage adapter (local ADR 0085 §8). A read, or a call refused before it wrote, raises nothing.
/// </summary>
internal sealed class DeliveryRunWrites(IDeliveryRunFiles files, IDeliveryRunChangeSignal? changes = null)
{
    private readonly IDeliveryRunFiles _files = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>The signal it raises, null where the host composed none.</summary>
    internal IDeliveryRunChangeSignal? Changes => changes;

    internal async Task WriteAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken)
    {
        await _files.WriteAsync(worktree, runId, run, cancellationToken).ConfigureAwait(false);

        changes?.Raise();
    }
}
