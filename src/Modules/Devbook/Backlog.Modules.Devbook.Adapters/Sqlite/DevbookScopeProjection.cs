using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Devbook.Adapters.Sqlite;

/// <summary>
/// One scope's reading of the unprojected graph (local ADR 0089 §6): the folder's nodes, the
/// boundary nodes its outbound references reach, and the edges between them, restating
/// <c>projectScope</c> in <c>.devbook/_tools/devbook-meta/graph.mjs</c>, pinned by tests.
/// <list type="bullet">
/// <item>Membership is by <b>path</b>, not <see cref="DevbookNodeRow.Folder"/>.</item>
/// <item>Only an <b>outbound</b> reference pulls a boundary node in.</item>
/// <item>An edge needs both ends present <b>and its source in scope</b>.</item>
/// </list>
/// </summary>
public sealed record DevbookScopeProjection(
    string Scope,
    IReadOnlyList<DevbookNodeRow> Nodes,
    IReadOnlyList<DevbookEdgeRow> Edges)
{
    /// <summary>
    /// Projects the whole graph onto one scope. The repository scope
    /// (<see cref="DevbookDatabaseSchema.RepositoryScope"/>) keeps everything,
    /// which is what makes the whole-repository atlas a case of this rather than an
    /// exception to it.
    /// </summary>
    public static DevbookScopeProjection Project(
        string scope,
        IReadOnlyList<DevbookNodeRow> nodes,
        IReadOnlyList<DevbookEdgeRow> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        if (string.IsNullOrWhiteSpace(scope) || scope == DevbookDatabaseSchema.RepositoryScope)
        {
            return new DevbookScopeProjection(DevbookDatabaseSchema.RepositoryScope, nodes, edges);
        }

        var byId = new Dictionary<string, DevbookNodeRow>(StringComparer.Ordinal);
        var kept = new HashSet<string>(StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            byId[node.Id] = node;

            // Either layout's spelling on either side: the scope arrives as a
            // folder key (.tech) and the rows carry whatever the generator found
            // on disk (.devbook/tech/…).
            if (DevbookLayout.IsInFolder(node.Path, scope))
            {
                kept.Add(node.Id);
            }
        }

        var boundary = new Dictionary<string, DevbookNodeRow>(StringComparer.Ordinal);

        foreach (var edge in edges)
        {
            if (!kept.Contains(edge.Source) || kept.Contains(edge.Target)) continue;
            if (!byId.TryGetValue(edge.Target, out var target)) continue;

            boundary[target.Id] = target with { OutOfScope = true };
        }

        var projected = new List<DevbookNodeRow>(kept.Count + boundary.Count);
        foreach (var node in nodes)
        {
            if (kept.Contains(node.Id)) projected.Add(node);
        }

        projected.AddRange(boundary.Values);

        var available = projected.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        var projectedEdges = edges
            .Where(edge => kept.Contains(edge.Source) && available.Contains(edge.Target))
            .ToList();

        return new DevbookScopeProjection(scope, projected, projectedEdges);
    }
}
