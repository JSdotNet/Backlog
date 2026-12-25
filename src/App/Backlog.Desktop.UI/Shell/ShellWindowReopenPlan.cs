using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The remembered windows to reopen at start, and the ones to drop (local ADR 0098 §7).
/// A pure answer, so the head's window code only acts on it: what reopens is decided
/// where a test can reach it.
/// </summary>
/// <typeparam name="TWindow">The head's remembered window, read through the kernel's
/// <see cref="IRememberedSurfaceWindow"/>, so the plan hands back the head's own record.</typeparam>
/// <param name="Open">Every remembered window whose surface the catalog offers now, in
/// the order they were remembered, each with what it reopens on.</param>
/// <param name="Drop">The keys of the remembered windows to forget rather than try again
/// at every start: those whose surface the catalog no longer offers — its flag off, or its
/// module gone — and every one after the first of a surface with a single window.</param>
public sealed record ShellWindowReopenPlan<TWindow>(IReadOnlyList<ReopenedShellWindow<TWindow>> Open, IReadOnlyList<string> Drop)
    where TWindow : IRememberedSurfaceWindow;

/// <summary>A remembered window to reopen.</summary>
/// <param name="Window">The window as remembered: its key and its bounds.</param>
/// <param name="Request">What it reopens on, an older surface name read as the surface it
/// names now (<see cref="ISurfaceCatalog.Read"/>).</param>
public sealed record ReopenedShellWindow<TWindow>(TWindow Window, SurfaceRequest Request)
    where TWindow : IRememberedSurfaceWindow;

/// <summary>Plans a <see cref="ShellWindowReopenPlan{TWindow}"/>.</summary>
public static class ShellWindowReopenPlan
{
    /// <summary>Plans the reopen of <paramref name="remembered"/> against what
    /// <paramref name="catalog"/> offers.</summary>
    public static ShellWindowReopenPlan<TWindow> For<TWindow>(IEnumerable<TWindow> remembered, ISurfaceCatalog catalog)
        where TWindow : IRememberedSurfaceWindow
    {
        ArgumentNullException.ThrowIfNull(remembered);
        ArgumentNullException.ThrowIfNull(catalog);

        var open = new List<ReopenedShellWindow<TWindow>>();
        var drop = new List<string>();
        foreach (var window in remembered)
        {
            var request = catalog.Read(window.SurfaceId, window.Query);
            var reopens = catalog.TryGet(request.SurfaceId, out var surface)
                && !(surface.Window.Single && open.Any(earlier => earlier.Request.SurfaceId == surface.Id));

            if (reopens) open.Add(new ReopenedShellWindow<TWindow>(window, request));
            else drop.Add(window.Key);
        }

        return new ShellWindowReopenPlan<TWindow>(open, drop);
    }
}
