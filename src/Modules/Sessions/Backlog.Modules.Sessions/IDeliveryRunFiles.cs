using System.Text.Json.Nodes;

namespace Backlog.Modules.Sessions;

/// <summary>Where a delivery run's file is written: the port the module writes a run through, answered by the
/// adapters' run store.</summary>
internal interface IDeliveryRunFiles
{
    /// <summary>Writes run <paramref name="runId"/> of <paramref name="worktree"/> whole.</summary>
    Task WriteAsync(string worktree, string runId, JsonObject run, CancellationToken cancellationToken);
}
