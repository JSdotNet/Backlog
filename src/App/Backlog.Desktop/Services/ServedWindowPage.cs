using Backlog.Desktop.UI.Shell;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Mcp;

using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;

using NativeWebView = Microsoft.UI.Xaml.Controls.WebView2;
// Aliased: MAUI's implicit usings bring a Launcher of their own.
using WindowsLauncher = Windows.System.Launcher;

namespace Backlog.Desktop.Services;

/// <summary>What <see cref="ServedWindowPage"/> asks of the window it is in.</summary>
/// <param name="PageWent">The page the window had is gone; the next one takes over what waits for it.</param>
/// <param name="Link">The address to load from a port, minted for one load, on what the window last
/// reported; null once the window closed.</param>
/// <param name="TurnTo">The window shows another surface or place from now on.</param>
/// <param name="Open">Opens a window of the head's.</param>
/// <param name="ShowInProcess">Puts the surface in the window in process, in this page's place.</param>
internal sealed record ServedWindowHead(
    Action PageWent,
    Func<int, Uri?> Link,
    Action<SurfaceWindowLink> TurnTo,
    Action<SurfaceWindowLink> Open,
    Action ShowInProcess);

/// <summary>
/// The page of a window whose surface is served: a web view on the loopback listener's page, whose
/// circuit renders off the UI thread, under "Loading…" until it is there. It carries out what
/// <see cref="ServedWindowLoads"/> and <see cref="ServedWindowNavigation"/> decide.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10. Touched on the main thread only, but for
/// <see cref="Reported"/>.</remarks>
internal sealed partial class ServedWindowPage : ContentPage, IDisposable
{
    private readonly IMcpEndpointSource _listener;
    private readonly ServedWindowHead _head;
    private readonly ILogger _log;
    private readonly ServedWindowLoads _loads;
    private readonly ServedWindowNavigation _navigation = new();

    private readonly Grid _layout = [];
    private readonly Label _loading = new()
    {
        Text = "Loading…",
        AutomationId = "served-window-loading",
        Padding = 16,
        BackgroundColor = CaptionColors.Background,
        TextColor = CaptionColors.TextSecondary,
    };

    private WebView? _web;
    private Task<NativeWebView> _attached = null!;
    private CoreWebView2? _core;

    /// <summary>Counts the loads, so what an earlier one still had under way changes nothing.</summary>
    private int _load;
    private ulong? _navigationId;
    private bool _disposed;

    public ServedWindowPage(IMcpEndpointSource listener, TimeProvider clock, ServedWindowHead head, ILogger log)
    {
        _listener = listener;
        _head = head;
        _log = log;
        _loads = new ServedWindowLoads(listener, clock);

        BackgroundColor = CaptionColors.Background;
        _layout.Add(_loading);
        Content = _layout;
        NewWebView();
    }

    /// <summary>Follows the listener and shows what it allows now. Called once, when the head knows
    /// the window by its key: the listener serves a page under no other as a browser's tab.</summary>
    public void Start()
    {
        _listener.Changed += OnListenerChanged;
        Look();
    }

    /// <summary>The page in the window reported what it shows. Safe on any thread.</summary>
    public void Reported() => MainThread.BeginInvokeOnMainThread(_loads.Reported);

