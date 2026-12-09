using Backlog.SharedKernel.C4;

namespace Backlog.UI.Components.Diagrams.C4;

/// <summary>One class box, placed.</summary>
/// <param name="Members">The member lines drawn in it, cut to what the box holds.</param>
/// <param name="Hidden">How many member lines did not fit, said under the last one.</param>
public sealed record C4PlacedCodeType(
    C4CodeType Type,
    double X,
    double Y,
    double Width,
    double Height,
    IReadOnlyList<string> Members,
    int Hidden)
{
    /// <summary>Whether it is drawn by name alone: a type another tab owns.</summary>
    public bool Stub { get; init; }

    /// <summary>The names of the types it uses without an arrow in this tab: what its
    /// badge lists.</summary>
    public IReadOnlyList<string> Referenced { get; init; } = [];

    /// <summary>The count its badge shows; no badge at 0.</summary>
    public int Badge => Referenced.Count;
}

/// <summary>One use, placed: the path <see cref="C4LayoutEngine"/> routed.</summary>
public sealed record C4PlacedCodeUse(C4CodeUse Use, string Path, double LabelX, double LabelY);

/// <summary>The Code level of one component, laid out.</summary>
public sealed record C4CodeDiagram(
    double Width,
    double Height,
    IReadOnlyList<C4PlacedCodeType> Types,
    IReadOnlyList<C4PlacedCodeUse> Uses)
{
    public static C4CodeDiagram Empty { get; } = new(0, 0, [], []);
}

/// <summary>
/// Lays the Code level out with <see cref="C4LayoutEngine"/>, the layout every other
/// level of the zoom navigation is drawn by, so a use reads top to bottom the way a
/// relationship does one level up.
/// <para>
/// The engine lays out a C4 view, so each type is handed to it as a software system of
/// a landscape and each use as a relationship: the landscape is the one view kind that
/// layers every element on the edges between them rather than gridding them inside a
/// boundary. The cards are asked for at the class box's size — one size for the whole
/// picture, tall enough for the longest member list shown, up to
/// <see cref="MaxMemberLines"/>.
/// </para>
/// <para>
/// Only the types a drawn use connects are handed to the engine. The engine puts every
/// type no use reaches on one layer, so a namespace of unconnected types would be one
/// row as wide as the namespace is long and Fit would draw it unreadably small; those
/// are gridded under the layered picture instead, about as wide as it is tall.
/// </para>
/// </summary>
public static class C4CodeLayout
{
    /// <summary>The width of a class box, as the design draws it.</summary>
    public const double TypeWidth = 300;

    /// <summary>One line of a class box.</summary>
    public const double LineHeight = 20;

    /// <summary>The most member lines a box shows before it says how many more there
    /// are. The type panel and the editor hold the rest.</summary>
    public const int MaxMemberLines = 8;

    /// <summary>Above and below the lines, and the stereotype and name over them.</summary>
    private const double Padding = 24;
    private const int HeaderLines = 2;

    /// <summary>The element id a type is handed to the engine under: by position, so
    /// a generic's angle brackets never reach an alias.</summary>
    private static string ElementId(int index) => "code-type-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The space round the picture and between gridded boxes.</summary>
    private const double Margin = 28;
    private const double GridColumnGap = 40;
    private const double GridRowGap = 32;

