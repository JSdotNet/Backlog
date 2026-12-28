using Backlog.Modules.DevPc.UI.DevPcs;

namespace Backlog.DevPcs.WebHarness;

/// <summary>Backlog on this PC as the configuration says: there or not, and opening or not. It starts
/// no process, so opening it shows nothing.</summary>
internal sealed class SimulatedBacklog(bool installed, bool openFails) : IBacklogLauncher
{
    public Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default) => Task.FromResult(installed);

    public Task<bool> OpenAsync(CancellationToken cancellationToken = default) => Task.FromResult(installed && !openFails);
}
