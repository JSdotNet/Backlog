namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// The grants the desktop app made in place of the shared MCP token, by id: what
/// <c>settings.json</c> records under <c>mcpServer.grants</c>. A grant id is a label, not a secret.
/// </summary>
/// <remarks>Decision: local ADR 0093 §10</remarks>
/// <param name="Delivery">"Backlog delivery": the delivery-flow scopes, for a repository's
/// <c>.mcp.json</c> registration and the user-scope one Settings › MCP server writes.</param>
/// <param name="QuestionHook">"Question hook": <c>notify:ask</c>, for the <c>ask-backlog</c> hook.</param>
/// <param name="Telemetry">"Telemetry": <c>telemetry:write</c>, for Claude Code's OpenTelemetry exporter
/// and the hook telemetry forwarder.</param>
/// <param name="Manager">"Manager": <c>sessions:dispatch</c>, <c>work:read</c> and <c>work:write</c>,
/// for the dispatch-sessions Manager alone; null until the next start makes it.</param>
/// <param name="HerdrMods">"Herdr mods": <c>herdr:mods</c>, for the herdr desktop app's mods alone;
/// null until the next start makes it.</param>
/// <param name="ProjectManagers">"Project manager · owner/name": one grant per registered repository,
/// for its project manager alone (local ADR 0094 §16), keyed by <c>owner/name</c>; null, or missing a
/// repository, until the next start makes it.</param>
public sealed record McpInstalledGrants(
    string Delivery,
    string QuestionHook,
    string Telemetry,
    string? Manager = null,
    string? HerdrMods = null,
    IReadOnlyDictionary<string, string>? ProjectManagers = null)
{
    /// <summary>The project manager grant recorded for <paramref name="repository"/>, matched
    /// without regard to case, or null.</summary>
    public string? ProjectManagerOf(string? repository) =>
        string.IsNullOrWhiteSpace(repository) || ProjectManagers is null
            ? null
            : ProjectManagers.FirstOrDefault(pair => string.Equals(pair.Key, repository.Trim(), StringComparison.OrdinalIgnoreCase)).Value;
}
