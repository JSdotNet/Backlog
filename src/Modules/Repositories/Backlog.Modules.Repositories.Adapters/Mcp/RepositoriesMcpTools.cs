using Backlog.Infrastructure.Mcp;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Modules.Repositories.Adapters.Mcp;

/// <summary>
/// The Repositories context's MCP tool group, with the scope its one tool requires. Shipped from
/// its adapters (local ADR 0085 §8); the channel composes it into the catalog.
/// </summary>
public static class RepositoriesMcpTools
{
    /// <summary>Backlog's repositories: no flag gates them, so they are always listed.</summary>
    public static McpToolGroup Repositories { get; } = new(
        FeatureKey: null,
        typeof(RepositoryTools),
        [RepositoryTools.ListRepositoriesName]);

    /// <summary>The group and its scope: reading the repositories is the backlog's read
    /// (<c>work:read</c>, local ADR 0093 §11). It writes nothing, so it raises no notice.</summary>
    public static McpToolSet Tools { get; } = new(
        [Repositories],
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [RepositoryTools.ListRepositoriesName] = McpScopes.WorkRead,
        },
        new Dictionary<string, string>(StringComparer.Ordinal));
}
