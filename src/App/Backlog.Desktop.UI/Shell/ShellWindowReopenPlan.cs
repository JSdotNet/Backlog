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
/// the order they were remembered, one under an older id included: it opens on what
/// <see cref="ISurfaceCatalog.Resolve"/> answers for it.</param>
/// <param name="Drop">The keys of the remembered windows whose surface the catalog no
/// longer offers — its flag off, or its module gone — which are forgotten rather than
/// tried again at every start.</param>
public sealed record ShellWindowReopenPlan<TWindow>(IReadOnlyList<TWindow> Open, IReadOnlyList<string> Drop)
    where TWindow : IRememberedSurfaceWindow;

/// <summary>Plans a <see cref="ShellWindowReopenPlan{TWindow}"/>.</summary>
public static class ShellWindowReopenPlan
{
    private static readonly IReadOnlyDictionary<string, string> NoQuery = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Plans the reopen of <paramref name="remembered"/> against what
    /// <paramref name="catalog"/> offers.</summary>
    public static ShellWindowReopenPlan<TWindow> For<TWindow>(IEnumerable<TWindow> remembered, ISurfaceCatalog catalog)
        where TWindow : IRememberedSurfaceWindow
    {
        ArgumentNullException.ThrowIfNull(remembered);
        ArgumentNullException.ThrowIfNull(catalog);

        var open = new List<TWindow>();
        var drop = new List<string>();
        foreach (var window in remembered)
        {
            var now = catalog.Resolve(window.SurfaceId, NoQuery);
            if (catalog.TryGet(now.SurfaceId, out _)) open.Add(window);
            else drop.Add(window.Key);
        }

        return new ShellWindowReopenPlan<TWindow>(open, drop);
    }
}
