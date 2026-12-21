using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Backlog.Modules.DevPc.Adapters.Mcp;

/// <summary>What the guard in front of Dev PCs' MCP listener answers a request.</summary>
public enum DevPcsMcpVerdict
{
    /// <summary>Let the request through.</summary>
    Allowed,

    /// <summary>403: an <c>Origin</c> that is not loopback, or sent more than once. Not a
    /// credential the caller could supply and retry with.</summary>
    ForeignOrigin,

    /// <summary>401: no bearer token, a wrong one, or more than one <c>Authorization</c> header.</summary>
    NoToken
}

/// <summary>
/// The checks Backlog's listener makes (local ADR 0012 §1), made by Dev PCs' own (local ADR 0103 §6):
/// an <c>Origin</c> that is absent or loopback, then the bearer token this PC keeps, compared in fixed
/// time. Pure predicates over the header values the listener received, so a test asserts them
/// directly; the listener binds loopback alone and maps the verdict to a status code.
/// </summary>
public static class DevPcsMcpGuard
{
    private const string BearerScheme = "Bearer ";

    /// <summary>The checks in the order a refusal is cheapest. <paramref name="origins"/> and
    /// <paramref name="authorizations"/> are every value of the header the request carried; a header
    /// sent twice is refused, as honouring either copy would be choosing which caller to believe.
    /// <paramref name="token"/> null or empty is a harness that takes no token, which only the
    /// harness passes.</summary>
    public static DevPcsMcpVerdict Check(IReadOnlyList<string?> origins, IReadOnlyList<string?> authorizations, string? token)
    {
        ArgumentNullException.ThrowIfNull(origins);
        ArgumentNullException.ThrowIfNull(authorizations);

        if (origins.Count > 1 || !IsLoopbackOrigin(origins.Count == 0 ? null : origins[0]))
        {
            return DevPcsMcpVerdict.ForeignOrigin;
        }

        if (string.IsNullOrEmpty(token)) return DevPcsMcpVerdict.Allowed;

        return authorizations.Count == 1 && IsAuthorized(authorizations[0], token)
            ? DevPcsMcpVerdict.Allowed
            : DevPcsMcpVerdict.NoToken;
    }

    /// <summary>
    /// Whether an <c>Origin</c> is one the server answers: absent or blank (an MCP client is no
    /// browser), or an <c>http</c>/<c>https</c> origin of scheme, host and optional port alone whose
    /// host is <c>localhost</c> or a loopback address. A path, query, fragment or userinfo is refused,
    /// and a name is never resolved.
    /// </summary>
    /// <remarks>Parsed by hand, as Backlog's guard is, because <see cref="Uri"/> canonicalizes the
    /// host <c>loopback</c> into <c>localhost</c> and would let it pass.</remarks>
    public static bool IsLoopbackOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;

        var value = origin.Trim();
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
        if (authority.EndsWith('/')) authority = authority[..^1];
        if (authority.Length == 0 || authority.AsSpan().IndexOfAny("/\\?#@") >= 0) return false;

        string host;
        if (authority[0] == '[')
        {
            var close = authority.IndexOf(']', StringComparison.Ordinal);
            if (close < 0 || !IsPort(authority[(close + 1)..])) return false;

            host = authority[1..close];
        }
        else
        {
            var colon = authority.LastIndexOf(':');
            if (colon >= 0 && !IsPort(authority[colon..])) return false;

            host = colon < 0 ? authority : authority[..colon];
        }

        if (host.Length == 0) return false;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    /// <summary>Whether <paramref name="authorization"/> is <c>Bearer</c> and <paramref name="token"/>,
    /// the scheme in any case and the token byte for byte, compared in fixed time.</summary>
    public static bool IsAuthorized(string? authorization, string token)
    {
        if (string.IsNullOrEmpty(token) || authorization is null) return false;
        if (!authorization.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase)) return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(authorization[BearerScheme.Length..].Trim()),
            Encoding.UTF8.GetBytes(token));
    }

    private static bool IsPort(string remainder) =>
        remainder.Length == 0 || (remainder[0] == ':' && remainder.Length > 1 && remainder[1..].All(char.IsAsciiDigit));
}
