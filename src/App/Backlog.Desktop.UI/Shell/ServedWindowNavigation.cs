using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>What the head does with an address a served page goes to (<see cref="ServedWindowNavigation"/>).</summary>
public enum ServedNavigationStep
{
    /// <summary>Let the page load it.</summary>
    Follow,

    /// <summary>Cancel, and load what the window shows again under a new token.</summary>
    LoadAgain,

    /// <summary>Cancel, and load <see cref="ServedNavigation.Link"/> in this window under a new token.</summary>
    LoadLink,

    /// <summary>Cancel, and open <see cref="ServedNavigation.Link"/> as a window of the head's.</summary>
    OpenLink,

    /// <summary>Cancel, and hand the address to the system.</summary>
    HandToSystem,

    /// <summary>Cancel, and do nothing more.</summary>
    Stop,
}

/// <summary>The answer for one address.</summary>
/// <param name="Step">What the head does.</param>
/// <param name="Link">The surface and query the address names, without the key that names a window;
/// null unless <paramref name="Step"/> loads or opens it.</param>
public sealed record ServedNavigation(ServedNavigationStep Step, SurfaceWindowLink? Link = null);

/// <summary>
/// Decides where a served page in one of the head's windows may go. The head only carries the
/// answer out.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10. Not thread-safe: asked on the window's own thread.</remarks>
/// <param name="hasWindowOfItsOwn">Whether a link names a surface with a single window, which no other
/// window turns into.</param>
public sealed class ServedWindowNavigation(Func<SurfaceWindowLink, bool> hasWindowOfItsOwn)
{
    // Schemes a web view shows by itself, which mean nothing to the system.
    private static readonly string[] WebViewSchemes = ["about", "blob", "data", "javascript"];

    private Uri? _asked;
    private Uri? _own;
    private int _port;

    /// <summary>The head is about to load <paramref name="address"/>, once.</summary>
    public void Ask(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        _asked = address;
        _port = address.Port;
    }

    /// <summary>The window's own page goes to <paramref name="address"/>.</summary>
    /// <param name="address">The address as the web view gives it.</param>
    /// <param name="redirected">Whether the server sent the page there.</param>
    /// <param name="reload">Whether the page is being reloaded, by the person or by itself.</param>
    public ServedNavigation GoTo(string address, bool redirected, bool reload)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var target)) return new(ServedNavigationStep.Stop);

        if (IsSame(target, _asked))
        {
            _own = target;
            _asked = null;
            return new(ServedNavigationStep.Follow);
        }

        // The listener takes the token out of the address the head asked for.
        if (redirected && _own is { } own && IsOnListener(target) && string.Equals(target.AbsolutePath, own.AbsolutePath, StringComparison.Ordinal))
        {
            _own = target;
            return new(ServedNavigationStep.Follow);
        }

        // A reload whatever its address: a link to a place in the page, "#note", resolves against the
        // document's base and leaves it on "/#note" without a navigation the head sees.
        return reload || IsSame(target, _own) ? new(ServedNavigationStep.LoadAgain) : Elsewhere(target, ServedNavigationStep.LoadLink);
    }

    /// <summary>The page asks for a window of its own on <paramref name="address"/>.</summary>
    public ServedNavigation NewWindow(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var target)
            ? Elsewhere(target, ServedNavigationStep.OpenLink)
            : new(ServedNavigationStep.Stop);

    private ServedNavigation Elsewhere(Uri target, ServedNavigationStep forWindow)
    {
        if (IsOnListener(target))
        {
            if (LinkOf(target) is not { } link) return new(ServedNavigationStep.Stop);

            return new(hasWindowOfItsOwn(link) ? ServedNavigationStep.OpenLink : forWindow, link);
        }

        return new(WebViewSchemes.Contains(target.Scheme, StringComparer.Ordinal) ? ServedNavigationStep.Stop : ServedNavigationStep.HandToSystem);
    }

    /// <summary>Under any loopback name: the listener answers them all.</summary>
    private bool IsOnListener(Uri target) =>
        string.Equals(target.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && target.IsLoopback && target.Port == _port;

    /// <summary>A <c>backlog://</c> link has the same path and query, so its reader reads this.</summary>
    private static SurfaceWindowLink? LinkOf(Uri target)
    {
        if (SurfaceLink.Parse(SurfaceLink.Scheme + ":/" + target.PathAndQuery) is not { } link) return null;

        return link with
        {
            Query = link.Query
                .Where(pair => !string.Equals(pair.Key, SurfaceLink.WindowQueryKey, StringComparison.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
        };
    }

    /// <summary>But for the fragment, which only scrolls the page.</summary>
    private static bool IsSame(Uri target, Uri? known) =>
        known is not null
        && Uri.Compare(target, known, UriComponents.HttpRequestUrl, UriFormat.UriEscaped, StringComparison.Ordinal) == 0;
}
