using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Channel.Mcp;

/// <summary>
/// <see cref="ISurfaceWindowHost"/> for the desktop app (local ADR 0098 §10): a native
/// window is one more of the head's own windows, and a web link is the loopback
/// listener's page with a token minted for that link alone.
/// </summary>
/// <remarks>The link names <c>localhost</c>: the listener binds both loopback addresses and sets the cookie under the link's name.</remarks>
/// <param name="openWindow">Opens a surface in one more of the head's OS windows and answers whether
/// it was built: the shell's <c>IShellWindows.OpenAsync</c>. The listener's own windows are a browser's.</param>
/// <param name="tokens">The link tokens the listener redeems.</param>
/// <param name="listenerPort">The listener's port now, or null while it is not listening.</param>
/// <param name="log">Where every minted link is recorded (local ADR 0093 §11); none records nothing.</param>
public sealed partial class DesktopSurfaceWindowHost(
    Func<string, IReadOnlyDictionary<string, string>, Task<bool>> openWindow,
    WindowLinkTokens tokens,
    Func<int?> listenerPort,
    ILogger<DesktopSurfaceWindowHost>? log = null)
    : ISurfaceWindowHost
{
    private readonly ILogger _log = (ILogger?)log ?? NullLogger.Instance;

    /// <inheritdoc />
    /// <remarks>Awaits the head's answer, so a window that failed to build, or an app
    /// with nothing to open it in, reads as not opened.</remarks>
    public Task<bool> TryOpenWindowAsync(string surfaceId, IReadOnlyDictionary<string, string> query) =>
        openWindow(surfaceId, query);

    /// <inheritdoc />
    /// <remarks>No token is minted while the listener is not listening: a token for a
    /// page nothing serves would wait out its 10 minutes unredeemed. Each link minted is
    /// logged with its surface, its caller and its token's expiry; the token itself, and
    /// so the link, never reaches the log, which is a file read later.</remarks>
    public Uri? WebLink(string surfaceId, IReadOnlyDictionary<string, string> query, string caller)
    {
        if (listenerPort() is not { } port) return null;

        var token = tokens.Mint(out var expires);
        var tokenized = query
            .Where(pair => !string.Equals(pair.Key, WindowLinkTokens.QueryKey, StringComparison.Ordinal))
            .Append(new KeyValuePair<string, string>(WindowLinkTokens.QueryKey, token));

        LogWebLinkMinted(_log, surfaceId, caller, expires);

        return new Uri(
            "http://localhost:" + port.ToString(CultureInfo.InvariantCulture) + SurfaceLink.Path(surfaceId, tokenized));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "open_window minted a web link to {SurfaceId} for {Caller}; its token redeems until {Expires:o}.")]
    private static partial void LogWebLinkMinted(ILogger logger, string surfaceId, string caller, DateTimeOffset expires);
}
