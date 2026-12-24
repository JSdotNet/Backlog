namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// One switchable group of tools: the class the host registers with
/// <c>WithTools&lt;T&gt;()</c>, the feature key that decides whether its tools are listed at
/// all, and the names those tools carry on the wire. A group whose feature is off is absent
/// from <c>tools/list</c>, not present and refusing.
/// </summary>
/// <remarks>Decision: local ADR 0093 §7</remarks>
/// <param name="FeatureKey">The <c>IAppFeatureSettings</c> key, which two groups may share,
/// or null for a group no flag gates, which is always listed.</param>
/// <param name="ToolType">The attributed class. The host hands this to <c>WithTools</c>;
/// nothing here constructs it.</param>
/// <param name="ToolNames">The <c>tools/list</c> names, exactly as the
/// <c>[McpServerTool(Name = …)]</c> attributes spell them.</param>
public sealed record McpToolGroup(string? FeatureKey, Type ToolType, IReadOnlyList<string> ToolNames)
{
    /// <summary>
    /// Whether <see cref="ToolArguments"/> reads this group's arguments against the tool's
    /// own input schema before the SDK binds them. The delivery surface's group alone sets
    /// it: its callers are flows that lose a run's record when a call fails to bind.
    /// </summary>
    public bool PreparesArguments { get; init; }
}

/// <summary>
/// An argument that needs a scope beyond its tool's own (local ADR 0093 §11): <c>images</c>
/// on <c>notify</c> and <c>ask</c> needs <c>runs:write</c> (local ADR 0039 §8).
/// </summary>
/// <param name="Tool">The tool's wire name.</param>
/// <param name="Argument">The argument's name, as the schema spells it.</param>
/// <param name="Scope">The scope it needs as well as the tool's.</param>
public sealed record McpArgumentScope(string Tool, string Argument, string Scope);

/// <summary>
/// One module's MCP tool groups and what the channel needs to know about each tool: the
/// scope a grant must hold to call it (local ADR 0093 §11) and, for a tool that writes, the
/// notice that refreshes the pages it changes. Scopes are per tool, not per group: one
/// flag's group may hold reads and writes.
/// </summary>
/// <remarks>Decision: local ADR 0085 §8</remarks>
/// <param name="Groups">The module's groups, in the order a host should register them.</param>
/// <param name="Scopes">Every tool of <paramref name="Groups"/> and the scope it requires,
/// but a requester tool, which no scope serves.</param>
/// <param name="RefreshNotices">Every tool that writes, and the notice that brings the pages
/// it changes up to date — or the sentence that says none is raised yet.</param>
public sealed record McpToolSet(
    IReadOnlyList<McpToolGroup> Groups,
    IReadOnlyDictionary<string, string> Scopes,
    IReadOnlyDictionary<string, string> RefreshNotices)
{
    /// <summary>What a tool that opens a window and changes no data names as its notice.</summary>
    public const string NoDataNotice = "None: opens a window and changes no data";

    /// <summary>The arguments of this set's tools that need a scope beyond their tool's.</summary>
    public IReadOnlyList<McpArgumentScope> ArgumentScopes { get; init; } = [];

    /// <summary>The tools served under no scope that a requester may call
    /// (local ADR 0093 §12).</summary>
    public IReadOnlyList<string> RequesterTools { get; init; } = [];

    /// <summary>Each former tool name that still answers, and the tool of this set it runs: a
    /// caller written against the old name keeps working, while <c>tools/list</c> names the
    /// tool once.</summary>
    /// <remarks>Decision: local ADR 0085 §4</remarks>
    public IReadOnlyDictionary<string, string> FormerNames { get; init; } = new Dictionary<string, string>();
}
