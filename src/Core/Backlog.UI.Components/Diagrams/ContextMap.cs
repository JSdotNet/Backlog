using System.Text.RegularExpressions;

using Backlog.SharedKernel.C4;
using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Devbook;
using Backlog.UI.Components.Markdown;

namespace Backlog.UI.Components.Diagrams;

/// <summary>One bounded context of a context map (local ADR 0047).</summary>
/// <param name="Id">The context's node id in the map's Mermaid fence — <c>DevPc</c>
/// for <c>DevPc[Dev PC Management]</c> — which the lines name it by.</param>
/// <param name="Name">The node's label: <c>Dev PC Management</c>.</param>
/// <param name="Kind">The Subdomain landscape table's type in lower case —
/// <c>core</c>, <c>supporting</c>, <c>generic</c> — or <c>supporting</c> when the
/// table does not list the context.</param>
/// <param name="Why">The landscape table's "Why" cell as plain text, or the empty
/// string.</param>
/// <param name="Slug">The context's folder under the domain folder, or
/// <see langword="null"/> when no folder is named for it.</param>
public sealed record ContextMapContext(string Id, string Name, string Kind, string Why, string? Slug)
{
    /// <summary>Whether the landscape table calls the context Core.</summary>
    public bool IsCore => string.Equals(Kind, "core", StringComparison.Ordinal);

    /// <summary>Whether the map names the folder a composition rather than a context
    /// (local ADR 0073 §6): its <see cref="Kind"/> is <c>composition</c>, it is counted
    /// among neither the core nor the supporting contexts, and it has no subdomain type.</summary>
    public bool IsComposition => string.Equals(Kind, ContextMaps.CompositionKind, StringComparison.Ordinal);

    /// <summary>Whether the map names the context, in its landscape table or its
    /// fence. False for a context folder it names nowhere, whose
    /// <see cref="Kind"/> is then the default rather than anything a chapter says.</summary>
    public bool Named { get; init; } = true;
}

/// <summary>One line of the map: every Mermaid edge between the same two contexts,
/// drawn once.</summary>
/// <param name="From">The id of the context the pair's first edge leaves from.</param>
/// <param name="To">The id of the context it points at.</param>
/// <param name="BothWays">Whether the pair points both ways: a <c>&lt;--&gt;</c>
/// edge, or one edge each way.</param>
/// <param name="Built">False when every edge of the pair is drawn <c>-.-&gt;</c>,
/// which the map's authors use for a relation that is named and not built.</param>
/// <param name="Wording">The "Why" cell of the matching row in the source context's
/// dependency tables, or the empty string when no row names the other context.</param>
public sealed record ContextMapLine(string From, string To, bool BothWays, bool Built, string Wording)
{
    /// <summary>The DDD pattern a workspace relationship's description opens with —
    /// <c>Customer/Supplier</c>, <c>ACL</c> — or the empty string. A line read from
    /// <c>context-map.md</c> keeps none.</summary>
    public string Pattern { get; init; } = string.Empty;

    /// <summary>Whether the line touches the context <paramref name="id"/>.</summary>
    public bool Touches(string id) =>
        string.Equals(From, id, StringComparison.Ordinal) || string.Equals(To, id, StringComparison.Ordinal);
}

/// <summary>One name a published-languages row gives its contract, short: an
/// event or type as the map spells it, or a term in words — never a devbook path.</summary>
/// <param name="Name">The name: <c>ItemCaptured</c>, <c>Roadmap Item</c>, <c>The replica protocol</c>.</param>
/// <param name="IsCode">Whether the name is an identifier — an event or type
/// written in PascalCase — and so shows as code.</param>
/// <param name="Reference">The devbook path the row gives for it, which the name
/// opens, or <see langword="null"/>.</param>
public sealed record ContextMapContractName(string Name, bool IsCode, string? Reference);

/// <summary>One row of the published-languages table.</summary>
/// <param name="Owner">The contract owner, as plain text.</param>
/// <param name="Names">The contract's names, in the order the cell writes them.</param>
/// <param name="UsedBy">The contexts that conform to it, as plain text.</param>
public sealed record ContextMapContract(string Owner, IReadOnlyList<ContextMapContractName> Names, string UsedBy);

/// <summary>One strategic rule: a top-level bullet of the chapter.</summary>
/// <param name="Title">Its first sentence, without the full stop or colon that ends
/// it, as markdown.</param>
/// <param name="Body">The rest of the bullet, as markdown, or the empty string.</param>
public sealed record ContextMapRule(string Title, string Body);

/// <summary>A context's dependency tables, as the host found them, which a line's
/// wording is read from.</summary>
/// <param name="Slug">The context's folder: <c>tasks</c>.</param>
/// <param name="Name">The context's name as its folder's <c>context.md</c> heads it.</param>
/// <param name="Dependencies">The markdown holding its dependency tables —
/// <c>dependencies.md</c>, or <c>context.md</c>'s <c>## Dependencies</c> chapter — or
/// <see langword="null"/>.</param>
/// <param name="Path">That markdown's repository path, which the tables' links
/// resolve against.</param>
public sealed record ContextMapSource(string Slug, string Name, string? Dependencies, string Path);

/// <summary>The C4 element a context's <c>context.md</c> names in <c>c4</c>
/// (devbook contract 39): where the context lives in the workspace.</summary>
/// <param name="Slug">The context's folder: <c>work</c>.</param>
/// <param name="ElementId">The element's identifier as the workspace spells it:
/// <c>backlog.desktop.work</c>.</param>
public sealed record ContextMapElement(string Slug, string ElementId);

