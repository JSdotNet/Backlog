using System.Text.RegularExpressions;

namespace Backlog.Infrastructure.Web.Html;

/// <summary>What an event page's URL says on its own: the id a page is known
/// by, and whether it is an Eventbrite listing and which one.</summary>
public static partial class EventPageUrls
{
    /// <summary>A page's URL as an id: absolute, the host in lower case, no
    /// fragment, the path as written — a trailing slash kept, since
    /// <c>/events</c> and <c>/events/</c> can be two pages.</summary>
    public static string PageId(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);

        return url.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);
    }

    /// <summary>Whether a URL is on Eventbrite — <c>eventbrite.</c> anywhere in
    /// its host, for every country's domain. The one rule for which link the
    /// registration hop takes and which URL gives a listing id, so the two
    /// cannot come to disagree.</summary>
    public static bool IsEventbrite(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);

        return url.Host.Contains("eventbrite.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The listing number in an Eventbrite URL — the digits that end
    /// its <c>/e/&lt;slug&gt;-&lt;digits&gt;</c> path — or null for a URL that
    /// is not an Eventbrite listing.</summary>
    public static string? ListingIdOf(Uri? url)
    {
        if (url is null || !IsEventbrite(url)) return null;

        var match = EventbriteListing().Match(url.AbsolutePath);

        return match.Success ? match.Groups["id"].Value : null;
    }

    [GeneratedRegex(@"^/e/(?:[^/]*-)?(?<id>[0-9]+)/?$")]
    private static partial Regex EventbriteListing();
}
