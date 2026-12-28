using Backlog.Modules.Devbook.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;
using Backlog.UI.Components.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A repository's devbook as the Lobes atlas draws it, read from the graph in its
/// database and never from the Markdown, so an absent index says so (local ADR
/// 0089 §8).
/// </summary>
public sealed class DevbookAtlasService(IDevbookFolderSource source)
{
    public event Action? Changed
    {
        add => source.Changed += value;
        remove => source.Changed -= value;
    }

    /// <summary>
    /// One registered repository's devbook out of its database, as the Lobes
    /// atlas (<c>.devbook/domain/brain/features.md#lobes-atlas</c>) draws it
    /// beside the personal devbook that links into it — or its absence in words.
    /// A registered repository with no index yet is still a scope, unavailable,
    /// holding only the chapters the links name.
    /// </summary>
    /// <param name="alias">The repository alias as registered.</param>
    public DevbookLobesDevbookSource ReadLobesDevbook(string alias)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);

        try
        {
            using var database = DevbookDatabaseSource.TryOpen(source, alias);
            if (database is null) return DevbookLobesDevbookSource.Missing(alias, DevbookRetrieval.UnavailableMessage($"The {alias} devbook's map"));

            var roots = database.Outline(DevbookDatabaseSchema.RepositoryScope)
                .Where(row => row.IsRoot && row.Path.Length > 0)
                .Select(row => row.Path)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return new DevbookLobesDevbookSource(alias, true, null, SourceNodes(database.Nodes()), SourceEdges(database.Edges()), roots, IndexedAt(database));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            return DevbookLobesDevbookSource.Missing(alias, $"The {alias} devbook could not be read: {ex.Message}");
        }
    }

    /// <summary>When a database was built, as it records it; null when it
    /// recorded nothing readable.</summary>
    public static DateTimeOffset? IndexedAt(DevbookDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.GeneratedUtc == DateTime.MinValue ? null : new DateTimeOffset(DateTime.SpecifyKind(database.GeneratedUtc, DateTimeKind.Utc));
    }

    /// <summary>A devbook database's <c>node</c> rows as the atlas readers take them.</summary>
    public static List<DevbookAtlasSourceNode> SourceNodes(IEnumerable<DevbookNodeRow> rows) =>
        [.. rows.Select(node => new DevbookAtlasSourceNode(
            node.Id,
            node.Label ?? string.Empty,
            node.Folder ?? string.Empty,
            node.Type,
            node.Status ?? string.Empty,
            node.Path ?? string.Empty,
            node.OutOfScope))];

    /// <summary>A devbook database's <c>edge</c> rows as the atlas readers take them.</summary>
    public static List<DevbookAtlasSourceEdge> SourceEdges(IEnumerable<DevbookEdgeRow> rows) =>
        [.. rows.Select(edge => new DevbookAtlasSourceEdge(edge.Type, edge.Source, edge.Target))];
}

public sealed record DevbookAtlasNode(
    string Id,
    string Label,
    string Folder,
    string Kind,
    string Status,
    string ToneSlug,
    string Path,
    string Group,
    int GroupIndex,
    int Ordinal,
    int InDegree,
    int OutDegree,
    bool OutOfScope,
    DevbookAtlasRepositoryLink? RepositoryLink = null);

/// <summary>What a node for a repository chapter carries in the Brain atlas: the
/// link it stands for, written the way a note writes it, and whether this machine
/// can follow it.</summary>
/// <param name="Alias">The repository alias, as the first link to it wrote it.</param>
/// <param name="Raw">The link, scheme included — <c>repo:backlog/.devbook/…</c>.</param>
/// <param name="Resolved">Whether the alias is configured here and its devbook
/// shows the chapter's section.</param>
/// <param name="Problem">Why it cannot be followed, in words; null when it
/// can.</param>
public sealed record DevbookAtlasRepositoryLink(string Alias, string Raw, bool Resolved, string? Problem);