/// <summary>
/// The context map as the Domain view's Context map page reads it (local ADR 0047):
/// from the C4 workspace (<see cref="ContextMaps.FromWorkspace"/>, devbook contract
/// 39), each line keeping the DDD pattern its relationship names; or, when a
/// repository still below contract 39 keeps one, from its <c>context-map.md</c>
/// (<see cref="ContextMaps.Read"/>): the contexts of its Mermaid
/// fence, classified by the Subdomain landscape table, the lines between them, and the
/// published-languages and strategic-rules chapters as written, with no pattern name
/// from an edge label kept.
/// </summary>
/// <param name="Contexts">Every context in reading order: the Subdomain landscape
/// table's rows as written, then each node of the fence the table does not list —
/// with a table, only one a domain folder holds; any other node, the composition
/// root among them, is no context, and its lines are not read — then each
/// context folder neither names, as a supporting context with no line. A folder
/// the map names a composition is listed with <c>composition</c> as its kind.</param>
/// <param name="Lines">One per pair of contexts, in the order the pair's first edge
/// is written.</param>
/// <param name="Languages">The published-languages chapter's body, or the empty string.</param>
/// <param name="Rules">The strategic-rules chapter's body, or the empty string.</param>
public sealed record ContextMap(
    IReadOnlyList<ContextMapContext> Contexts,
    IReadOnlyList<ContextMapLine> Lines,
    string Languages,
    string Rules)
{
    public static ContextMap Empty { get; } = new([], [], string.Empty, string.Empty);

    /// <summary>The map's title: its file's <c>#</c> heading, or the empty string.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The published-languages table's rows, each contract named short;
    /// empty when the chapter holds no table, and List then shows it as written.</summary>
    public IReadOnlyList<ContextMapContract> Contracts { get; init; } = [];

    /// <summary>The published-languages chapter's heading as written, or the empty string.</summary>
    public string LanguagesTitle { get; init; } = string.Empty;

    /// <summary>The table's owner, contract and used-by column headings as
    /// written; empty when <see cref="Contracts"/> is.</summary>
    public IReadOnlyList<string> ContractColumns { get; init; } = [];

    /// <summary>The strategic rules, one per top-level bullet; empty when the
    /// chapter is not a plain bullet list, and List then shows it as written.</summary>
    public IReadOnlyList<ContextMapRule> RuleCards { get; init; } = [];

    /// <summary>Whether the map names no context at all.</summary>
    public bool IsEmpty => Contexts.Count == 0;

    /// <summary>How many of <see cref="Contexts"/> are parts of the product: every
    /// one but a composition.</summary>
    public int PartCount => Contexts.Count(c => !c.IsComposition);

    /// <summary>How many lines touch the context <paramref name="id"/>.</summary>
    public int LinesTouching(string id) => Lines.Count(line => line.Touches(id));

    /// <summary>The context whose id is <paramref name="id"/>, or null.</summary>
    public ContextMapContext? Context(string id) =>
        Contexts.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    /// <summary>Whether both ends of <paramref name="line"/> are core contexts.</summary>
    public bool IsCoreLine(ContextMapLine line) =>
        Context(line.From)?.IsCore == true && Context(line.To)?.IsCore == true;

    /// <summary>The line's tooltip and accessible name: who meets whom, in plain
    /// words, then the dependency table's reason.</summary>
    public string Describe(ContextMapLine line)
    {
        var from = Context(line.From)?.Name ?? line.From;
        var to = Context(line.To)?.Name ?? line.To;
        var who = line.BothWays ? $"{from} and {to}" : $"{from} to {to}";
        if (line.Pattern.Length > 0) who += $" ({line.Pattern})";
        if (!line.Built) who += " (not built yet)";
        return line.Wording.Length == 0 ? who : $"{who}: {line.Wording}";
    }
}

