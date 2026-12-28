using Backlog.Desktop.UI.Shell;

using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Backlog.Desktop.WebHarness;

/// <summary>
/// Tells a tab's windows when its connection drops and when it is back, so the tabs that stay
/// know at once that a tab went with its browser.
/// </summary>
/// <param name="windows">The windows of this circuit's own tab.</param>
internal sealed class HarnessTabConnection(BrowserTabShellWindows windows) : CircuitHandler
{
    /// <inheritdoc />
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        windows.ConnectionLost();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>Also called for a circuit's first connection.</remarks>
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        windows.ConnectionBack();
        return Task.CompletedTask;
    }
}
