using Backlog.Desktop.UI.Devbook;
using Backlog.Desktop.UI.Devbook.Extensions;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.SharedKernel;
using Backlog.UI.Components.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Shell;

/// <summary>Where a jump asked of one window ended up.</summary>
public enum ShellWindowJump
{
    /// <summary>In the window it was pressed in, which shows it itself.</summary>
    Here,

    /// <summary>In another window. The one it was pressed in stays as it is.</summary>
    Elsewhere,

    /// <summary>Nowhere: a toast in the window it was pressed in says why.</summary>
    Refused,
}

/// <summary>
/// The jumps that leave the window they are pressed in: to a repository's devbook, to a surface
/// with one window, any out of such a window, and to Settings out of a popped-out one. The main
/// window and the popped-out ones both ask it first, so a caller asks its navigator and never
/// picks a window.
/// </summary>
/// <remarks>Decision: local ADR 0098 §5</remarks>
/// <param name="services">The window's own scope: its toasts are the ones that say a refusal.</param>
public sealed class ShellWindowJumps(IServiceProvider services)
{
    /// <summary>The test id of the toast for a repository or a Brain that is not available.</summary>
    public const string UnavailableTestId = "tasks-devbook-unavailable";

    /// <summary>The test id of the toast for a window that could not be opened.</summary>
    public const string OpenFailedTestId = "surface-window-open-failed";

    /// <summary>The test id of the toast for a jump to the main window that needs the reader to
    /// go there, or that no main window answered.</summary>
    public const string MainWindowTestId = "surface-window-main-window";

    private readonly ISurfaceCatalog _catalog = services.GetRequiredService<ISurfaceCatalog>();
    private readonly IShellWindows? _windows = services.GetService<IShellWindows>();
    private readonly MainWindowSurfaces? _mainWindow = services.GetService<MainWindowSurfaces>();
    private readonly DevbookScope? _devbook = services.GetService<DevbookScope>();
    private readonly IBrainFolderSource? _brain = services.GetService<IBrainFolderSource>();
    private readonly IShownRepositories? _repositories = services.GetService<IShownRepositories>();
    private readonly IToastChannel? _toasts = services.GetService<IToastChannel>();

    /// <summary>Follows <paramref name="asked"/>, pressed while its window showed
    /// <paramref name="from"/>; null for a request that came from outside the window.</summary>
    public async Task<ShellWindowJump> FollowAsync(SurfaceRequest asked, string? from)
    {
        ArgumentNullException.ThrowIfNull(asked);

        var request = _catalog.Read(asked.SurfaceId, asked.Query);
        if (request.SurfaceId == DevbookSurfaceQuery.SurfaceId) return await OpenDevbookAsync(request);
        if (request.SurfaceId == from) return ShellWindowJump.Here;
        if (request.SurfaceId == AtlasSurfaceRegistration.SurfaceId
            && _catalog.TryGet(request.SurfaceId, out var atlas)
            && (atlas.Window.Single || (from is not null && HasOneWindow(from))))
        {
            return await OpenAtlasAsync(atlas, from);
        }

        if (HasOneWindow(request.SurfaceId) || request.SurfaceId == BrainSurfaceRegistration.SurfaceId) return await OpenOneWindowAsync(request);
        if (from is null || !HasOneWindow(from)) return ShellWindowJump.Here;

        return await ShowInMainWindowAsync(request);
    }

    /// <summary>Shows <paramref name="request"/> in the main window and brings that window
    /// forward, or says that the reader has to go there.</summary>
    public Task<ShellWindowJump> ShowInMainWindowAsync(SurfaceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return AskMainWindowAsync(
            _mainWindow is { Attached: true },
            (main, waits) => main.ShowAsync(request, waits),
            shown: "Shown in the main window. Switch to it to see it.",
            refused: "The main window could not show this.");
    }

    /// <summary>Opens Settings in the main window at <paramref name="address"/>, relative to the
    /// app's base, and brings that window forward, or says that the reader has to go there.</summary>
    public Task<ShellWindowJump> ShowSettingsAsync(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return AskMainWindowAsync(
            _mainWindow is { PageAttached: true },
            (main, waits) => main.GoToAsync(address, waits),
            shown: "Settings opened in the main window. Switch to it to see it.",
            refused: "The main window could not open Settings.");
    }

    /// <param name="drawn">Whether the main window has drawn what <paramref name="ask"/> asks.</param>
    /// <param name="ask">Handed the main window, and whether it is on its way.</param>
    private async Task<ShellWindowJump> AskMainWindowAsync(bool drawn, Func<MainWindowSurfaces, bool, Task<bool>> ask, string shown, string refused)
    {
        var comesForward = _windows is { CanActivateMainWindow: true };

        // A main window started hidden draws its page only once it is shown.
        var activated = comesForward && _mainWindow is not null && !drawn;
        if (activated) _windows!.ActivateMainWindow();

        if (_mainWindow is null || !await ask(_mainWindow, comesForward))
        {
            _toasts?.Publish(ToastMessage.Warning(refused, MainWindowTestId));
            return ShellWindowJump.Refused;
        }

        if (!comesForward) _toasts?.Publish(ToastMessage.Info(shown, MainWindowTestId));
        else if (!activated) _windows!.ActivateMainWindow();

        return ShellWindowJump.Elsewhere;
    }