    /// <summary>Lets go of the listener. The web view goes with the page's handler.</summary>
    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _load++;
        _listener.Changed -= OnListenerChanged;
    }

    // Raised on a pool thread.
    private void OnListenerChanged() => MainThread.BeginInvokeOnMainThread(Look);

    private void Look() => Take(_loads.Look);

    private void Take(Func<ServedWindowStep> decide)
    {
        if (_disposed) return;

        switch (decide())
        {
            case ServedWindowStep.Wait:
                _load++;
                _loading.IsVisible = true;
                _head.PageWent();
                Dispatcher.DispatchDelayed(_loads.WaitLeft, Look);
                break;
            case ServedWindowStep.Load when _loads.Port is { } port:
                _ = LoadAsync(port);
                break;
            case ServedWindowStep.ShowInProcess:
                LogShownInProcess(_log);
                Dispose();
                _head.ShowInProcess();
                break;
            case ServedWindowStep.Keep:
            default:
                break;
        }
    }

    private async Task LoadAsync(int port)
    {
        var load = ++_load;
        _navigationId = null;
        _loading.IsVisible = true;
        _head.PageWent();

        try
        {
            var core = await ReadyAsync();

            // Minted last, so a token is never left waiting for a web view that is still starting.
            if (load != _load || core is null || _head.Link(port) is not { } address) return;

            _navigation.Ask(address);
            core.Navigate(address.AbsoluteUri);
        }
        catch (Exception exception)
        {
            if (load != _load) return;

            LogWebViewFailed(_log, exception);
            Take(_loads.Failed);
        }
    }

    /// <summary>The web view once it can load; null when another replaced it meanwhile.</summary>
    private async Task<CoreWebView2?> ReadyAsync()
    {
        if (_core is not null) return _core;

        var web = _web;
        var native = await _attached;
        await native.EnsureCoreWebView2Async();
        if (!ReferenceEquals(web, _web)) return null;
        if (_core is not null) return _core;

        var core = native.CoreWebView2 ?? throw new InvalidOperationException("The web view did not start.");

        // As BlazorWebView sets its own, so the two kinds of window behave alike.
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        // MAUI's plain WebView writes the system theme into the profile every web view here shares.
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Auto;

        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.NavigationCompleted += OnNavigationCompleted;
        core.ProcessFailed += OnProcessFailed;
        return _core = core;
    }

    /// <summary>A fresh web view in place of the one there was, whose browser process may be gone.</summary>
    private void NewWebView()
    {
        if (_web is { } old)
        {
            _layout.Remove(old);
            try
            {
                old.Handler?.DisconnectHandler();
            }
            catch (Exception exception)
            {
                // Its process ended before it did; there is nothing left to close.
                LogWebViewFailed(_log, exception);
            }
        }

        var attached = new TaskCompletionSource<NativeWebView>();
        var web = new WebView();
        web.HandlerChanged += (_, _) =>
        {
            if (web.Handler?.PlatformView is not NativeWebView native) return;

            // Before anything loads: a web view is white until its first page is drawn.
            native.DefaultBackgroundColor = CaptionColors.ToWinUI(CaptionColors.Background);
            native.AllowDrop = true;
            if (attached.TrySetResult(native) || !ReferenceEquals(web, _web)) return;

            // MAUI gave the view another native control, which has loaded nothing.
            _core = null;
            _attached = Task.FromResult(native);
            MainThread.BeginInvokeOnMainThread(() => Take(_loads.Failed));
        };

        _core = null;
        _web = web;
        _attached = attached.Task;
        _layout.Insert(0, web);
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs args)
    {
        var address = args.Uri;
        var answer = _navigation.GoTo(address, args.IsRedirected);
        if (answer.Step == ServedNavigationStep.Follow)
        {
            _navigationId = args.NavigationId;
            return;
        }

        args.Cancel = true;
        CarryOut(answer, address);
    }

    private void OnNewWindowRequested(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        // Handled whatever the answer: a window WebView2 opens has no title bar and no key.
        args.Handled = true;
        CarryOut(_navigation.NewWindow(args.Uri), args.Uri);
    }

    /// <summary>Queued: a web view must not be told to load, or be replaced, inside its own event.</summary>
    private void CarryOut(ServedNavigation answer, string address) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_disposed) return;

        switch (answer)
        {
            case { Step: ServedNavigationStep.LoadAgain }:
                Take(_loads.LoadAgain);
                break;
            case { Step: ServedNavigationStep.LoadLink, Link: { } link }:
                _head.TurnTo(link);
                Take(_loads.LoadAgain);
                break;
            case { Step: ServedNavigationStep.OpenLink, Link: { } link }:
                _head.Open(link);
                break;
            case { Step: ServedNavigationStep.HandToSystem }:
                _ = HandToSystemAsync(address);
                break;
        }
    });

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        // While the window waits for the listener no load counts.
        if (args.NavigationId != _navigationId || _loads.Port is null) return;

        _navigationId = null;
        if (args.IsSuccess && args.HttpStatusCode < 400)
        {
            _loading.IsVisible = false;
            return;
        }

        LogLoadFailed(_log, args.WebErrorStatus, args.HttpStatusCode);
        var load = _load;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (load == _load) Take(_loads.Failed);
        });
    }

    private void OnProcessFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        var kind = args.ProcessFailedKind;
        if (kind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;

        LogProcessEnded(_log, kind);
        var web = _web;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_disposed || !ReferenceEquals(web, _web)) return;

            NewWebView();
            Take(_loads.Failed);
        });
    }

    private async Task HandToSystemAsync(string address)
    {
        try
        {
            if (!await WindowsLauncher.LaunchUriAsync(new Uri(address))) LogNotHandedOver(_log, null);
        }
        catch (Exception exception)
        {
            LogNotHandedOver(_log, exception);
        }
    }

    // No line here names an address: a page's own carries its token until it redirects.
    [LoggerMessage(Level = LogLevel.Warning, Message = "A window's served page did not load: {Error}, HTTP status {Status}.")]
    private static partial void LogLoadFailed(ILogger logger, CoreWebView2WebErrorStatus error, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The web view of a window's served page failed.")]
    private static partial void LogWebViewFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The web view process of a window's served page ended: {Kind}.")]
    private static partial void LogProcessEnded(ILogger logger, CoreWebView2ProcessFailedKind kind);

    [LoggerMessage(Level = LogLevel.Information, Message = "A window shows its surface in process: the listener did not serve its page.")]
    private static partial void LogShownInProcess(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system did not open a link from a window's served page.")]
    private static partial void LogNotHandedOver(ILogger logger, Exception? exception);
}
