using System.Globalization;
using System.Text.RegularExpressions;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Markdown;

using Backlog.Modules.Devbook.Chapters;
using JSdotNet.Domain.Rules;
namespace Backlog.Modules.Devbook.Adapters.Sqlite.Building;

/// <summary>
/// The reference graph, as the devbook generator's <c>buildGraph</c> derives it
/// from the <c>meta</c> blocks: one node per file, one per heading that carries a
/// block, one per structural heading something cites, and one per reference that
/// points outside the devbook folders; <c>contains</c> edges down the heading
/// hierarchy, and one edge per <c>depends-on</c>, <c>feature-flag</c>,
/// <c>setting</c>, <c>related</c> and labelled <c>feeds</c> entry.
///
/// <para>Only what the database stores is ported. The generator also lints every
/// block and counts open review notes; neither reaches a column, and the lint is
/// the checker's to report (local ADR 0015). A reference that resolves to nothing
/// inside the devbook folders draws no edge, as there — reporting it is the
/// checker's job too.</para>
/// </summary>
internal static partial class DevbookGraphBuilder
{
    /// <summary>The scheme a link into a repository devbook starts with (local
    /// ADR 0027 §6).</summary>
    public const string RepoScheme = "repo:";

    /// <summary>The edge a <c>repo:</c> link draws in the prose of a corpus that
    /// reads cross-corpus links (<see cref="DevbookCorpusProfile.ReadsCrossCorpusLinks"/>).</summary>
    public const string RepoLinkEdge = "repo-link";

    /// <summary>Metadata field → the edge type a reference in it draws.</summary>
    private static readonly (string Field, string EdgeType)[] ReferenceFields =
    [
        ("depends-on", "depends-on"),
        ("feature-flag", "gated-by"),
        ("setting", "configured-by"),
        ("related", "related"),
        ("feeds", "feeds")
    ];

    /// <summary>
    /// The list fields <see cref="ApplyMeta"/> reads as chapter addresses: every reference
    /// field and <c>roadmap</c>, which <see cref="RoadmapDrawsNoEdge"/> keeps out. A roadmap
    /// contribution is a list of names like the others, so the rule is what tells it apart.
    /// </summary>
    private static readonly string[] AddressFields = [.. ReferenceFields.Select(reference => reference.Field), "roadmap"];

    /// <summary>A roadmap contribution names a roadmap item rather than addressing a chapter:
    /// it is kept on the node as an attribute and never becomes an edge (local ADR 0079).</summary>
    internal static readonly Guard<string> RoadmapDrawsNoEdge = Rule.Guard<string>(
        "devbook.planning-fields.roadmap-draws-no-edge",
        field => !string.Equals(field, "roadmap", StringComparison.Ordinal),
        field => $"'{field}' names roadmap items, not chapters, so it draws no edge.");

    /// <summary>A chapter's <c>effort</c> reads as an estimate only when it is a whole number of
    /// zero or more written in digits alone; anything else, a negative one included, is no
    /// estimate rather than zero (local ADR 0079).</summary>
    internal static readonly Guard<string> UnreadableEffortIsNoEstimate = Rule.Guard<string>(
        "devbook.planning-fields.unreadable-effort-is-no-estimate",
        effort => effort.Length > 0 && effort.All(char.IsAsciiDigit),
        effort => $"An effort of '{effort}' is not a whole number of zero or more, so it is no estimate.");