    private bool HasOneWindow(string surfaceId) => _catalog.TryGet(surfaceId, out var surface) && surface.Window.Single;

    /// <summary>Always one more window. One asked for with no repository asks for it itself.</summary>
    private async Task<ShellWindowJump> OpenDevbookAsync(SurfaceRequest request)
    {
        var chapter = request.Value(DevbookSurfaceQuery.Chapter) is { Length: > 0 } given ? given : null;
        var tab = chapter is null && request.Value(DevbookSurfaceQuery.Tab) is { Length: > 0 } asked ? asked : null;
        var named = request.Value(DevbookSurfaceQuery.Scope) is { Length: > 0 } scope ? scope : null;
        var alias = named is null ? null : _devbook?.ConfiguredAlias(named) ?? named;
        var consequence = chapter is null ? null : "this reference cannot be opened";
        var offered = _catalog.TryGet(DevbookSurfaceQuery.SurfaceId, out var devbook);

        // An unreadable registry says nothing about the name.
        if (offered && named is not null && _repositories is { IsReadable: true } registry && registry.AliasOf(named) is null)
        {
            return Unavailable($"No repository called {named} is configured", consequence);
        }

        if (!offered
            || (alias is not null && _devbook is { } reads && !HasSomethingToShow(reads, alias, chapter)))
        {
            return Unavailable(
                alias is null ? "The Devbook is not available here"
                : $"The Devbook of {alias} is not available here",
                consequence);
        }

        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        if (alias is not null) query[DevbookSurfaceQuery.Scope] = alias;
        if (chapter is not null) query[DevbookSurfaceQuery.Chapter] = chapter;
        if (tab is not null) query[DevbookSurfaceQuery.Tab] = tab;

        return Opened(devbook!, _windows is not null && await _windows.OpenAsync(devbook!.Id, query));
    }

    /// <summary>A chapter needs a folder to be in; without one, a repository still has the tabs
    /// other contexts supply for it.</summary>
    private static bool HasSomethingToShow(DevbookScope devbook, string alias, string? chapter) =>
        devbook.VisibleAreas(alias).Count > 0 || (chapter is null && devbook.SuppliedTabs(alias).Count > 0);

    private async Task<ShellWindowJump> OpenOneWindowAsync(SurfaceRequest request)
    {
        // A Brain with no folder is still shown: its window asks for one.
        var offered = _catalog.TryGet(request.SurfaceId, out var surface);
        if (request.SurfaceId == BrainSurfaceRegistration.SurfaceId
            && (!offered || _brain is null))
        {
            return Unavailable(
                "The Devbook is not available here",
                request.Value(DevbookSurfaceQuery.Chapter) is { Length: > 0 } ? "this Brain note cannot be opened" : "the Brain cannot be opened in it");
        }

        var keys = surface!.QueryKeys ?? [];
        var query = request.Query
            .Where(pair => keys.Contains(pair.Key, StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        return Opened(surface, _windows is not null && await _windows.FocusOrOpenAsync(surface.Id, query));
    }

    /// <summary>One Atlas for the presses in a window that has no scope chips, which opens on
    /// what that window shows, and for every press while the Atlas has one window, which draws
    /// the Brain. From the Brain an open Atlas turns to it, unless it draws nothing else. The
    /// header's own press still opens as many as asked.</summary>
    private async Task<ShellWindowJump> OpenAtlasAsync(ShellSurface atlas, string? from) =>
        Opened(atlas, _windows is not null && await _windows.FocusAnyOrOpenAsync(
            atlas.Id,
            atlas.Window.Single || from == BrainSurfaceRegistration.SurfaceId
                ? new Dictionary<string, string>(StringComparer.Ordinal) { [SurfaceWindowRoute.ScopeKey] = SurfaceWindowRoute.BrainScopeValue }
                : new Dictionary<string, string>(StringComparer.Ordinal),
            show: from == BrainSurfaceRegistration.SurfaceId && !atlas.Window.Single));

    private ShellWindowJump Opened(ShellSurface surface, bool opened)
    {
        if (opened) return ShellWindowJump.Elsewhere;

        _toasts?.Publish(ToastMessage.Error($"The {surface.Title} window could not be opened.", OpenFailedTestId));
        return ShellWindowJump.Refused;
    }

    private ShellWindowJump Unavailable(string what, string? consequence)
    {
        _toasts?.Publish(ToastMessage.Warning(consequence is null ? $"{what}." : $"{what}, so {consequence}.", UnavailableTestId));
        return ShellWindowJump.Refused;
    }
}
