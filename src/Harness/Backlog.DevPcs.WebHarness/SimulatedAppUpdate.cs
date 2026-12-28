using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.UI.Components.AppUpdate;

namespace Backlog.DevPcs.WebHarness;

/// <summary>Answers every update check with <paramref name="state"/>, after a moment, as Windows does.
/// It asks no update source.</summary>
internal sealed class SimulatedAppUpdate(AppUpdateAvailability state, TimeSpan delay, TimeProvider time) : IDevPcsAppUpdate
{
    public async Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(delay, time, cancellationToken);

        return new AppUpdateCheckResult(state, state switch
        {
            AppUpdateAvailability.Unsupported => "This copy was not installed from its installer file. Install the latest release to get updates.",
            AppUpdateAvailability.Failed => "Check your connection and try again.",
            _ => "Simulated by the harness."
        });
    }
}
