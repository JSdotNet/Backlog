using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.UI.Components.AppUpdate;

using Microsoft.Extensions.Logging;

using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace Backlog.DevPcs;

/// <summary>
/// Asks Windows whether the App Installer file this copy came from names a newer version. A copy that
/// did not come from one, every Debug run included, answers <see cref="AppUpdateAvailability.Unsupported"/>.
/// </summary>
internal sealed partial class WindowsAppUpdate(ILogger<WindowsAppUpdate> logger) : IDevPcsAppUpdate
{
    private const string FailedMessage = "Check your connection and try again.";

    public async Task<AppUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (InstalledPackage() is not { } current)
        {
            return AppUpdateCheckResult.Unsupported("This copy was started from a build, not installed. It updates when you build it again.");
        }

        try
        {
            if (current.GetAppInstallerInfo() is null)
            {
                return AppUpdateCheckResult.Unsupported("This copy was not installed from its installer file. Install the latest release to get updates.");
            }

            // Not on Package.Current itself, which answers "Access denied".
            if (new PackageManager().FindPackageForUser(string.Empty, current.Id.FullName) is not { } package)
            {
                return AppUpdateCheckResult.Failed("Windows did not find the installed app.");
            }

            var result = await package.CheckUpdateAvailabilityAsync().AsTask(cancellationToken).ConfigureAwait(false);

            return result.Availability switch
            {
                PackageUpdateAvailability.NoUpdates => AppUpdateCheckResult.UpToDate(),
                PackageUpdateAvailability.Available => AppUpdateCheckResult.Available(),
                PackageUpdateAvailability.Required => AppUpdateCheckResult.Required(),
                PackageUpdateAvailability.Error => AppUpdateCheckResult.Failed(FailedMessage),
                _ => new AppUpdateCheckResult(AppUpdateAvailability.Unknown, "Windows did not say whether there is one.")
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCheckFailed(logger, exception);
            return AppUpdateCheckResult.Failed(FailedMessage);
        }
    }

    /// <summary>The package this process runs from; null when it runs from none.</summary>
    private static Package? InstalledPackage()
    {
        try
        {
            return Package.Current;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking for a new version of Dev PCs failed.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
