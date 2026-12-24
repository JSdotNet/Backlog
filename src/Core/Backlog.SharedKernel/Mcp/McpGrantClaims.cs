using System.Security.Claims;

namespace Backlog.SharedKernel.Mcp;

/// <summary>
/// The fixed values of a grant token (local ADR 0093 §10): who issues it, who it is for, how
/// long it lives and the two claims it adds to the registered ones. The broker that mints a
/// token and the listener that validates it read them from here, so the two cannot disagree.
/// </summary>
public static class McpGrantClaims
{
    /// <summary>The <c>iss</c> of every grant token: the desktop app itself.</summary>
    public const string Issuer = "backlog-desktop";

    /// <summary>The <c>aud</c> of every grant token: the loopback MCP listener, and nothing
    /// else — the sync service's tokens name another audience.</summary>
    public const string Audience = "backlog-mcp-local";

    /// <summary>How long a token lives. Short, because the broker hands out another one on
    /// the next 401 without asking anybody.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    /// <summary>How long a delegated grant mints before its granter must renew it (local ADR
    /// 0093 §12). Each grant or renewal by the granter starts it again.</summary>
    public static readonly TimeSpan DelegationLifetime = TimeSpan.FromDays(7);

    /// <summary>The grant's scopes, space-separated, as RFC 8693 writes <c>scope</c>.</summary>
    public const string Scope = "scope";

    /// <summary>Who the principal is, for the audit log and a change set's caller: a grant as
    /// <c>name (id)</c>, a static caller by its own name. Here rather than in the host's
    /// policies, so a tool that names its caller reads the claim the host writes.</summary>
    public const string Caller = "backlog_mcp_caller";

    /// <summary>The repository a grant bound to one carries, as <c>owner/name</c> — a project
    /// manager's (local ADR 0094 §16) — read from the grant store when the token is validated and
    /// never from the token. Here, so a tool that acts for that repository's project manager reads
    /// the claim the host writes.</summary>
    public const string Repository = "backlog_repository";

    /// <summary>What a static caller's identity is authenticated as: never a grant, whatever
    /// claims it carries.</summary>
    public const string StaticAuthenticationType = "mcp-static";

    /// <summary>The repository <paramref name="user"/>'s grant is bound to — a project manager's
    /// (local ADR 0094 §16) — or null for a caller that is no grant bound to one.</summary>
    public static string? BoundRepositoryOf(ClaimsPrincipal? user) =>
        user?.Identity?.IsAuthenticated == true
        && !string.Equals(user.Identity.AuthenticationType, StaticAuthenticationType, StringComparison.Ordinal)
        && user.FindFirst(Repository)?.Value is { Length: > 0 } repository
        && repository.Trim() is { Length: > 0 } trimmed
            ? trimmed
            : null;

    /// <summary>The grant version the token was minted under.</summary>
    public const string Version = "ver";

    /// <summary>What every grant id starts with.</summary>
    public const string IdPrefix = "g_";
}
