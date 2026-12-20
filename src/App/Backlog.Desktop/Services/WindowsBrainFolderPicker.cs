using Backlog.Desktop.UI.Shell;
using Backlog.Modules.Brain.Abstractions;

#if WINDOWS
using Microsoft.Maui.ApplicationModel;
using Windows.Storage.Pickers;
#endif

namespace Backlog.Desktop.Services;

/// <summary>
/// The Windows folder picker behind the Brain card's <b>Browse</b>, opened over the window
/// whose Settings asked for it (<see cref="CurrentShellWindow"/>), not whichever window the
/// app lists first.
/// </summary>
/// <remarks>
/// The head's own type because the WinRT picker must be told its owner window and opened on
/// the UI thread. One per window: local ADR 0098 §7.
/// </remarks>
public sealed class WindowsBrainFolderPicker(ShellWindows windows, CurrentShellWindow current) : IBrainFolderPicker
{
    public async Task<string?> PickFolderAsync(string? startFolder, CancellationToken cancellationToken = default)
    {
#if WINDOWS
        return await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var picker = new FolderPicker
            {
                // The picker cannot be pointed at an arbitrary path; the documents
                // library is the nearest start to where notes usually live.
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                CommitButtonText = "Use this folder",
            };
            picker.FileTypeFilter.Add("*");

            var window = windows.WindowFor(current.Key)?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
            if (window is null) return null;

            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));

            var folder = await picker.PickSingleFolderAsync().AsTask(cancellationToken);
            return folder?.Path;
        });
#else
        await Task.CompletedTask;
        return null;
#endif
    }
}