    public static DevbookGraph Build(string repositoryRoot, DevbookBuildLayout layout)
    {
        var nodes = new List<DevbookGraphNode>();
        var byId = new Dictionary<string, DevbookGraphNode>(StringComparer.Ordinal);
        var edges = new List<DevbookGraphEdge>();
        var headingIndex = new Dictionary<string, (DevbookGraphNode Node, string Parent)>(StringComparer.Ordinal);
        var documents = new List<DevbookC4Graph.Document>();

        void Add(DevbookGraphNode node)
        {
            nodes.Add(node);
            byId[node.Id] = node;
        }

        foreach (var folder in layout.Folders)
        {
            foreach (var relativePath in DevbookBuildFiles.Markdown(repositoryRoot, folder, skipGenerated: false, layout.Profile.ReadsCloudPlaceholders))
            {
                var folderKind = layout.FolderKindForPath(relativePath);
                var conventionFolder = layout.ConventionFolderForPath(relativePath);

                // A cloud-only file is a node by its name alone until it is
                // hydrated (DevbookBuildFiles.IsCloudOnly).
                var markdown = DevbookBuildFiles.ReadHydratedText(repositoryRoot, relativePath);
                var document = markdown is null ? new DevbookParsedDocument(null, null, []) : DevbookMarkdown.Parse(markdown, layout.Profile.BlockListFields);

                if (markdown is not null) documents.Add(new DevbookC4Graph.Document(relativePath, markdown, document.Chapters));

                var fileMeta = document.Chapters.FirstOrDefault(chapter => chapter.Level == 1)?.Meta;
                var fileNode = new DevbookGraphNode(relativePath, "file")
                {
                    Label = FileLabel(document.FileTitle ?? Path.GetFileNameWithoutExtension(relativePath), DevbookBuildLayout.ResolveType(conventionFolder, fileMeta)),
                    Folder = folderKind,
                    Path = relativePath
                };
                ApplyMeta(fileNode, fileMeta, conventionFolder);
                layout.Profile.ApplyNodeFields(new NodeFields(fileNode, fileMeta, repositoryRoot), folderKind);
                Add(fileNode);

                var ancestors = new List<(int Level, string Id)> { (1, relativePath) };

                // The node each heading's slice belongs to, for the Brain's prose
                // links: the heading itself when it is a chapter, else the
                // chapter it sits in, else the file.
                var owners = new List<(int Line, string Id)>();

                foreach (var chapter in document.Chapters)
                {
                    if (chapter.Level == 1)
                    {
                        owners.Add((chapter.Line, relativePath));
                        continue;
                    }

                    while (ancestors.Count > 0 && ancestors[^1].Level >= chapter.Level) ancestors.RemoveAt(ancestors.Count - 1);
                    var parentId = ancestors.Count > 0 ? ancestors[^1].Id : relativePath;
                    var id = $"{relativePath}#{chapter.Slug}";

                    // The first heading keeps an anchor; a later one that slugs
                    // the same is dropped, as GitHub would suffix it.
                    if (headingIndex.ContainsKey(id))
                    {
                        owners.Add((chapter.Line, parentId));
                        continue;
                    }

                    headingIndex[id] = (new DevbookGraphNode(id, "heading")
                    {
                        Label = chapter.Text,
                        Folder = folderKind,
                        Path = relativePath,
                        Slug = chapter.Slug,
                        Level = chapter.Level,
                        Line = chapter.Line
                    }, parentId);

                    if (chapter.Meta is null)
                    {
                        owners.Add((chapter.Line, parentId));
                        continue;
                    }

                    var node = new DevbookGraphNode(id, "chapter")
                    {
                        Label = chapter.Text,
                        Folder = folderKind,
                        Path = relativePath,
                        Slug = chapter.Slug,
                        Level = chapter.Level,
                        Line = chapter.Line
                    };
                    ApplyMeta(node, chapter.Meta, conventionFolder);
                    layout.Profile.ApplyNodeFields(new NodeFields(node, chapter.Meta, repositoryRoot), folder: null);
                    Add(node);
                    ancestors.Add((chapter.Level, id));
                    owners.Add((chapter.Line, id));

                    edges.Add(new DevbookGraphEdge($"contains:{parentId}->{id}", "contains", parentId, id));
                }

                if (layout.Profile.ReadsCrossCorpusLinks && markdown is not null) edges.AddRange(RepoLinkEdges(relativePath, markdown, owners));
            }
        }

        // The `tests` entries a journey's spec derives, once every chapter
        // exists and before a cited heading becomes a node, as graph.mjs
        // merges them: authored first, then derived, without repeats.
        foreach (var (requirement, entries) in DevbookScenarioTestEntries.Derive(repositoryRoot, layout, documents))
        {
            if (byId.TryGetValue(requirement, out var node)) AppendTests(node, entries);
        }

        // Resolved after every node exists, so a reference may point forward.
        // Iterates by index because a cited heading or an external target is
        // appended as it is found, exactly as the generator's Map iteration does.
        for (var index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            // In the order ApplyMeta read them, which is ReferenceFields' order.
            foreach (var (field, references) in node.References)
            {
                var edgeType = EdgeTypeOf(field);

                foreach (var reference in references)
                {
                    if (!byId.ContainsKey(reference))
                    {
                        if (headingIndex.TryGetValue(reference, out var heading))
                        {
                            Add(heading.Node);
                            edges.Add(new DevbookGraphEdge($"contains:{heading.Parent}->{reference}", "contains", heading.Parent, reference));
                        }
                        else if (layout.Profile.ReadsCrossCorpusLinks && reference.StartsWith(RepoScheme, StringComparison.Ordinal))
                        {
                            // A link into a repository devbook: nothing in this
                            // corpus's database can resolve it, so the edge is
                            // kept and its target is no node.
                        }
                        else
                        {
                            var targetPath = reference.Split('#')[0];
                            if (layout.FolderKindForPath(targetPath) is not null) continue;

                            Add(new DevbookGraphNode(reference, "external") { Label = reference, Path = targetPath });
                        }
                    }

                    edges.Add(new DevbookGraphEdge($"{edgeType}:{node.Id}->{reference}", edgeType, node.Id, reference));
                }
            }
        }

        // The C4 model last, against every node the chapters made (contract 33).
        var (c4Nodes, c4Edges) = DevbookC4Graph.Build(repositoryRoot, layout, documents, [.. nodes], byId);
        foreach (var node in c4Nodes) Add(node);
        edges.AddRange(c4Edges);

        return new DevbookGraph(nodes, edges);
    }

