using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.SharedKernel;

using Microsoft.Extensions.Logging;

using LaunchQuerySupportStatus = Windows.System.LaunchQuerySupportStatus;
using LaunchQuerySupportType = Windows.System.LaunchQuerySupportType;
// Aliased: MAUI's implicit usings bring a Launcher of their own.
using WindowsLauncher = Windows.System.Launcher;

namespace Backlog.DevPcs;

/// <summary>
/// Opens Backlog through Windows' launcher with <see cref="SurfaceLink.Open"/> (local ADR 0103 §8).
/// Backlog is installed when an app on this PC registers that link's scheme, so a Backlog run from a
/// build, which registers none, reads as not installed.
/// </summary>
internal sealed partial class WindowsBacklogLauncher(ILogger<WindowsBacklogLauncher> logger) : IBacklogLauncher
{
    private static readonly Uri Link = new(SurfaceLink.Open);

    public async Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var support = await WindowsLauncher.QueryUriSupportAsync(Link, LaunchQuerySupportType.Uri).AsTask(cancellationToken);
            return support == LaunchQuerySupportStatus.Available;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogQueryFailed(logger, exception);
            return false;
        }
    }

    public async Task<bool> OpenAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // Asked again: without an app for the link, Windows would show its own "find an app" prompt.
            return await IsInstalledAsync(cancellationToken)
                && await WindowsLauncher.LaunchUriAsync(Link).AsTask(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogOpenFailed(logger, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Asking Windows whether Backlog is installed failed.")]
    private static partial void LogQueryFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Opening Backlog failed.")]
    private static partial void LogOpenFailed(ILogger logger, Exception exception);
}