/// <summary>Reads <see cref="ContextMap"/> out of the C4 workspace
/// (<see cref="FromWorkspace"/>), or out of the <c>context-map.md</c> a repository
/// still below devbook contract 39 keeps (<see cref="Read"/>).</summary>
public static partial class ContextMaps
{
    /// <summary>The map <paramref name="markdown"/> writes. <paramref name="sources"/>
    /// are the domain folder's contexts with their dependency tables: they name each
    /// card's folder and every line's wording.</summary>
    public static ContextMap Read(string? markdown, IReadOnlyList<ContextMapSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (string.IsNullOrWhiteSpace(markdown)) return ContextMap.Empty;

        var chapters = MarkdownChapters.Split(markdown);
        var landscape = Landscape(Chapter(chapters, "subdomain landscape"));
        var mermaid = MermaidFence(Chapter(chapters, "context map") ?? markdown);
        var (nodes, edges) = Graph(mermaid);

        // A part the map names a composition rather than a context (local ADR 0073
        // §6): a fence node labelled "(composition, not a context)", or a bullet of
        // the parts that are not contexts reading "**Calendar** — a composition".
        var labelled = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < nodes.Count; i++)
        {
            if (!CompositionLabel().IsMatch(nodes[i].Name)) continue;
            var bare = CompositionLabel().Replace(nodes[i].Name, " ").Trim();
            nodes[i] = (nodes[i].Id, bare);
            labelled.Add(nodes[i].Id);
        }
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match bullet in CompositionBullet().Matches(markdown.Replace("\r\n", "\n", StringComparison.Ordinal)))
        {
            listed.Add(Slugify(DomainUnits.Plain(bullet.Groups["name"].Value)));
        }

        // Reading order: the landscape table's rows as written, then any node the
        // fence declares that the table does not list. Once there is a table, such
        // a node is a context only where a domain folder holds it: the map may draw
        // what is not a bounded context — the composition root — and that is no card.
        var contexts = new List<ContextMapContext>();
        foreach (var row in landscape)
        {
            if (contexts.Any(c => Same(c.Name, row.Name))) continue;
            var node = nodes.FirstOrDefault(n => Same(n.Name, row.Name));
            var id = node.Id ?? UnusedId(Slugify(row.Name), nodes, contexts);
            var name = node.Name ?? row.Name;
            contexts.Add(new ContextMapContext(id, name, row.Kind ?? "supporting", row.Why ?? string.Empty, Folder(id, name, sources)?.Slug));
        }
        foreach (var (id, name) in nodes)
        {
            if (contexts.Any(c => c.Id == id)) continue;
            var folder = Folder(id, name, sources);
            if (landscape.Count > 0 && folder is null) continue;
            contexts.Add(new ContextMapContext(id, name, "supporting", string.Empty, folder?.Slug));
        }

        // Last, every context folder the map names nowhere: a folder under the
        // domain folder is a bounded context whether or not the map has caught up
        // with it, so it is listed, with no line, rather than left out.
        foreach (var source in sources)
        {
            if (contexts.Any(c => string.Equals(c.Slug, source.Slug, StringComparison.OrdinalIgnoreCase))) continue;
            var name = string.IsNullOrWhiteSpace(source.Name) ? source.Slug : source.Name;
            contexts.Add(new ContextMapContext(UnusedId(Slugify(source.Slug), nodes, contexts), name, "supporting", string.Empty, source.Slug) { Named = false });
        }

        // A composition is named by the map whether or not its table or fence
        // lists it: a card whose fence node says so, or a folder the list of parts
        // that are not contexts calls one. A card with no folder is no listed
        // composition, so the shell's bullet never turns a fence card into one.
        for (var i = 0; i < contexts.Count; i++)
        {
            var context = contexts[i];
            var isListed = context.Slug is { } slug && (listed.Contains(Slugify(context.Name)) || listed.Contains(Slugify(slug)));
            if (labelled.Contains(context.Id) || isListed)
            {
                contexts[i] = context with { Kind = CompositionKind, Named = true };
            }
        }

        var rowsBySlug = new Dictionary<string, IReadOnlyList<DomainNeighbourRow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources) rowsBySlug.TryAdd(source.Slug, DomainNeighbours.Rows(source.Dependencies, source.Path));

        var lines = new List<ContextMapLine>();
        foreach (var edge in edges)
        {
            if (string.Equals(edge.From, edge.To, StringComparison.Ordinal)) continue;
            if (!contexts.Any(c => c.Id == edge.From) || !contexts.Any(c => c.Id == edge.To)) continue;
            var index = lines.FindIndex(l =>
                (l.From == edge.From && l.To == edge.To) || (l.From == edge.To && l.To == edge.From));
            if (index >= 0)
            {
                var seen = lines[index];
                lines[index] = seen with
                {
                    BothWays = seen.BothWays || edge.BothWays || seen.From != edge.From,
                    Built = seen.Built || edge.Built
                };
                continue;
            }

            var from = contexts.First(c => c.Id == edge.From);
            var to = contexts.First(c => c.Id == edge.To);
            lines.Add(new ContextMapLine(edge.From, edge.To, edge.BothWays, edge.Built, Wording(from, to, rowsBySlug)));
        }

        var languages = Body(Chapter(chapters, "published language"));
        var rules = Body(Chapter(chapters, "strategic rules"));
        var (columns, contracts) = ContractsOf(languages, markdown);
        return new ContextMap(contexts, lines, languages, rules)
        {
            Title = TitleOf(markdown),
            LanguagesTitle = TitleOf(Chapter(chapters, "published language"), "## "),
            ContractColumns = columns,
            Contracts = contracts,
            RuleCards = RulesOf(rules)
        };
    }

    /// <summary>The DDD patterns a relationship's description may open with
    /// (devbook contract 39), keyed by their spelling with spaces dropped.</summary>
    private static readonly Dictionary<string, string> Patterns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACL"] = "ACL",
        ["Anti-CorruptionLayer"] = "ACL",
        ["AnticorruptionLayer"] = "ACL",
        ["Customer/Supplier"] = "Customer/Supplier",
        ["Customer-Supplier"] = "Customer/Supplier",
        ["Conformist"] = "Conformist",
        ["Partnership"] = "Partnership",
        ["SharedKernel"] = "Shared Kernel",
        ["Shared-Kernel"] = "Shared Kernel",
        ["OpenHostService"] = "OHS",
        ["OHS/PublishedLanguage"] = "OHS + Published Language",
        ["OpenHostService+PublishedLanguage"] = "OHS + Published Language",
        ["OHS+PublishedLanguage"] = "OHS + Published Language",
        ["OHS"] = "OHS",
        ["PublishedLanguage"] = "Published Language"
    };

    /// <summary>The <see cref="ContextMapContext.Kind"/> of a part the map names a
    /// composition rather than a context (local ADR 0073 §6).</summary>
    public const string CompositionKind = "composition";

    /// <summary>The subdomain classes an element carries as a tag.</summary>
    private static readonly string[] Classes = ["core", "supporting", "generic"];

    /// <summary>
    /// The map the C4 workspace draws (devbook contract 39): one context per folder in
    /// <paramref name="sources"/>, in their order, standing for the element its
    /// <c>context.md</c> names in <c>c4</c> and classed by that element's
    /// <c>Core</c>, <c>Supporting</c> or <c>Generic</c> tag; and one line per pair of
    /// contexts the workspace's relationships join, an endpoint inside a context's
    /// element counting as that context. A relationship's description opens with its
    /// DDD pattern — <c>"Customer/Supplier: reads the order total"</c> — which the
    /// line keeps; the rest words the line unless a dependency table already does.
    /// A context with no element is listed, unnamed, with no line. A context whose
    /// element carries the <c>Composition</c> tag is listed as a composition, with
    /// its lines: it reads contracts and owns no state, so it is no context and has
    /// no subdomain type (local ADR 0073 §6).
    /// </summary>
    /// <param name="contextMap">A <c>context-map.md</c> still beside the workspace,
    /// whose title, published languages and strategic rules are kept; its contexts
    /// and lines are not read. <see langword="null"/> once it is gone.</param>
    /// <param name="concepts">The cross-cutting concepts chapter,
    /// <c>arc42/08-crosscutting-concepts.md</c>, where the migration moved the
    /// published languages and the strategic rules: read from there once
    /// <paramref name="contextMap"/> is gone. Its title is not the map's.</param>
    public static ContextMap FromWorkspace(
        C4Workspace workspace,
        IReadOnlyList<ContextMapElement> elements,
        IReadOnlyList<ContextMapSource> sources,
        string? contextMap = null,
        string? concepts = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(sources);

        var contexts = new List<ContextMapContext>();
        var byElement = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            if (contexts.Any(c => string.Equals(c.Slug, source.Slug, StringComparison.OrdinalIgnoreCase))) continue;
            // A context may name several elements; the first that resolves classes it,
            // and a relationship on any of them is the context's.
            var named = elements
                .Where(e => string.Equals(e.Slug, source.Slug, StringComparison.OrdinalIgnoreCase))
                .Select(e => workspace.Element(e.ElementId))
                .OfType<C4Element>()
                .Where(e => !byElement.ContainsKey(e.Id))
                .ToList();
            var element = named.FirstOrDefault();
            var name = !string.IsNullOrWhiteSpace(source.Name) ? source.Name : element?.Name ?? source.Slug;
            var id = UnusedId(Slugify(source.Slug), [], contexts);
            if (element is null)
            {
                contexts.Add(new ContextMapContext(id, name, "supporting", string.Empty, source.Slug) { Named = false });
                continue;
            }

            var kind = IsComposition(element)
                ? CompositionKind
                : element.Tags.Select(t => t.Trim().ToLowerInvariant()).FirstOrDefault(t => Classes.Contains(t));
            contexts.Add(new ContextMapContext(id, name, kind ?? "supporting", element.Description ?? string.Empty, source.Slug) { Named = kind is not null });
            foreach (var each in named) byElement.TryAdd(each.Id, id);
        }

        var rowsBySlug = new Dictionary<string, IReadOnlyList<DomainNeighbourRow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources) rowsBySlug.TryAdd(source.Slug, DomainNeighbours.Rows(source.Dependencies, source.Path));

        var lines = new List<ContextMapLine>();
        foreach (var relationship in workspace.Relationships)
        {
            if (ContextOf(relationship.SourceId) is not { } from || ContextOf(relationship.DestinationId) is not { } to) continue;
            if (string.Equals(from, to, StringComparison.Ordinal)) continue;

            var (pattern, rest) = SplitPattern(relationship.Description);
            var built = !NotBuiltSuffix().IsMatch(relationship.Description ?? string.Empty);
            if (!built) rest = NotBuiltSuffix().Replace(rest, string.Empty);
            var index = lines.FindIndex(l => (l.From == from && l.To == to) || (l.From == to && l.To == from));
            if (index >= 0)
            {
                var seen = lines[index];
                lines[index] = seen with
                {
                    BothWays = seen.BothWays || seen.From != from,
                    Built = seen.Built || built,
                    Wording = seen.Wording.Length > 0 ? seen.Wording : rest,
                    Pattern = Merge(seen.Pattern, pattern)
                };
                continue;
            }

            var wording = Wording(contexts.First(c => c.Id == from), contexts.First(c => c.Id == to), rowsBySlug);
            lines.Add(new ContextMapLine(from, to, false, built, wording.Length > 0 ? wording : rest) { Pattern = pattern });
        }

        var map = new ContextMap(contexts, lines, string.Empty, string.Empty);
        var fromMap = !string.IsNullOrWhiteSpace(contextMap);
        if (!fromMap && string.IsNullOrWhiteSpace(concepts)) return map;

        var written = fromMap ? Read(contextMap, sources) : Read(WithoutMeta(concepts!), sources);
        return map with
        {
            Languages = written.Languages,
            Rules = written.Rules,
            Title = fromMap ? written.Title : string.Empty,
            LanguagesTitle = written.LanguagesTitle,
            ContractColumns = written.ContractColumns,
            Contracts = written.Contracts,
            RuleCards = written.RuleCards
        };

        // The context an endpoint stands in: the nearest element up its ancestry
        // that a context names. A relationship from a component inside a context's
        // container is that context's.
        string? ContextOf(string elementId)
        {
            foreach (var element in workspace.Ancestry(elementId))
            {
                if (byElement.TryGetValue(element.Id, out var id)) return id;
            }
            return null;
        }
    }

    /// <summary>Whether a workspace element is tagged <c>Composition</c>.</summary>
    private static bool IsComposition(C4Element element) =>
        element.Tags.Any(tag => string.Equals(tag.Trim(), "composition", StringComparison.OrdinalIgnoreCase));

    /// <summary><paramref name="markdown"/> without its <c>meta</c> fences: a chapter
    /// 8 section carries its own, which the retired map's sections never had and
    /// which would stop a table or a rule list reading as one.</summary>
    private static string WithoutMeta(string markdown) =>
        MetaFence().Replace(markdown.Replace("\r\n", "\n", StringComparison.Ordinal), string.Empty);

    /// <summary>A relationship description split at the DDD pattern it opens with:
    /// <c>"ACL: reads the total"</c> is <c>("ACL", "reads the total")</c>. With no
    /// known pattern before the first colon, the whole description is the rest.</summary>
    internal static (string Pattern, string Remainder) SplitPattern(string? description)
    {
        var text = description?.Trim() ?? string.Empty;
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0) return (string.Empty, text);

        var head = text[..colon].Replace(" ", string.Empty, StringComparison.Ordinal);
        return Patterns.TryGetValue(head, out var pattern)
            ? (pattern, text[(colon + 1)..].Trim())
            : (string.Empty, text);
    }

    /// <summary>A pair's patterns, one per direction when they differ:
    /// <c>Customer/Supplier · ACL</c>.</summary>
    private static string Merge(string seen, string pattern) =>
        pattern.Length == 0 || string.Equals(seen, pattern, StringComparison.Ordinal) ? seen
        : seen.Length == 0 ? pattern
        : $"{seen} · {pattern}";

    /// <summary>The first heading at <paramref name="marker"/>'s level outside a
    /// fence, as plain text, or the empty string.</summary>
    private static string TitleOf(string? markdown, string marker = "# ")
    {
        if (markdown is null) return string.Empty;
        MarkdownFence? fence = null;
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (fence is { } open)
            {
                if (open.IsClosedBy(raw)) fence = null;
                continue;
            }
            if (MarkdownFence.Open(raw) is { } opened)
            {
                fence = opened;
                continue;
            }
            if (raw.StartsWith(marker, StringComparison.Ordinal)) return DomainUnits.Plain(raw[marker.Length..]);
        }
        return string.Empty;
    }

    /// <summary>The published-languages table's rows. A contract cell written as
    /// prose is named by its words before the first colon; otherwise by its code
    /// spans that are not paths; otherwise by each path's anchor, spelt as the map
    /// spells that name elsewhere — <c>#itemcaptured</c> as <c>ItemCaptured</c> — or
    /// read back as words.</summary>
    private static (IReadOnlyList<string> Columns, List<ContextMapContract> Rows) ContractsOf(string chapter, string markdown)
    {
        var contracts = new List<ContextMapContract>();
        var table = TableLines(chapter);
        if (table.Count < 3) return ([], contracts);

        // A line beside the table — a lead, a note — is the chapter's to say, so
        // the chapter is left to be shown as written.
        if (chapter.Replace("\r\n", "\n").Split('\n').Any(l => l.Trim().Length > 0 && !l.Trim().StartsWith('|'))) return ([], contracts);

        var header = DomainNeighbours.Cells(table[0]);
        var contract = header.FindIndex(c => c.Contains("contract", StringComparison.OrdinalIgnoreCase) && !c.Contains("owner", StringComparison.OrdinalIgnoreCase));
        if (contract < 0) contract = 1;
        var usedBy = header.FindIndex(c => c.Contains("used", StringComparison.OrdinalIgnoreCase));
        if (usedBy < 0) usedBy = 2;

        foreach (var cells in table.Skip(2).Select(DomainNeighbours.Cells))
        {
            if (cells.Count <= Math.Max(contract, usedBy) || cells[0].Length == 0) continue;
            contracts.Add(new ContextMapContract(DomainUnits.Plain(cells[0]), Names(cells[contract], markdown), DomainUnits.Plain(cells[usedBy])));
        }
        if (contracts.Count == 0 || header.Count <= Math.Max(contract, usedBy)) return ([], []);
        return ([DomainUnits.Plain(header[0]), DomainUnits.Plain(header[contract]), DomainUnits.Plain(header[usedBy])], contracts);
    }

    /// <summary>The lines of a chapter's table, trimmed: header, rule, then rows.</summary>
    private static List<string> TableLines(string chapter) =>
        [.. chapter.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith('|'))];

    private static List<ContextMapContractName> Names(string cell, string markdown)
    {
        var spans = CodeSpan().Matches(cell).Select(m => m.Groups["code"].Value.Trim()).Where(s => s.Length > 0).ToList();
        var reference = spans.FirstOrDefault(IsPath);

        if (!cell.TrimStart().StartsWith('`'))
        {
            // The name ends at a colon, or at a parenthesis that opens on the
            // chapters it addresses: "The pull request contract (`…#status`, …)".
            var colon = cell.IndexOf(':', StringComparison.Ordinal);
            var end = colon > 0 ? colon : cell.Length;
            if (PathParenthesis().Match(cell) is { Success: true } paths && paths.Index > 0 && paths.Index < end) end = paths.Index;
            var prose = CodeSpan().Replace(cell[..end], m => IsPath(m.Groups["code"].Value) ? string.Empty : m.Value);
            var words = DomainUnits.Plain(prose);
            return words.Length == 0 ? [] : [new ContextMapContractName(words, false, reference)];
        }

        var named = spans.Where(s => !IsPath(s)).ToList();
        if (named.Count > 0) return [.. named.Select(n => new ContextMapContractName(n, IsIdentifier(n), reference))];

        return
        [
            .. spans.Select(path =>
            {
                var hash = path.IndexOf('#', StringComparison.Ordinal);
                var name = hash >= 0 && hash < path.Length - 1
                    ? Spell(path[(hash + 1)..], markdown)
                    : System.IO.Path.GetFileNameWithoutExtension(path);
                return new ContextMapContractName(name, IsIdentifier(name), path);
            })
        ];
    }

    private static bool IsPath(string span) =>
        span.Contains('/', StringComparison.Ordinal) || span.Contains('#', StringComparison.Ordinal)
        || span.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    private static bool IsIdentifier(string name) => PascalCase().IsMatch(name);

    /// <summary>An anchor as the map spells the name it addresses — the first
    /// PascalCase word anywhere in it whose letters match — or its words, each
    /// capitalised.</summary>
    private static string Spell(string anchor, string markdown)
    {
        var key = anchor.Replace("-", string.Empty, StringComparison.Ordinal);
        foreach (Match word in Word().Matches(markdown))
        {
            if (IsIdentifier(word.Value) && string.Equals(word.Value, key, StringComparison.OrdinalIgnoreCase)) return word.Value;
        }
        return string.Join(' ', anchor.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    /// <summary>The strategic rules, one per top-level bullet, each titled by its
    /// first sentence. Anything outside the bullets — a lead line, a heading —
    /// leaves the chapter to be shown as written.</summary>
    private static List<ContextMapRule> RulesOf(string chapter)
    {
        var items = new List<List<string>>();
        List<string>? current = null;
        MarkdownFence? fence = null;
        foreach (var raw in chapter.Replace("\r\n", "\n").Split('\n'))
        {
            // A fence's lines belong to the rule it sits in, whatever they start with.
            if (fence is { } open)
            {
                if (open.IsClosedBy(raw)) fence = null;
                if (current is null) return [];
                current.Add(raw.StartsWith("  ", StringComparison.Ordinal) ? raw[2..] : raw);
                continue;
            }
            if (MarkdownFence.Open(raw.TrimStart()) is { } opened)
            {
                fence = opened;
                if (current is null) return [];
                current.Add(raw.StartsWith("  ", StringComparison.Ordinal) ? raw[2..] : raw);
                continue;
            }
            if (raw.StartsWith("- ", StringComparison.Ordinal) || raw.StartsWith("* ", StringComparison.Ordinal))
            {
                current = [raw[2..]];
                items.Add(current);
                continue;
            }
            if (current is null)
            {
                if (raw.Trim().Length > 0) return [];
                continue;
            }
            if (raw.StartsWith('#')) return [];
            current.Add(raw.StartsWith("  ", StringComparison.Ordinal) ? raw[2..] : raw);
        }

        return
        [
            .. items.Select(lines =>
            {
                var (title, body) = FirstSentence(string.Join('\n', lines).Trim());
                return new ContextMapRule(title, body);
            })
        ];
    }

    /// <summary>A rule split after its first sentence: at a full stop followed by
    /// white space and a capital — so <c>e.g. this</c> runs on — or a colon closing
    /// its line, outside code, links and brackets. A sentence that ends inside
    /// bold keeps its closing <c>**</c>.</summary>
    private static (string Title, string Body) FirstSentence(string text)
    {
        var code = false;
        var bold = false;
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '`')
            {
                code = !code;
                continue;
            }
            if (code) continue;
            if (c == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                bold = !bold;
                i++;
                continue;
            }
            if (bold && c == '.' && string.CompareOrdinal(text, i + 1, "**", 0, 2) == 0 && Starts(i + 3))
            {
                return ((text[..i] + "**").Trim(), i + 3 >= text.Length ? string.Empty : text[(i + 3)..].Trim());
            }
            if (c is '(' or '[')
            {
                depth++;
                continue;
            }
            if (c is ')' or ']')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }
            if (depth > 0 || bold) continue;

            var end = i + 1 == text.Length;
            if ((c == '.' && Starts(i + 1)) || (c == ':' && (end || text[i + 1] == '\n')))
            {
                return (text[..i].Trim(), end ? string.Empty : text[(i + 1)..].Trim());
            }
        }
        return (text, string.Empty);

        // Whether a new sentence starts at `at`: the end, or white space then a
        // capital, a code span, a link or emphasis.
        bool Starts(int at)
        {
            if (at >= text.Length) return true;
            if (!char.IsWhiteSpace(text[at])) return false;
            var next = at;
            while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
            return next == text.Length || char.IsUpper(text[next]) || text[next] is '`' or '[' or '*' or '_' or '-';
        }
    }

    /// <summary>The "Why" of the source context's row naming the other context —
    /// its outbound table first, then its inbound one — and failing that, the other
    /// context's row naming the source.</summary>
    private static string Wording(
        ContextMapContext from,
        ContextMapContext to,
        IReadOnlyDictionary<string, IReadOnlyList<DomainNeighbourRow>> rowsBySlug)
    {
        return Find(from, to) ?? Find(to, from) ?? string.Empty;

        string? Find(ContextMapContext owner, ContextMapContext other)
        {
            if (owner.Slug is null || !rowsBySlug.TryGetValue(owner.Slug, out var rows)) return null;
            return rows.FirstOrDefault(r =>
                r.Reason.Length > 0
                && ((other.Slug is not null && string.Equals(r.Neighbour.Context, other.Slug, StringComparison.OrdinalIgnoreCase))
                    || Same(r.Neighbour.Name, other.Name)))?.Reason;
        }
    }

    private static ContextMapSource? Folder(string id, string name, IReadOnlyList<ContextMapSource> sources)
    {
        var slug = Slugify(name);
        return sources.FirstOrDefault(s => Same(s.Name, name))
            ?? sources.FirstOrDefault(s => string.Equals(s.Slug, id, StringComparison.OrdinalIgnoreCase))
            ?? sources.FirstOrDefault(s => string.Equals(s.Slug, slug, StringComparison.OrdinalIgnoreCase))
            // A folder named for the label's first word: release for a context
            // labelled Release Planning, billing for Billing & Invoicing.
            ?? sources.FirstOrDefault(s => slug.StartsWith(s.Slug + "-", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>An id for a context the landscape table lists and the fence does
    /// not, which no node and no other context already uses.</summary>
    private static string UnusedId(string slug, List<(string Id, string Name)> nodes, List<ContextMapContext> contexts)
    {
        var id = slug;
        for (var n = 2; nodes.Any(x => x.Id == id) || contexts.Any(c => c.Id == id); n++) id = $"{slug}-{n}";
        return id;
    }

    private static string? Chapter(IReadOnlyList<MarkdownChapter> chapters, string title) =>
        chapters.FirstOrDefault(c => c.Level == 2 && c.Title.Contains(title, StringComparison.OrdinalIgnoreCase))?.Text;

    /// <summary>A chapter's text without its heading line.</summary>
    private static string Body(string? chapter)
    {
        if (chapter is null) return string.Empty;
        var newline = chapter.IndexOf('\n');
        return newline < 0 ? string.Empty : chapter[(newline + 1)..].Trim('\n');
    }

    private static List<(string Name, string? Kind, string? Why)> Landscape(string? chapter)
    {
        var rows = new List<(string, string?, string?)>();
        if (chapter is null) return rows;

        var table = TableLines(chapter);
        if (table.Count < 3) return rows;

        var header = DomainNeighbours.Cells(table[0]);
        var type = header.FindIndex(c => c.Contains("type", StringComparison.OrdinalIgnoreCase));
        var why = header.FindIndex(c => c.Contains("why", StringComparison.OrdinalIgnoreCase));
        foreach (var cells in table.Skip(2).Select(DomainNeighbours.Cells))
        {
            if (cells.Count == 0 || cells[0].Length == 0) continue;
            var kind = type >= 0 && type < cells.Count ? DomainUnits.Plain(cells[type]).ToLowerInvariant() : null;
            var reason = why >= 0 && why < cells.Count ? DomainUnits.Plain(cells[why]) : null;
            rows.Add((DomainUnits.Plain(cells[0]), kind is { Length: > 0 } ? kind : null, reason));
        }
        return rows;
    }

    /// <summary>The first <c>mermaid</c> fence's body in <paramref name="markdown"/>.</summary>
    private static string MermaidFence(string markdown)
    {
        var lines = new List<string>();
        MarkdownFence? fence = null;
        var inMermaid = false;
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (fence is { } open)
            {
                if (open.IsClosedBy(raw))
                {
                    if (inMermaid) return string.Join('\n', lines);
                    fence = null;
                    continue;
                }
                if (inMermaid) lines.Add(raw);
                continue;
            }
            if (MarkdownFence.Open(raw) is { } opened)
            {
                fence = opened;
                inMermaid = raw.Trim().TrimStart('`', '~').Trim().StartsWith("mermaid", StringComparison.OrdinalIgnoreCase);
            }
        }
        return inMermaid ? string.Join('\n', lines) : string.Empty;
    }

    private sealed record Edge(string From, string To, bool BothWays, bool Built);

    private static (List<(string Id, string Name)> Nodes, List<Edge> Edges) Graph(string mermaid)
    {
        var nodes = new List<(string Id, string Name)>();
        var edges = new List<Edge>();

        void Node(string id, string? label)
        {
            var index = nodes.FindIndex(n => n.Id == id);
            var name = label is { Length: > 0 } ? Label(label) : id;
            if (index < 0) nodes.Add((id, name));
            else if (label is { Length: > 0 }) nodes[index] = (id, name);
        }

        foreach (var raw in mermaid.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("%%", StringComparison.Ordinal)) continue;

            // An edge whose text sits inside the arrow, A -- text --> B, is the same
            // edge as A -->|text| B.
            line = InlineText().Replace(line, m => m.Groups["open"].Value switch
            {
                "-." => "-.->",
                "==" => "==>",
                _ => "-->"
            } + $"|{m.Groups["text"].Value}|");

            if (EdgeLine().Match(line) is { Success: true } edge)
            {
                var from = edge.Groups["from"].Value;
                var to = edge.Groups["to"].Value;
                Node(from, edge.Groups["fromLabel"].Success ? edge.Groups["fromLabel"].Value : null);
                Node(to, edge.Groups["toLabel"].Success ? edge.Groups["toLabel"].Value : null);
                var arrow = edge.Groups["arrow"].Value;
                edges.Add(new Edge(from, to, arrow.StartsWith('<'), !arrow.Contains('.')));
                continue;
            }

            if (NodeLine().Match(line) is { Success: true } node)
            {
                Node(node.Groups["id"].Value, node.Groups["L"].Success ? node.Groups["L"].Value : null);
            }
        }
        return (nodes, edges);
    }

    private static string Label(string label)
    {
        var text = label.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        return BreakTag().Replace(text, " ").Trim();
    }

    private static bool Same(string a, string b) =>
        string.Equals(Slugify(a), Slugify(b), StringComparison.Ordinal);

    private static string Slugify(string text) =>
        NotWord().Replace(text.ToLowerInvariant(), "-").Trim('-');

    // A node written bare or with its label inline — Id, Id[Label], Id["Label"],
    // Id(Label), Id([Label]), Id[[Label]], Id((Label)), Id{Label} — each closing on
    // its own bracket, then an optional :::class.
    private const string NodeLabel =
        @"(?:\(\[(?<L>[^\]]*)\]\)|\[\[(?<L>[^\]]*)\]\]|\(\((?<L>[^)]*)\)\)|\{\{(?<L>[^}]*)\}\}"
        + @"|\[(?<L>""[^""]*""|[^\]]*)\]|\((?<L>""[^""]*""|[^)]*)\)|\{(?<L>""[^""]*""|[^}]*)\})?(?::::[\w-]+)?";

    // A directed edge between two nodes: -->, --->, ==>, -.->, -..->, and each with
    // a head at both ends. The edge's own label between pipes is the pattern and the
    // contract, and is never kept. An undirected link (---, -.-) is not a relation
    // the map draws a direction for, and is not read.
    [GeneratedRegex(@"^(?<from>[A-Za-z_][\w-]*)\s*" + NodeLabelFrom + @"\s*(?<arrow><?(?:-{2,}|={2,}|-\.+-)>)\s*(?:\|[^|]*\|\s*)?(?<to>[A-Za-z_][\w-]*)\s*" + NodeLabelTo + @"\s*;?$")]
    private static partial Regex EdgeLine();

    private const string NodeLabelFrom =
        @"(?:\(\[(?<fromLabel>[^\]]*)\]\)|\[\[(?<fromLabel>[^\]]*)\]\]|\(\((?<fromLabel>[^)]*)\)\)|\{\{(?<fromLabel>[^}]*)\}\}"
        + @"|\[(?<fromLabel>""[^""]*""|[^\]]*)\]|\((?<fromLabel>""[^""]*""|[^)]*)\)|\{(?<fromLabel>""[^""]*""|[^}]*)\})?(?::::[\w-]+)?";

    private const string NodeLabelTo =
        @"(?:\(\[(?<toLabel>[^\]]*)\]\)|\[\[(?<toLabel>[^\]]*)\]\]|\(\((?<toLabel>[^)]*)\)\)|\{\{(?<toLabel>[^}]*)\}\}"
        + @"|\[(?<toLabel>""[^""]*""|[^\]]*)\]|\((?<toLabel>""[^""]*""|[^)]*)\)|\{(?<toLabel>""[^""]*""|[^}]*)\})?(?::::[\w-]+)?";

    [GeneratedRegex(@"^(?<id>[A-Za-z_][\w-]*)\s*" + NodeLabel + @"\s*;?$")]
    private static partial Regex NodeLine();

    // A -- text --> B, A -. text .-> B, A == text ==> B.
    [GeneratedRegex(@"(?<open>--|-\.|==)\s+(?<text>[^|>]+?)\s+(?<arrow>-{2,}>|\.+->|={2,}>)")]
    private static partial Regex InlineText();

    /// <summary>How a workspace description says a relationship is named and not
    /// built — it ends on <c>"; not built"</c> or <c>"(not built yet)"</c> — which the
    /// dashed line already says, so the wording drops it.</summary>
    [GeneratedRegex(@"\s*[;,(]\s*not built(?: yet)?\)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NotBuiltSuffix();

    [GeneratedRegex(@"^```meta[ \t]*\n[\s\S]*?\n```[ \t]*(?:\n|$)\n*", RegexOptions.Multiline)]
    private static partial Regex MetaFence();

    /// <summary>A fence label's note that its node is a composition:
    /// <c>Calendar (composition, not a context)</c>. The shell's <c>composition root,
    /// not a context</c> is not one.</summary>
    [GeneratedRegex(@"\(\s*composition,\s*not a context\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CompositionLabel();

    /// <summary>A top-level bullet naming a part a composition:
    /// <c>- **Calendar** — a composition beside the shell.</c> A composition root, or
    /// "a composition of plans", is not one.</summary>
    [GeneratedRegex(@"^[-*][ \t]+\*\*(?<name>[^*\n]+)\*\*[ \t]*[—–-]+[ \t]*an?[ \t]+composition\b(?![ \t]+(?:root|of)\b)",RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex CompositionBullet();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakTag();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NotWord();

    [GeneratedRegex(@"`(?<code>[^`]+)`")]
    private static partial Regex CodeSpan();

    /// <summary>A parenthesis that opens on a code span naming a chapter path.</summary>
    [GeneratedRegex(@"\s*\(\s*`[^`]*(?:/|#|\.md)[^`]*`")]
    private static partial Regex PathParenthesis();

    // An identifier with a capital inside it and a small letter somewhere:
    // ItemCaptured, AIWorkLogged; never an acronym such as OHS.
    [GeneratedRegex(@"^(?=[A-Za-z0-9]*[a-z])[A-Z][A-Za-z0-9]*[A-Z][A-Za-z0-9]*$")]
    private static partial Regex PascalCase();

    [GeneratedRegex(@"\b[A-Za-z][A-Za-z0-9]*\b")]
    private static partial Regex Word();
}
