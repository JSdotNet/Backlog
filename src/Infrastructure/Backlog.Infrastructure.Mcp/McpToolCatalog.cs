using System.Text.Json;

using Backlog.SharedKernel;

namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// Every tool a host serves, the groups they come in, the feature key each group answers
/// to and the scope each tool requires — composed from the modules' <see cref="McpToolSet"/>s
/// and this project's own (<see cref="ChannelMcpTools"/>). Both hosts ask the same instance.
/// </summary>
/// <remarks>
/// Decision: local ADR 0085 §8. The host passes the flags in, because the
/// check runs per <c>tools/list</c> request against that request scope's settings.
/// </remarks>
public sealed class McpToolCatalog
{
    private readonly Dictionary<string, string> _scopes = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _notices = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _formerNames = new(StringComparer.Ordinal);

    /// <summary>
    /// The catalog of <paramref name="sets"/>, with <see cref="ChannelMcpTools.Tools"/> after
    /// them. A tool name published twice, or given two scopes or two notices, is refused here
    /// rather than left for the SDK to list twice; so is a former name that is still published,
    /// is claimed twice, or stands for no published tool.
    /// </summary>
    public McpToolCatalog(IEnumerable<McpToolSet> sets)
    {
        ArgumentNullException.ThrowIfNull(sets);

        var all = sets.Append(ChannelMcpTools.Tools).Distinct().ToList();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in all.SelectMany(set => set.Groups).SelectMany(group => group.ToolNames))
        {
            if (!names.Add(name))
            {
                throw new ArgumentException($"The tool '{name}' is published by two groups.", nameof(sets));
            }
        }

        foreach (var (tool, scope) in all.SelectMany(set => set.Scopes))
        {
            if (!_scopes.TryAdd(tool, scope))
            {
                throw new ArgumentException($"The tool '{tool}' is given two scopes.", nameof(sets));
            }
        }

        foreach (var (tool, notice) in all.SelectMany(set => set.RefreshNotices))
        {
            if (!_notices.TryAdd(tool, notice))
            {
                throw new ArgumentException($"The tool '{tool}' is given two refresh notices.", nameof(sets));
            }
        }

        foreach (var (former, current) in all.SelectMany(set => set.FormerNames))
        {
            if (names.Contains(former) || !names.Contains(current) || !_formerNames.TryAdd(former, current))
            {
                throw new ArgumentException($"The former name '{former}' does not stand for one published tool.", nameof(sets));
            }
        }

        Groups = [.. all.SelectMany(set => set.Groups)];
        ToolNames = [.. Groups.SelectMany(group => group.ToolNames)];
        ArgumentScopes = [.. all.SelectMany(set => set.ArgumentScopes)];
        RequesterTools = new HashSet<string>(all.SelectMany(set => set.RequesterTools), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every group, in the order a host should register them.</summary>
    public IReadOnlyList<McpToolGroup> Groups { get; }

    /// <summary>Every tool name the catalog publishes. What a <c>tools/list</c> with every
    /// flag on has to come back with.</summary>
    public IReadOnlyList<string> ToolNames { get; }

    /// <summary>Every former name that still answers, and the published tool it runs. None is
    /// in <see cref="ToolNames"/>.</summary>
    public IReadOnlyDictionary<string, string> FormerNames => _formerNames;

    /// <summary>Every served tool and the scope it requires.</summary>
    public IReadOnlyDictionary<string, string> Scopes => _scopes;

    /// <summary>Every tool that writes, and the notice that refreshes the pages it changes.</summary>
    public IReadOnlyDictionary<string, string> RefreshNotices => _notices;

    /// <summary>The arguments that need a scope beyond their tool's, and the scope.</summary>
    public IReadOnlyList<McpArgumentScope> ArgumentScopes { get; }

    /// <summary>
    /// The tools served under no scope that a requester may call: <c>request_access</c>
    /// alone, because an agent that lacks a scope is the one that must ask for it (local ADR
    /// 0093 §12). Named beside the scopes, so a tool reaches no caller by being forgotten: one
    /// in neither still meets the fallback-deny.
    /// </summary>
    public IReadOnlySet<string> RequesterTools { get; }

    /// <summary>
    /// Whether a tool belongs in <c>tools/list</c> right now: the predicate behind both the
    /// list-tools filter and the call-tool filter, since a client with an older list still
    /// calls. A name the catalog does not publish is left alone, as the host may map other
    /// tools onto the same server.
    /// </summary>
    public bool IsExposed(string toolName, IAppFeatureSettings features) =>
        IsExposed(toolName, features, StringComparer.Ordinal);

    /// <summary>
    /// Whether a call to a tool may be dispatched right now — the same question as
    /// <see cref="IsExposed(string, IAppFeatureSettings)"/>, asked the way a refusal has to ask it.
    /// </summary>
    /// <remarks>
    /// Ignores case where the list filter is ordinal: <c>IsExposed</c> passes unknown names, so
    /// a loose dispatcher would let <c>list_ENTRIES</c> reach a tool behind a switched-off flag.
    /// </remarks>
    public bool IsCallable(string toolName, IAppFeatureSettings features) =>
        IsExposed(toolName, features, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The scope <paramref name="toolName"/> requires, or null for a tool this catalog does
    /// not name — which the call filter refuses rather than lets through. Matched without
    /// regard to case, for the reason <see cref="IsCallable"/> gives.
    /// </summary>
    public string? ScopeOf(string? toolName) =>
        toolName is not null && _scopes.TryGetValue(toolName, out var scope) ? scope : null;

    /// <summary>Whether <see cref="ToolArguments"/> prepares this tool's arguments: a tool of
    /// a group marked <see cref="McpToolGroup.PreparesArguments"/>.</summary>
    public bool PreparesArguments(string toolName) =>
        Groups.Any(group => group.PreparesArguments && group.ToolNames.Contains(toolName, StringComparer.Ordinal));

    /// <summary>
    /// The argument of a call to <paramref name="toolName"/> that needs a scope beyond
    /// <see cref="ScopeOf"/>, as the caller spelled it, and that scope; or null when its
    /// <paramref name="arguments"/> need none. An argument counts when it is present and is
    /// neither null nor an empty array, so a client that sends <c>images: []</c> is held to
    /// the tool's own scope, as one that leaves it out. Tool and argument are both matched
    /// without regard to case, which refuses too much rather than too little.
    /// </summary>
    public (string Argument, string Scope)? ArgumentScopeOf(string? toolName, IDictionary<string, JsonElement>? arguments)
    {
        if (toolName is null || arguments is null) return null;

        foreach (var (tool, argument, scope) in ArgumentScopes)
        {
            if (!string.Equals(tool, toolName, StringComparison.OrdinalIgnoreCase)) continue;

            foreach (var (name, value) in arguments)
            {
                if (string.Equals(name, argument, StringComparison.OrdinalIgnoreCase) && Carries(value)) return (name, scope);
            }
        }

        return null;

        static bool Carries(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => false,
            JsonValueKind.Array => value.GetArrayLength() > 0,
            _ => true,
        };
    }

    private bool IsExposed(string toolName, IAppFeatureSettings features, StringComparer comparer)
    {
        ArgumentNullException.ThrowIfNull(features);

        var group = Groups.FirstOrDefault(candidate => candidate.ToolNames.Contains(toolName, comparer));

        return group?.FeatureKey is not { } key || features.IsEnabled(key);
    }
}
