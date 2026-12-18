using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The two checks local ADR 0012 §1 puts in front of the desktop MCP listener:
/// an <c>Origin</c> that must be absent or loopback, and a bearer token that
/// must be a grant token the broker minted (local ADR 0058 §3). Pure predicates over the
/// single header value the listener resolved.
/// </summary>
/// <remarks>
/// Here, not in the MAUI head, because no test project can reference that head, and this
/// security surface must be asserted directly.
/// </remarks>
public static class McpLoopbackGuard
{
    /// <summary>The scheme, with its trailing space, exactly as RFC 6750 writes
    /// it.</summary>
    private const string BearerScheme = "Bearer ";

    /// <summary>
    /// Whether a request's <c>Origin</c> is one the server will answer: absent, empty or
    /// whitespace (a real MCP client is no browser), or an <c>http</c>/<c>https</c> origin of
    /// scheme, host and optional port alone (RFC 6454) whose host is loopback; the port is not
    /// looked at. A path, query, fragment or userinfo is refused; a name is never resolved.
    /// </summary>
    /// <remarks>
    /// Decision: local ADR 0012 §1. Parsed by hand, not through <see cref="Uri"/>, which
    /// canonicalizes the host <c>loopback</c> into <c>localhost</c> and would let it pass.
    /// </remarks>
    public static bool IsLoopbackOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;

        var value = origin.Trim();

        // Whitespace inside it is not something a serialization produces, and
        // neither is an empty scheme or an empty authority.
        if (value.Any(char.IsWhiteSpace)) return false;

        var separator = value.IndexOf("://", StringComparison.Ordinal);
        if (separator <= 0) return false;

        var scheme = value[..separator];

        if (!scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var authority = value[(separator + 3)..];

        if (authority.Length == 0) return false;

        // Everything an origin does not have. A trailing slash is the one
        // forgiving case: some clients send `http://localhost:3000/`, and the
        // empty path it names is the same origin.
        if (authority.EndsWith('/')) authority = authority[..^1];

        if (authority.AsSpan().IndexOfAny("/\\?#@") >= 0) return false;

        return IsLoopbackHost(authority);
    }

    /// <summary>
    /// Whether an origin's authority — its host and optional port — is loopback: the whole
    /// string <c>localhost</c> in any case (so no suffix or homograph passes), or a literal
    /// address the platform calls loopback. An IPv6 host's brackets are taken off first; they
    /// mark where the host ends.
    /// </summary>
    private static bool IsLoopbackHost(string authority)
    {
        string host;

        if (authority[0] == '[')
        {
            var close = authority.IndexOf(']', StringComparison.Ordinal);
            if (close < 0) return false;

            host = authority[1..close];

            if (!HasValidPort(authority[(close + 1)..])) return false;
        }
        else
        {
            var colon = authority.LastIndexOf(':');

            host = colon < 0 ? authority : authority[..colon];

            if (colon >= 0 && !HasValidPort(authority[colon..])) return false;
        }

        if (host.Length == 0) return false;

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    /// <summary>Whether what follows the host is nothing at all or a colon and
    /// digits. A bare colon, or anything else after one, is not a port and so not
    /// an origin.</summary>
    private static bool HasValidPort(string remainder) =>
        remainder.Length == 0
        || (remainder[0] == ':' && remainder.Length > 1 && remainder[1..].All(char.IsAsciiDigit));

    /// <summary>
    /// Whether the request presented the stored bearer token: the scheme matched
    /// case-insensitively (RFC 9110), the token byte for byte. An empty
    /// <paramref name="expected"/> means the escape hatch is off and is refused, never matched.
    /// </summary>
    /// <remarks>
    /// <see cref="CryptographicOperations.FixedTimeEquals"/>, never <c>==</c>: string equality
    /// leaks through timing which byte differed, a cheap attack over loopback.
    /// </remarks>
    public static bool IsAuthorized(string? authorization, string? expected)
    {
        if (string.IsNullOrEmpty(expected)) return false;
        if (authorization is null) return false;
        if (!authorization.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase)) return false;

        var presented = authorization[BearerScheme.Length..].Trim();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(presented),
            Encoding.UTF8.GetBytes(expected));
    }

    /// <summary>The MCP endpoint path.</summary>
    public const string McpPath = "/mcp";

    /// <summary>
    /// Whether the request presented the <c>BACKLOG_MCP_TOKEN</c> escape hatch's token —
    /// <see cref="McpCredential.Mcp"/> — or not. Compared through <see cref="IsAuthorized"/>, so
    /// fixed-time; with the escape hatch off <paramref name="environmentToken"/> is null and
    /// nothing matches. No token kept in <c>settings.json</c> is ever passed here: the shared
    /// token and the hook and telemetry tokens were retired (local ADR 0058, Phase 1).
    /// </summary>
    public static McpCredential Identify(string? authorization, string? environmentToken) =>
        IsAuthorized(authorization, environmentToken) ? McpCredential.Mcp : McpCredential.None;

    /// <summary>
    /// The bearer value of <paramref name="authorization"/> when it has the shape of a JWT —
    /// three base64url segments, the last of which may be empty — or null. The listener asks
    /// this only after <see cref="Identify"/> matched none of its static tokens, and hands what
    /// it returns to <see cref="McpGrantTokens.ValidateAsync"/>; a static token, which has no
    /// dot, is never parsed as a JWT.
    /// </summary>
    public static string? GrantTokenCandidate(string? authorization)
    {
        if (authorization is null) return null;
        if (!authorization.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase)) return null;

        var presented = authorization[BearerScheme.Length..].Trim();
        var segments = presented.Split('.');

        return segments.Length == 3 && segments[0].Length > 0 && segments[1].Length > 0 ? presented : null;
    }
}

/// <summary>Which of the listener's tokens a request presented. Beside the guard because
/// its predicates are the only thing that hands one out.</summary>
public enum McpCredential
{
    /// <summary>None of them, or no <c>Authorization</c> at all.</summary>
    None,

    /// <summary>The <c>BACKLOG_MCP_TOKEN</c> escape hatch's token, where a debug setting
    /// switched it on (local ADR 0058, Phase 1).</summary>
    Mcp,

    /// <summary>A grant token the broker minted (local ADR 0058 §3), validated by
    /// <see cref="McpGrantTokens"/> rather than by <see cref="McpLoopbackGuard.Identify"/>:
    /// it is checked only once the escape hatch's token did not match, so a static token
    /// is never parsed as a JWT and its fixed-time comparison stays as it was.</summary>
    Grant
}
