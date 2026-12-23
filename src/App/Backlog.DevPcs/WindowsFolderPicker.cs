using Backlog.Modules.DevPc.Abstractions;

#if WINDOWS
using Microsoft.Maui.ApplicationModel;
using Windows.Storage.Pickers;
#endif

namespace Backlog.DevPcs;

/// <summary>The Windows folder picker behind Browse, opened over the app's one window.</summary>
/// <remarks>The WinRT picker must be told its owner window and opened on the UI thread.</remarks>
public sealed class WindowsFolderPicker : IDevPcsFolderPicker
{
    public async Task<string?> PickFolderAsync(CancellationToken ct = default)
    {
#if WINDOWS
        return await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var picker = new FolderPicker
            {
                SuggestedStartLocation = PickerLocationId.ComputerFolder,
                CommitButtonText = "Use this folder",
            };
            picker.FileTypeFilter.Add("*");

            var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window;
            if (window is null) return null;

            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));

            var folder = await picker.PickSingleFolderAsync().AsTask(ct);
            return folder?.Path;
        });
#else
        await Task.CompletedTask;
        return null;
#endif
    }
}
