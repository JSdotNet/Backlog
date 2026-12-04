using System.Collections.Frozen;
using System.Security.Claims;

using Backlog.SharedKernel.Mcp;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The three tools a grant holding <see cref="McpScopes.SessionsDispatch"/> — the app's Manager
/// grant — may call beyond its scopes (local ADR 0079 §2–§3): a project manager reads the
/// questions waiting on the person (<c>list_needs_you</c>), answers the ones its repository's
/// plan and chapters settle (<c>answer_question</c>), and queues a session request for a ready
/// entry (<c>start_session</c>). Each tool's own scope stays <see cref="McpScopes.HerdrMods"/>, so
/// the delivery, Question hook and Telemetry grants still cannot reach them.
/// <para>
/// ADR 0079 §2 gives a project manager a grant of its own, bound to its repository. Grants carry
/// no repository today, so the project manager runs its calls under the Manager grant and keeps
/// to its repository itself; the narrower grant is a later change.
/// </para>
/// </summary>
public static class McpManagerAccess
{
    /// <summary>The tools a Manager grant reaches beyond its scopes.</summary>
    public static IReadOnlySet<string> Tools { get; } = new[]
    {
        "list_needs_you", "answer_question", "start_session",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="user"/> may call <paramref name="toolName"/> on its
    /// <see cref="McpScopes.SessionsDispatch"/> scope alone: a caller that presented a grant
    /// token — never a static principal such as the <c>BACKLOG_MCP_TOKEN</c> escape hatch or the
    /// tokenless caller of local ADR 0059, which must not answer the person's questions — holding
    /// that scope, and the tool is one of <see cref="Tools"/>, spelled exactly. False says only
    /// that this list does not admit the call; the tool's own policy may still.</summary>
    public static bool Admits(ClaimsPrincipal? user, string? toolName) =>
        toolName is not null
        && Tools.Contains(toolName)
        && McpScopePolicies.CallerOf(user) is not null
        && !McpScopePolicies.IsUnauthenticated(user)
        && !string.Equals(user!.Identity?.AuthenticationType, McpScopePolicies.StaticAuthenticationType, StringComparison.Ordinal)
        && McpScopePolicies.ScopesOf(user).Contains(McpScopes.SessionsDispatch);
}