/// <param name="Source">The node the link is written on.</param>
/// <param name="Target">The node it points at.</param>
/// <param name="Kind">The edge type it was stored as.</param>
/// <param name="Label">Words drawn on the edge itself — the repository alias, on
/// a <c>repo:</c> link — or null for none.</param>
/// <param name="Dashed">Whether the edge is drawn dashed: a <c>repo:</c> link
/// this machine cannot follow.</param>
public sealed record DevbookAtlasEdge(string Source, string Target, string Kind, string? Label = null, bool Dashed = false);

public sealed record DevbookAtlasGraph(
    bool Available,
    string? Message,
    IReadOnlyList<DevbookAtlasNode> Nodes,
    IReadOnlyList<DevbookAtlasEdge> Edges)
{
    public static DevbookAtlasGraph Unavailable(string message) =>
        new(false, message, [], []);

    /// <summary>How many groups the nodes fall into — the clusters a reader sees.</summary>
    public int GroupCount => Nodes.Select(node => node.Group).Distinct(StringComparer.Ordinal).Count();
}

/// <summary>One node as a reader hands it over, from a row of <c>node</c>: what the
/// map draws with, not everything the graph carries.</summary>
public sealed record DevbookAtlasSourceNode(
    string Id,
    string Label,
    string Folder,
    string Type,
    string Status,
    string Path,
    bool OutOfScope);

/// <summary>One edge as a reader hands it over, before the atlas decides
/// whether it is drawn.</summary>
public sealed record DevbookAtlasSourceEdge(string Type, string Source, string Target, string? Label = null, bool Dashed = false);

/// <summary>
/// Draws an atlas from graph rows. Public, with the two source records, because
/// a devbook another context supplies draws its map through
/// <see cref="Read(IReadOnlyList{DevbookAtlasSourceNode}, IReadOnlyList{DevbookAtlasSourceEdge})"/>
/// once it has added nodes of its own (local ADR 0092 §8).
/// </summary>
public static class DevbookAtlasReader
{
    /// <summary>
    /// The edge kinds the atlas draws. <c>contains</c> is the hierarchy the clustering
    /// already shows; <c>implements</c> still
    /// parses but the devbook convention draws no edge for it.
    /// </summary>
    private static readonly string[] DrawnEdgeKinds = ["related", "depends-on", RepoLinkEdgeKind];

    /// <summary>The kind every <c>repo:</c> edge is drawn as in the Brain atlas,
    /// whether the note wrote the link in <c>related</c> or in prose.</summary>
    public const string RepoLinkEdgeKind = "repo-link";

    /// <summary>The kind a repository chapter's node is shown as.</summary>
    public const string RepositoryChapterKind = "repository chapter";

    /// <summary>What a repository chapter's folder is written as before it is
    /// shown, so the group it falls in is the alias as written rather than the
    /// alias titleised.</summary>
    private const string RepositoryFolderPrefix = "repo:";

    /// <summary>
    /// The atlas from graph rows, one cluster per folder. <paramref name="rawEdges"/>
    /// arrives unfiltered.
    /// </summary>
    public static DevbookAtlasGraph Read(
        IReadOnlyList<DevbookAtlasSourceNode> sourceNodes,
        IReadOnlyList<DevbookAtlasSourceEdge> rawEdges)
    {
        var entries = sourceNodes
            .Select(node => new Entry(
                node.Id,
                node.Label is { Length: > 0 } label ? label : node.Id,
                node.Folder,
                node.Type is { Length: > 0 } type ? type : "chapter",
                node.Status,
                node.Path,
                node.OutOfScope))
            .ToList();

        if (entries.Count == 0) return DevbookAtlasGraph.Unavailable("The devbook database names no documents yet.");

        var edges = DrawnEdges(rawEdges, entries);

        var inDegree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var outDegree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var edge in edges)
        {
            outDegree[edge.Source] = outDegree.GetValueOrDefault(edge.Source) + 1;
            inDegree[edge.Target] = inDegree.GetValueOrDefault(edge.Target) + 1;
        }

