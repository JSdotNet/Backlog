namespace Backlog.DevPcs.WinUI;

/// <summary>
/// The head's entry point, in place of the one the XAML compiler generates
/// (<c>DISABLE_XAML_GENERATED_MAIN</c> in the project file), which it repeats but for one step:
/// a second launch — Backlog's <c>devpcs://</c> link among them — is handed to the instance
/// already running, and this process ends before the XAML framework starts. Before, not in the
/// <see cref="App"/> constructor, as the Windows App SDK's instancing guidance has it.
/// </summary>
public static class Program
{
    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (DevPcsInstance.RedirectToRunningInstance()) return;

        Microsoft.UI.Xaml.Application.Start(_ =>
        {
            var context = new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }
}