    /// <summary>Lays one tab of a lens out at <paramref name="detail"/>: a stub, and
    /// every box at <see cref="C4CodeDetail.Names"/>, draws its header alone.</summary>
    public static C4CodeDiagram Build(C4CodeTab tab, C4CodeDetail detail)
    {
        ArgumentNullException.ThrowIfNull(tab);
        if (tab.Types.Count == 0) return C4CodeDiagram.Empty;

        var entries = new Dictionary<string, C4CodeTabType>(StringComparer.Ordinal);
        foreach (var entry in tab.Types) entries.TryAdd(entry.Type.Id, entry);

        // A use of a type outside the tab, or of itself, has nowhere to be drawn.
        var drawn = tab.Uses
            .Where(use => !string.Equals(use.From, use.To, StringComparison.Ordinal)
                && entries.ContainsKey(use.From)
                && entries.ContainsKey(use.To))
            .ToList();

        var connected = drawn.SelectMany(use => new[] { use.From, use.To }).ToHashSet(StringComparer.Ordinal);
        var ordered = entries.Values.ToList();

        var lines = Math.Min(MaxMemberLines, ordered.Max(entry => Members(entry, detail).Count));
        var height = Padding + (HeaderLines + lines) * LineHeight;

        C4PlacedCodeType Placed(C4CodeTabType entry, double x, double y, double width, double boxHeight)
        {
            var members = Members(entry, detail);
            var shown = members.Count > lines ? lines - 1 : members.Count;
            return new C4PlacedCodeType(entry.Type, x, y, width, boxHeight, [.. members.Take(shown)], members.Count - shown)
            {
                Stub = entry.Stub,
                Referenced = entry.Stub ? [] : entry.Referenced
            };
        }

        var types = new List<C4PlacedCodeType>();
        var uses = new List<C4PlacedCodeUse>();
        double width = 0, bottom = 0;

        var layered = ordered.Where(entry => connected.Contains(entry.Type.Id)).ToList();
        if (layered.Count > 0)
        {
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            var elements = new List<C4Element>(layered.Count);
            for (var index = 0; index < layered.Count; index++)
            {
                ids[layered[index].Type.Id] = ElementId(index);
                elements.Add(new C4Element(ElementId(index), C4ElementKind.SoftwareSystem, layered[index].Type.Name, null, null, [], null, null));
            }

            var relationships = drawn
                .Select(use => new C4Relationship(ids[use.From], ids[use.To], use.Inherits ? "inherits" : null, null, []))
                .ToList();

            var view = new C4View("code", C4ViewKind.SystemLandscape, null, null, null, [], [], true, null, []);
            var workspace = new C4Workspace(tab.Title, null, elements, relationships, [view], []);
            var diagram = C4LayoutEngine.Build(workspace, view, new C4LayoutOptions { CardWidth = TypeWidth, CardHeight = height });

            var byAlias = layered.ToDictionary(entry => C4MermaidWriter.AliasOf(ids[entry.Type.Id]), StringComparer.Ordinal);
            foreach (var node in diagram.Nodes)
            {
                if (byAlias.TryGetValue(node.Alias, out var entry)) types.Add(Placed(entry, node.X, node.Y, node.Width, node.Height));
            }

            uses.AddRange(Place(diagram, drawn, ids));
            width = diagram.Width;
            bottom = diagram.Height;
        }

        var loose = ordered.Where(entry => !connected.Contains(entry.Type.Id)).ToList();
        if (loose.Count > 0)
        {
            // About as wide as tall, and at least as wide as the layered picture above.
            var square = (int)Math.Ceiling(Math.Sqrt(loose.Count * (height + GridRowGap) / (TypeWidth + GridColumnGap)));
            var fits = (int)Math.Floor((width - 2 * Margin + GridColumnGap) / (TypeWidth + GridColumnGap));
            var columns = Math.Clamp(Math.Max(square, fits), 1, loose.Count);
            var rows = (int)Math.Ceiling(loose.Count / (double)columns);

            var top = layered.Count > 0 ? bottom : Margin;
            for (var index = 0; index < loose.Count; index++)
            {
                var x = Margin + index % columns * (TypeWidth + GridColumnGap);
                var y = top + index / columns * (height + GridRowGap);
                types.Add(Placed(loose[index], x, y, TypeWidth, height));
            }

            width = Math.Max(width, 2 * Margin + columns * TypeWidth + (columns - 1) * GridColumnGap);
            bottom = top + rows * height + (rows - 1) * GridRowGap + Margin;
        }

        return new C4CodeDiagram(width, bottom, types, uses);
    }

    /// <summary>Each relationship came from one use, in order, and the engine draws an
    /// edge per relationship, matched back by its two ends.</summary>
    private static List<C4PlacedCodeUse> Place(C4Diagram diagram, List<C4CodeUse> drawn, Dictionary<string, string> ids)
    {
        string Alias(string typeId) => C4MermaidWriter.AliasOf(ids[typeId]);

        var uses = new List<C4PlacedCodeUse>();
        var pending = new List<C4CodeUse>(drawn);

        foreach (var edge in diagram.Edges)
        {
            var match = pending.FirstOrDefault(use =>
                string.Equals(Alias(use.From), edge.FromAlias, StringComparison.Ordinal)
                && string.Equals(Alias(use.To), edge.ToAlias, StringComparison.Ordinal));
            if (match is null) continue;

            pending.Remove(match);
            uses.Add(new C4PlacedCodeUse(match, edge.Path, edge.LabelX, edge.LabelY));
        }

        return uses;
    }

    private static IReadOnlyList<string> Members(C4CodeTabType entry, C4CodeDetail detail) =>
        entry.Stub ? [] : detail switch
        {
            C4CodeDetail.All => entry.Type.AllMembers,
            C4CodeDetail.Public => entry.Type.PublicMembers,
            _ => []
        };
}