    /// <summary>The edge a reference field draws; a field outside <see cref="ReferenceFields"/>
    /// is reached only with <see cref="RoadmapDrawsNoEdge"/> knocked out, and draws its own name.</summary>
    private static string EdgeTypeOf(string field)
    {
        foreach (var (name, edgeType) in ReferenceFields)
        {
            if (string.Equals(name, field, StringComparison.Ordinal)) return edgeType;
        }

        return field;
    }

    internal static void ApplyMeta(DevbookGraphNode node, IReadOnlyDictionary<string, object?>? meta, string? folder)
    {
        if (meta is null) return;

        // Devbook contract 38: a node carries the `rating` a `tech/` or `ai/`
        // block states, and no `status` — not a declared one, not a folder's
        // resting one (graph.mjs). The `status` column holds that rating.
        node.Status = meta.GetValueOrDefault("rating") is { } rating ? Scalar(rating) : null;

        if (DevbookBuildLayout.ResolveType(folder, meta) is { } type) node.Kind = Scalar(type);
        if (meta.GetValueOrDefault("version") is { } version) node.Version = Scalar(version);
        if (meta.GetValueOrDefault("issue") is { } issue) node.Issue = Scalar(issue);
        if (meta.GetValueOrDefault("sync") is { } sync) node.Sync = Scalar(sync);

        if (meta.GetValueOrDefault("effort") is string effort
            && UnreadableEffortIsNoEstimate.Check(effort)
            && long.TryParse(effort, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            node.Effort = parsed;
        }

        foreach (var field in AddressFields)
        {
            if (!RoadmapDrawsNoEdge.Check(field)) continue;

            var references = DevbookMarkdown.AsList(meta.GetValueOrDefault(field));
            if (field == "feeds") references = [.. references.Select(FeedReference).OfType<string>()];
            if (references.Count > 0) node.References[field] = references;
        }

        // The list attributes the database keeps as rows, in the writer's order:
        // `feature-flag` and `roadmap` only when non-empty (the generator's
        // asList), `aliases` and `alternatives` whenever stated, then `tests`
        // only when non-empty — the test identifiers a requirement or invariant
        // is proved by, which the Domain view reads (local ADR 0047). These are
        // the authored entries; the `e2e:playwright` entries a `Proved by:`
        // pointer derives are appended by AppendTests once the corpus is read.
        if (node.References.TryGetValue("feature-flag", out var flags)) node.Attributes.Add(("feature-flag", flags));

        var roadmap = DevbookMarkdown.AsList(meta.GetValueOrDefault("roadmap"));
        if (roadmap.Count > 0) node.Attributes.Add(("roadmap", roadmap));

        foreach (var name in (string[])["aliases", "alternatives"])
        {
            if (meta.GetValueOrDefault(name) is { } value) node.Attributes.Add((name, DevbookMarkdown.AsList(value)));
        }

        var tests = DevbookMarkdown.AsList(meta.GetValueOrDefault("tests"));
        if (tests.Count > 0) node.Attributes.Add(("tests", tests));

        // An invariant's `rule` (devbook contract 41): the id of the code rule
        // that enforces it, after `tests` as the writer's list puts it.
        var rule = DevbookMarkdown.AsList(meta.GetValueOrDefault("rule"));
        if (rule.Count > 0) node.Attributes.Add(("rule", rule));

        // The workspace elements a block names: edges, drawn once the model is read.
        foreach (var field in DevbookC4Graph.Fields)
        {
            var entries = DevbookMarkdown.AsList(meta.GetValueOrDefault(field));
            if (entries.Count > 0) node.C4Fields[field] = entries;
        }
    }

    /// <summary>
    /// Merges derived <c>tests</c> entries into a node's, as the generator's
    /// <c>new Set([...authored, ...derived])</c> does: authored first, then
    /// derived, each value once; <paramref name="derived"/> already holds none
    /// twice. A node with no authored entries gets the row
    /// where <see cref="ApplyMeta"/> would have put it, after the other list
    /// attributes and before any a corpus profile adds.
    /// </summary>
    private static void AppendTests(DevbookGraphNode node, IReadOnlyList<string> derived)
    {
        var at = node.Attributes.FindIndex(attribute => attribute.Name == "tests");
        if (at >= 0)
        {
            node.Attributes[at] = ("tests", [.. node.Attributes[at].Values.Concat(derived).Distinct(StringComparer.Ordinal)]);
            return;
        }

        var after = node.Attributes.FindLastIndex(attribute => attribute.Name is "feature-flag" or "roadmap" or "aliases" or "alternatives");
        node.Attributes.Insert(after + 1, ("tests", derived));
    }

    /// <summary>
    /// One <c>repo-link</c> edge per <c>repo:</c> link in a chapter's prose, outside
    /// every fence, from the node whose slice holds it — the last heading at or
    /// above the line in <paramref name="owners"/>, or the file — once per source
    /// and target. <c>tools/devbook/brain.mjs</c>'s <c>repoLinkEdges</c> is the
    /// same walk.
    /// </summary>
    private static IEnumerable<DevbookGraphEdge> RepoLinkEdges(string relativePath, string markdown, List<(int Line, string Id)> owners)
    {
        var lines = DevbookMarkdown.Lines(markdown);
        var fenced = DevbookChapterText.FenceMask(lines);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var owner = 0;

        for (var index = 0; index < lines.Length; index++)
        {
            while (owner < owners.Count && owners[owner].Line <= index + 1) owner++;
            if (fenced[index]) continue;

            var source = owner == 0 ? relativePath : owners[owner - 1].Id;
            foreach (Match match in RepoLink().Matches(lines[index]))
            {
                var target = match.Groups[1].Value;
                var id = $"{RepoLinkEdge}:{source}->{target}";
                if (seen.Add(id)) yield return new DevbookGraphEdge(id, RepoLinkEdge, source, target);
            }
        }
    }

    [GeneratedRegex(@"\]\(\s*<?(repo:[^\s)>]+)>?")]
    private static partial Regex RepoLink();

    /// <summary>
    /// The reference one <c>feeds</c> entry, <c>"&lt;path&gt;#&lt;anchor&gt;: &lt;label&gt;"</c>,
    /// draws its edge to: the part before the first <c>": "</c>, or <c>null</c> when
    /// the entry has no label, an empty reference, or whitespace inside the
    /// reference — the generator's <c>parseFeed</c>, which draws no edge for such
    /// an entry and leaves it to the lint. The label rides on the generator's edge
    /// and reaches no column. Whitespace is JavaScript's <c>trim</c> and <c>\s</c>,
    /// not .NET's, as everywhere in <see cref="DevbookMarkdown"/>.
    /// </summary>
    private static string? FeedReference(string entry)
    {
        var at = entry.IndexOf(": ", StringComparison.Ordinal);
        if (at <= 0) return null;

        var reference = DevbookMarkdown.JsTrim(entry[..at]);
        var label = DevbookMarkdown.JsTrim(entry[(at + 2)..]);
        if (reference.Length == 0 || label.Length == 0 || reference.Any(DevbookMarkdown.IsJsWhitespace)) return null;

        return reference;
    }

    /// <summary>A file's label: its title, and its type in parentheses when the
    /// title does not already say it.</summary>
    private static string FileLabel(string title, object? type)
    {
        if (type is null) return title;
        var text = Scalar(type);
        return type is string && HeadingAnchor.Of(title) == text ? title : $"{title} ({text})";
    }

    /// <summary>A value as JavaScript's <c>String(value)</c> writes it: a list
    /// joins with commas.</summary>
    private static string Scalar(object value) =>
        value is IReadOnlyList<string> list ? string.Join(',', list) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>The face of one node and its block a corpus profile adds its
    /// fields through.</summary>
    private sealed class NodeFields(DevbookGraphNode node, IReadOnlyDictionary<string, object?>? meta, string root) : IDevbookNodeFields
    {
        public bool IsFile => node.Type == "file";

        public string? Path => node.Path;

        public string? Root => root;

        public bool Has(string field) => meta?.GetValueOrDefault(field) is not null;

        public string? Scalar(string field) =>
            meta?.GetValueOrDefault(field) is { } value ? DevbookGraphBuilder.Scalar(value) : null;

        public IReadOnlyList<string> List(string field) => DevbookMarkdown.AsList(meta?.GetValueOrDefault(field));

        public void AddAttribute(string name, IReadOnlyList<string> values)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(values);

            node.Attributes.Add((name, values));
        }
    }
}

