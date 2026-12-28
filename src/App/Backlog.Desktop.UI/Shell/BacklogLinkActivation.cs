using Backlog.SharedKernel;

using Microsoft.Extensions.Logging;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What activating a <c>backlog://window/{surfaceId}?…</c> link does in the desktop app: a
/// window on the surface it names, through <see cref="IShellWindows"/>, with its query,
/// the main window shown first. <see cref="SurfaceLink.Open"/> shows the main window and
/// opens no other. A link that arrives before <see cref="Started"/> waits; one
/// naming a surface <see cref="ISurfaceCatalog"/> does not offer, or no window link, opens
/// nothing and logs a warning. A singleton, for the windows outlive every window's scope.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10</remarks>
public sealed partial class BacklogLinkActivation(IShellWindows windows, ISurfaceCatalog catalog, ILogger<BacklogLinkActivation> logger)
{
    private readonly object _gate = new();
    private readonly List<string?> _waiting = [];
    private bool _started;

    /// <summary>Opens the window <paramref name="link"/> asks for, or keeps it until
    /// <see cref="Started"/> when the app is not up yet.</summary>
    public void Activate(string? link)
    {
        lock (_gate)
        {
            if (!_started)
            {
                _waiting.Add(link);
                return;
            }
        }

        Open(link);
    }

    /// <summary>The main window is up: every link that waited opens, in the order it
    /// arrived. A second call opens nothing again.</summary>
    public void Started()
    {
        string?[] waiting;
        lock (_gate)
        {
            if (_started) return;

            _started = true;
            waiting = [.. _waiting];
            _waiting.Clear();
        }

        foreach (var link in waiting) Open(link);
    }

    private void Open(string? text)
    {
        if (SurfaceLink.IsOpen(text))
        {
            windows.ActivateMainWindow();
            return;
        }

        if (SurfaceLink.Parse(text) is not { } link)
        {
            LogNotAWindowLink(logger, text);
            return;
        }

        var request = catalog.Read(link.SurfaceId, link.Query);
        if (!catalog.TryGet(request.SurfaceId, out var surface))
        {
            LogUnknownSurface(logger, text, link.SurfaceId);
            return;
        }

        // The main window first, then the link's own: a main window hidden to the tray
        // comes back for a link as for a plain second launch (local ADR 0098 §8), and
        // the window the link asked for opens in front of it.
        windows.ActivateMainWindow();
        windows.Open(surface.Id, request.Query);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The activation {Link} is no backlog://window/ link; no window was opened.")]
    private static partial void LogNotAWindowLink(ILogger logger, string? link);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The link {Link} names the surface '{SurfaceId}', which this app does not offer; no window was opened.")]
    private static partial void LogUnknownSurface(ILogger logger, string? link, string surfaceId);
}