        var groupIndexes = entries
            .Select(entry => FolderTitle(entry.Folder))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(group => group, StringComparer.OrdinalIgnoreCase)
            .Select((group, index) => (group, index))
            .ToDictionary(pair => pair.group, pair => pair.index, StringComparer.Ordinal);

        var ordinals = new Dictionary<string, int>(StringComparer.Ordinal);
        var nodes = new List<DevbookAtlasNode>(entries.Count);

        foreach (var entry in entries)
        {
            var group = FolderTitle(entry.Folder);
            var ordinal = ordinals.GetValueOrDefault(group);
            ordinals[group] = ordinal + 1;

            var folder = DevbookFolders.FromPath(entry.Path.Length > 0 ? entry.Path : entry.Id);

            nodes.Add(new DevbookAtlasNode(
                entry.Id,
                entry.Label,
                group,
                entry.Type,
                entry.Status,
                // Each folder answers to its own status vocabulary: `proposed` is a real status
                // in .domain and no status at all in .ai, and one shared list would
                // have to be wrong about one of them.
                entry.Status.Length == 0 ? string.Empty : DevbookStatus.Vocabulary(folder).SlugFor(entry.Status),
                entry.Path,
                group,
                groupIndexes[group],
                ordinal,
                inDegree.GetValueOrDefault(entry.Id),
                outDegree.GetValueOrDefault(entry.Id),
                entry.OutOfScope));
        }

        return new DevbookAtlasGraph(true, null, nodes, edges);
    }

    private static List<DevbookAtlasEdge> DrawnEdges(IReadOnlyList<DevbookAtlasSourceEdge> items, List<Entry> entries)
    {
        // Matched ignoring case, and drawn with the node's own spelling: the
        // renderer joins an edge to its nodes by exact id, so a hand-written
        // reference differing only in case would otherwise be counted and never
        // drawn.
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries) known.TryAdd(entry.Id, entry.Id);
        var edges = new List<DevbookAtlasEdge>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var kind = item.Type;
            if (!DrawnEdgeKinds.Contains(kind, StringComparer.OrdinalIgnoreCase)) continue;

            var from = item.Source;
            var to = item.Target;
            if (from.Length == 0 || to.Length == 0) continue;

            // An edge to something the index does not describe cannot be drawn:
            // there is no second end to draw it to.
            if (!known.TryGetValue(from, out var source) || !known.TryGetValue(to, out var target)) continue;

            from = source;
            to = target;

            // One line per pair, whichever way round it was written and whatever
            // kind it is. `related` is written on both chapters, so a reciprocal
            // pair arrives twice; and two documents that both relate to and depend
            // on each other would otherwise be drawn twice, on top of themselves.
            // The map says "these two are connected" — which kind of connection it
            // is, is a fact about the pair rather than a second line.
            var pair = string.CompareOrdinal(from, to) <= 0 ? from + "|" + to : to + "|" + from;
            if (!seen.Add(pair)) continue;

            edges.Add(new DevbookAtlasEdge(from, to, kind, item.Label, item.Dashed));
        }

        return edges;
    }

    /// <summary>The index writes a folder as the bare word; a reader sees the
    /// section's own name.</summary>
    private static string FolderTitle(string? folder) => folder?.ToLowerInvariant() switch
    {
        // A repository chapter in the Brain atlas: the alias as the note wrote it.
        { } key when key.StartsWith(RepositoryFolderPrefix, StringComparison.Ordinal) => folder![RepositoryFolderPrefix.Length..],
        DevbookPaths.ArchitectureArea or DevbookPaths.ArchitectureFolder => "Architecture",
        "domain" => "Domain",
        "design" => "Design",
        "backlog" => "Backlog",
        "tech" => "Technology",
        // Spelt out because the fallback below would print it as "Ai".
        "ai" => "AI",
        null or "" => "Elsewhere",
        _ => Titleise(folder)
    };

    private static string Titleise(string value) =>
        string.Join(' ', value
            .Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    private sealed record Entry(
        string Id,
        string Label,
        string Folder,
        string Type,
        string Status,
        string Path,
        bool OutOfScope);
}
