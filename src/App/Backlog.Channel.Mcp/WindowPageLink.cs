using System.Globalization;

using Backlog.SharedKernel;

using Microsoft.Extensions.Logging;

namespace Backlog.Channel.Mcp;

/// <summary>
/// The address the loopback listener serves a surface's page at, with a link token minted for that
/// address alone.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10. The address names <c>localhost</c>: the listener binds both
/// loopback addresses and sets the cookie under the link's name.</remarks>
public static partial class WindowPageLink
{
    /// <summary>The address of a page in a browser, which no window of the head's holds.</summary>
    /// <param name="tokens">The link tokens the listener redeems.</param>
    /// <param name="port">The port the listener is on.</param>
    /// <param name="surfaceId">The surface the page shows.</param>
    /// <param name="query">What it shows of it. A key the address keeps for itself is left out.</param>
    /// <param name="expires">When the token stops redeeming, for the caller's log.</param>
    public static Uri Mint(
        WindowLinkTokens tokens,
        int port,
        string surfaceId,
        IEnumerable<KeyValuePair<string, string>> query,
        out DateTimeOffset expires) =>
        Build(tokens, port, surfaceId, query, windowKey: null, out expires);

    /// <summary>The address of a page in the head's own window, which it names. One is minted for every
    /// load, and logged with its surface and its token's expiry, never the token.</summary>
    /// <param name="tokens">The link tokens the listener redeems.</param>
    /// <param name="port">The port the listener is on.</param>
    /// <param name="surfaceId">The surface the page shows.</param>
    /// <param name="query">What it shows of it. A key the address keeps for itself is left out.</param>
    /// <param name="windowKey">The key the head knows the window by.</param>
    /// <param name="log">Where the minted link is recorded (local ADR 0093 §11).</param>
    public static Uri MintForWindow(
        WindowLinkTokens tokens,
        int port,
        string surfaceId,
        IEnumerable<KeyValuePair<string, string>> query,
        string windowKey,
        ILogger log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(windowKey);
        ArgumentNullException.ThrowIfNull(log);

        var address = Build(tokens, port, surfaceId, query, windowKey, out var expires);
        LogWindowPageLinked(log, surfaceId, expires);
        return address;
    }

    private static Uri Build(
        WindowLinkTokens tokens,
        int port,
        string surfaceId,
        IEnumerable<KeyValuePair<string, string>> query,
        string? windowKey,
        out DateTimeOffset expires)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentException.ThrowIfNullOrWhiteSpace(surfaceId);
        ArgumentNullException.ThrowIfNull(query);

        var pairs = query.Where(pair => !IsReserved(pair.Key)).ToList();
        if (windowKey is not null) pairs.Add(new(SurfaceLink.WindowQueryKey, windowKey));
        pairs.Add(new(WindowLinkTokens.QueryKey, tokens.Mint(out expires)));

        return new Uri(
            "http://localhost:" + port.ToString(CultureInfo.InvariantCulture) + SurfaceLink.Path(surfaceId, pairs));
    }

    // The listener reads its query keys whatever their case.
    private static bool IsReserved(string key) =>
        string.Equals(key, WindowLinkTokens.QueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, SurfaceLink.WindowQueryKey, StringComparison.OrdinalIgnoreCase);

    [LoggerMessage(Level = LogLevel.Information, Message = "The app linked its own window to the page of {SurfaceId}; the link's token redeems until {Expires:o}.")]
    private static partial void LogWindowPageLinked(ILogger logger, string surfaceId, DateTimeOffset expires);
}
