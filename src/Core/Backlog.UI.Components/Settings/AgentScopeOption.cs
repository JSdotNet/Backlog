namespace Backlog.UI.Components.Settings;

/// <summary>
/// One scope an agent can be given, as <see cref="AgentScopeSwitches"/> draws it: its name, the
/// one line saying what it lets the agent do, and whether it is locked. The host owns the list;
/// which scopes exist is the MCP server's to say (local ADR 0093 §11).
/// </summary>
/// <param name="Name">The scope as a grant stores it, such as <c>work:read</c>.</param>
/// <param name="Description">One line on what it lets the agent do.</param>
/// <param name="Locked">Drawn disabled, as the grant holds it, so a boundary the person cannot
/// move here is visible rather than missing — <c>devbook:decide</c>, which no grant holds.</param>
public sealed record AgentScopeOption(string Name, string Description, bool Locked = false);

/// <summary>One switch flipped in <see cref="AgentScopeSwitches"/>: which scope, and whether
/// it is on now.</summary>
public readonly record struct AgentScopeChange(string Scope, bool On);
