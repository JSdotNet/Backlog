namespace Backlog.Infrastructure.Web;

/// <summary>The one rule for an address this project may be sent to, whether a
/// person typed it or a page advertised it: both end up fetched on the reader's
/// machine.</summary>
public static class WebAddresses
{
    /// <summary>The fetcher's URL for an address a person typed: a bare host or
    /// path gets <c>https://</c> in front, because that is what they meant.
    /// Throws <see cref="FormatException"/> for one that is not a web address.</summary>
    public static Uri Parse(string target)
    {
        ArgumentNullException.ThrowIfNull(target);

        var text = target.Contains("://", StringComparison.Ordinal) ? target : $"https://{target}";

        if (!Uri.TryCreate(text, UriKind.Absolute, out var url) || !IsFetchable(url))
        {
            throw new FormatException("not a web address");
        }

        return url;
    }

    /// <summary>Whether a URL is one the fetcher may be sent to: http or
    /// https, to a host with a dot in it. A <c>file:</c> link in a page's head
    /// must not read a file, and <c>localhost</c> is not a source.</summary>
    public static bool IsFetchable(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);

        return url.IsAbsoluteUri
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(url.Host)
            && url.Host.Contains('.', StringComparison.Ordinal);
    }
}
