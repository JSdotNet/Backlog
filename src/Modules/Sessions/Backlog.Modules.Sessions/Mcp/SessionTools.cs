using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sessions.Mcp;

/// <summary>
/// The name <see cref="ListSessions"/> publishes, and the rule its answer is held to.
/// </summary>
public static class SessionTools
{
    /// <summary>
    /// The log's completeness counts only what the reading dropped, never the rows a view
    /// removes (<c>.devbook/domain/sessions/domain.session-log.invariants.md#session-log</c>, local ADR
    /// 0079). The effect is the payload carrying the catalog's own
    /// <see cref="Contracts.AgentSessionCatalog.Discovered"/> and <see cref="Contracts.AgentSessionCatalog.Capped"/>
    /// whatever the repository filter kept; the Sessions pane reads them off the catalog the
    /// same way, before <see cref="Contracts.AgentSessionViews.Of"/> narrows its rows.
    /// </summary>
    public static readonly Effect CompletenessIgnoresTheView =
        Rule.Effect("sessions.session-log.completeness-ignores-the-view");

    internal const string ListSessions = global::Backlog.Modules.Sessions.ListSessions.Tool.Name;
}