internal sealed record DevbookGraph(IReadOnlyList<DevbookGraphNode> Nodes, IReadOnlyList<DevbookGraphEdge> Edges);

internal sealed class DevbookGraphNode(string id, string type)
{
    public string Id { get; } = id;
    public string Type { get; } = type;
    public string? Label { get; init; }
    public string? Folder { get; init; }
    public string? Path { get; init; }
    public string? Slug { get; init; }
    public int? Level { get; init; }
    public int? Line { get; init; }
    public string? Status { get; set; }
    public long? Effort { get; set; }
    public string? Kind { get; set; }
    public string? Version { get; set; }
    public string? Issue { get; set; }

    /// <summary>The <c>sync</c> direction the block states, as written.</summary>
    public string? Sync { get; set; }

    /// <summary>Reference fields, by field name, in the order they were written.</summary>
    public Dictionary<string, IReadOnlyList<string>> References { get; } = new(StringComparer.Ordinal);

    /// <summary>The <c>node_attribute</c> rows, one list per attribute name.</summary>
    public List<(string Name, IReadOnlyList<string> Values)> Attributes { get; } = [];

    /// <summary>The <c>c4</c> and <c>c4-touches</c> entries, as written: no row of
    /// their own, the source of an edge each to the element they name.</summary>
    public Dictionary<string, IReadOnlyList<string>> C4Fields { get; } = new(StringComparer.Ordinal);
}

internal sealed record DevbookGraphEdge(string Id, string Type, string Source, string Target);
