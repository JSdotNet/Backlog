namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// One switchable group of tools: the class the host registers with
/// <c>WithTools&lt;T&gt;()</c>, the feature key that decides whether its tools are listed at
/// all, and the names those tools carry on the wire.
/// <para>
/// Local ADR 0012 §7 exposes tools "in groups, each behind one
/// <c>IAppFeatureSettings</c> check", and a group whose feature is off is <em>absent</em>
/// from <c>tools/list</c> rather than present and refusing. A group is therefore a tool
/// class — one <c>[McpServerToolType]</c> per switchable area. <b>A group of an area no
/// switch turns off carries no key</b> and is always listed. A key may still be read by two
/// groups — §7 asks for one check per group, not one group per key.
/// </para>
/// </summary>
/// <param name="FeatureKey">The <c>IAppFeatureSettings</c> key. One per group, per local ADR
/// 0012 §7 — or null for a group no flag gates, which is always listed.</param>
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
/// An argument that needs a scope beyond its tool's own (local ADR 0058 §4): <c>images</c>
/// on <c>notify</c> and <c>ask</c> needs <c>runs:write</c> (local ADR 0039 §8).
/// </summary>
/// <param name="Tool">The tool's wire name.</param>
/// <param name="Argument">The argument's name, as the schema spells it.</param>
/// <param name="Scope">The scope it needs as well as the tool's.</param>
public sealed record McpArgumentScope(string Tool, string Argument, string Scope);

/// <summary>
/// One module's MCP tool groups and what the channel needs to know about each tool: the
/// scope a grant must hold to call it (local ADR 0058 §4) and, for a tool that writes, the
/// notice that refreshes the pages it changes.
/// <para>
/// <b>Why a set per module.</b> Each tool group is one context's inbound surface, so it
/// ships from that context's <c>Backlog.Modules.&lt;Context&gt;.Adapters</c> project the way
/// its screens ship from its UI project (local ADR 0074 §2, ADR 0067). The MCP server is a
/// channel (local ADR 0073 §6): it composes the sets into one <see cref="McpToolCatalog"/>.
/// This project keeps the shape and the gating, and knows no context's tools.
/// </para>
/// <para>
/// <b>Scopes are per tool, not per group</b>, because a group is a flag's unit and a scope
/// is not: the tracker group holds reads and writes behind one switch, and §4 gives them two
/// scopes.
/// </para>
/// </summary>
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
    /// (local ADR 0058 §5).</summary>
    public IReadOnlyList<string> RequesterTools { get; init; } = [];
}
