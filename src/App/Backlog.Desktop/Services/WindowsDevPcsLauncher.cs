using Backlog.Desktop.UI.Shell;

using Microsoft.Extensions.Logging;

using LaunchQuerySupportStatus = Windows.System.LaunchQuerySupportStatus;
using LaunchQuerySupportType = Windows.System.LaunchQuerySupportType;
// Aliased: MAUI's implicit usings bring a Launcher of their own.
using WindowsLauncher = Windows.System.Launcher;

namespace Backlog.Desktop.Services;

/// <summary>
/// Opens Dev PCs through Windows' launcher (local ADR 0103 §8): its <c>devpcs://</c> link when an
/// installed app registers the scheme, else its install page in the browser, never Windows' own
/// "find an app" prompt.
/// </summary>
internal sealed partial class WindowsDevPcsLauncher(ILogger<WindowsDevPcsLauncher> logger) : IDevPcsLauncher
{
    public async Task<DevPcsLaunch> OpenAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var app = new Uri(DevPcsLinks.App);
            var support = await WindowsLauncher.QueryUriSupportAsync(app, LaunchQuerySupportType.Uri).AsTask(cancellationToken);
            if (support == LaunchQuerySupportStatus.Available)
            {
                return await WindowsLauncher.LaunchUriAsync(app).AsTask(cancellationToken) ? DevPcsLaunch.App : DevPcsLaunch.Failed;
            }

            return await WindowsLauncher.LaunchUriAsync(new Uri(DevPcsLinks.InstallPage)).AsTask(cancellationToken)
                ? DevPcsLaunch.InstallPage
                : DevPcsLaunch.Failed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogOpenFailed(logger, exception);
            return DevPcsLaunch.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening Dev PCs failed.")]
    private static partial void LogOpenFailed(ILogger logger, Exception exception);
}
