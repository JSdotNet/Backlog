using Backlog.Desktop.UI.Devbook;
using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// <see cref="IDevbookDemoWindows"/> over the head's windows (local ADR 0043 §4): a demo's
/// New window opens the demo surface in another window, and that window takes the
/// demo's name. Built with no <see cref="IShellWindows"/> where the host opens none.
/// </summary>
/// <param name="windows">The head's windows, or null where it opens none.</param>
/// <param name="current">Which window this scope renders, or null where nothing says.</param>
public sealed class ShellDevbookDemoWindows(IShellWindows? windows, CurrentShellWindow? current) : IDevbookDemoWindows
{
    /// <inheritdoc />
    public bool CanOpen => windows is not null;

    /// <inheritdoc />
    public void Open(string repositoryAlias, string page, string demoPath, string? place)
    {
        // The Brain's alias is the empty one, so only null is refused.
        ArgumentNullException.ThrowIfNull(repositoryAlias);
        ArgumentException.ThrowIfNullOrWhiteSpace(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(demoPath);

        windows?.Open(DevbookDemoSurfaceQuery.SurfaceId, DevbookDemoSurfaceQuery.For(repositoryAlias, page, demoPath, place));
    }

    /// <inheritdoc />
    /// <remarks>Only where the head named this window: in the main window, or a tab no
    /// head names, the surface's own title stays.</remarks>
    public void SetTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (current?.Key is { } key) windows?.SetTitle(key, title);
    }
}
