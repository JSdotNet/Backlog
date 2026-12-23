using Microsoft.UI.Windowing;
using Microsoft.Windows.AppLifecycle;

namespace Backlog.DevPcs.WinUI;

/// <summary>
/// Keeps Dev PCs to one running instance: a launch or a <c>devpcs://</c> activation that finds
/// one already running hands it the activation and ends, and the running one brings its window
/// to the front. The link carries nothing more to act on (local ADR 0103 §8).
/// </summary>
/// <remarks>Backlog's <c>BacklogLinkInstance</c> is the pattern, without its links and sign-in
/// start. Static: it runs in <see cref="Program"/> ahead of the container.</remarks>
internal static class DevPcsInstance
{
    private static readonly TimeSpan RedirectTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Claims this launch: true when it was handed to the instance already running, and this
    /// process is to end without starting the app; false when this process is to start.
    /// </summary>
    public static bool RedirectToRunningInstance()
    {
        try
        {
            var current = AppInstance.GetCurrent();
            var arguments = current.GetActivatedEventArgs();
            if (arguments.Kind is not (ExtendedActivationKind.Launch or ExtendedActivationKind.Protocol)) return false;

            // Listening before the key is claimed: a launch redirected here the moment it is
            // would otherwise find no one to hear it.
            current.Activated += (_, _) => BringMainWindowForward();

            var main = AppInstance.FindOrRegisterForKey(InstanceKey());
            if (main.IsCurrent) return false;

            // Windows grants the foreground only to a process the foreground one names.
            _ = AllowSetForegroundWindow(main.ProcessId);

            // Off this thread and waited for, briefly: a running instance that does not answer
            // leaves this process to end rather than hang without a window.
            _ = Task.Run(() => main.RedirectActivationToAsync(arguments).AsTask()).Wait(RedirectTimeout);
            return true;
        }
        catch (Exception exception)
        {
            // No log exists yet. A launch the Windows App SDK cannot place starts as a plain one.
            System.Diagnostics.Debug.WriteLine($"Claiming the Dev PCs instance failed: {exception}");
            return false;
        }
    }

    /// <summary>The running instance's window, restored and in front; nothing while the app has not started.
    /// Raised on a thread-pool thread, so it goes through the application's dispatcher.</summary>
    private static void BringMainWindowForward()
    {
        if (Microsoft.Maui.Controls.Application.Current is not { } app) return;

        app.Dispatcher.Dispatch(() =>
        {
            if (app.Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.UI.Xaml.Window window)
            {
                // Activate alone leaves a minimized window in the taskbar.
                if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } minimized)
                {
                    minimized.Restore();
                }

                window.Activate();
            }
        });
    }

    /// <summary>The key the running instance registers under. A packaged install is one app; a
    /// Debug build runs out of a worktree, often beside others, so its key names its folder.</summary>
    private static string InstanceKey()
    {
#if DEBUG
        var folder = AppContext.BaseDirectory.TrimEnd('\\', '/').ToUpperInvariant();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder)))[..16];
        return "devpcs-main-" + hash;
#else
        return "devpcs-main";
#endif
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
