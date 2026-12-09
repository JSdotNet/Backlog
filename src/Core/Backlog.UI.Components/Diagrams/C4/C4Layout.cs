using System.Globalization;

using Backlog.SharedKernel.C4;

namespace Backlog.UI.Components.Diagrams.C4;

/// <summary>One drawn card, placed.</summary>
/// <param name="Alias">The identifier the rendered shape carries, so a click resolves
/// through the same thread the mermaid rendering used.</param>
public sealed record C4PlacedNode(
    C4Node Node,
    string Alias,
    double X,
    double Y,
    double Width,
    double Height,
    bool External);

/// <summary>A boundary: the frame drawn around whatever the view opened up.</summary>
public sealed record C4PlacedBoundary(
    string Id,
    string Label,
    string Kind,
    double X,
    double Y,
    double Width,
    double Height);

/// <summary>One drawn edge: a path, and the label that sits on it.</summary>
/// <param name="Path">An SVG path, already a cubic curve. Curved rather than
/// straight because two straight lines between the same pair of columns land on top
/// of each other, and because it is what the diagrams this is modelled on look
/// like.</param>
public sealed record C4PlacedEdge(
    string FromAlias,
    string ToAlias,
    string Path,
    string? Label,
    string? Technology,
    int? Order,
    double LabelX,
    double LabelY)
{
    /// <summary>The group this edge was drawn to or from as a whole, when it stands for
    /// several relationships between one element and members of that group; otherwise
    /// <see langword="null"/>. Only a view with a group band draws such an edge.</summary>
    public string? Group { get; init; }
}

/// <summary>
/// A group band: the labelled frame drawn around the elements a <c>group</c> block in
/// the model gathered, kept together by the layout.
/// <para>
/// Not a boundary. A boundary is an element the view opened up; a group is only a
/// heading the author put several elements under, so it has no kind, no alias of its
/// own in the model and nothing to select.
/// </para>
/// </summary>
/// <param name="Name">The group's name, as the model wrote it.</param>
/// <param name="MemberAliases">The cards drawn inside the band, in drawing order.</param>
public sealed record C4PlacedGroup(
    string Name,
    double X,
    double Y,
    double Width,
    double Height,
    IReadOnlyList<string> MemberAliases);

/// <summary>
/// The card size a host may ask the layout for, for the Code level's class boxes.
/// <para>
/// What the zoom navigation once asked for by switch - group bands beside the picture,
/// nested deployment frames, the wider gaps - every view is now laid out with, since the
/// C4 tab that had to stay unchanged beside it is retired (local ADR 0046).
/// </para>
/// </summary>
public sealed record C4LayoutOptions
{
    /// <summary>The C4 card's own size.</summary>
    public static C4LayoutOptions None { get; } = new();

    /// <summary>The width every card is laid out at. Null keeps the C4 card's own
    /// size; the Code level asks for wider cards, because a class box lists its
    /// members.</summary>
    public double? CardWidth { get; init; }

    /// <summary>The height every card is laid out at. Null keeps the C4 card's own
    /// size; the Code level asks for one tall enough for the longest member list it
    /// shows.</summary>
    public double? CardHeight { get; init; }
}

/// <summary>Everything needed to draw one view, in one coordinate space.</summary>
public sealed record C4Diagram(
    double Width,
    double Height,
    IReadOnlyList<C4PlacedBoundary> Boundaries,
    IReadOnlyList<C4PlacedNode> Nodes,
    IReadOnlyList<C4PlacedEdge> Edges)
{
    public static C4Diagram Empty { get; } = new(0, 0, [], [], []);

    /// <summary>The group bands, drawn under everything else. Empty unless the view
    /// draws elements a <c>group</c> block gathered.</summary>
    public IReadOnlyList<C4PlacedGroup> Groups { get; init; } = [];

    public bool HasContent => Nodes.Count > 0;
}

/// <summary>
/// Lays a C4 view out.
/// <para>
/// This exists because mermaid's C4 renderer cannot be made to look like the tool the
/// model is authored in. Its boxes are sized from their own text, it draws no icon, it
/// routes edges its own way and it writes every colour inline — so the picture was
/// always going to be a mermaid picture. Everything drawn from here is this product's
/// own: card size, the kind glyph, the ramp, dashed boundaries, curved edges.
/// </para>
/// <para>
/// It is deliberately a small algorithm rather than a general graph layout. A C4 view
/// is a handful of boxes with a strong intended reading — actors above, the subject in
/// the middle, what it depends on below, and whatever the view opened up drawn inside a
/// frame. Layering on the edge direction and gridding inside the frame produces that,
/// and a force-directed or Sugiyama pass would produce something less predictable for
/// no gain at this size.
/// </para>
/// <para>
/// Elements that share a <see cref="C4Element.Group"/> and sit in no boundary are kept
/// together in one band per group, in one column to the right of the rest of the
/// picture, as the design's landscape draws them; a relationship to several members of
/// one group is drawn once, to the band, and a band holding a person keeps its place on
/// the top row. Every deployment node a card sits in is framed, each frame nested in the
/// one round it, so a node that holds only other nodes is drawn too; frames of anything
/// else stay one level deep. The gaps leave the labels on a larger view room.
/// </para>
/// <para>
/// Selection is not re-derived here. Which elements and which edges a view contains
/// comes from <see cref="C4MermaidWriter.VisibleElements"/> and
/// <see cref="C4MermaidWriter.VisibleRelationships"/>, so the two renderings always
/// draw the same view — and the mermaid one stays available as a fallback.
/// </para>
/// </summary>
public static class C4LayoutEngine
{
    private const double DefaultCardWidth = 196;
    private const double DefaultCardHeight = 84;
    private const double ColumnGap = 80;
    private const double RowGap = 144;
    private const double BoundaryPadding = 28;
    private const double BoundaryHeader = 26;
    private const double Margin = 28;

    /// <summary>The width a label's character takes at the labels' 10.5px size, rounded
    /// up so a run of wide letters is not underestimated, and the halo the stylesheet
    /// paints round a label: a 4px stroke, half of it outside the glyphs on each side.</summary>
    private const double LabelCharacterWidth = 6;
    private const double LabelHalo = 4;

    /// <summary>How much of a line between two cards in a row shows each side of its
    /// label: enough to read as a line, with the arrowhead clear at its end.</summary>
    private const double VisibleLine = 28;

    /// <summary>The widest a column gap grows for its labels. A wider gap than this
    /// makes a four-card row wider than a pane; a label past it covers more of its
    /// line instead.</summary>
    private const double MaxColumnGap = 280;

    /// <summary>
    /// The distance between two lines that join the same pair of cards: a little more
    /// than the height <see cref="Spread"/> keeps between two labels.
    /// <para>
    /// That keeps each label on its own line where the lines run side to side, stacked
    /// one above the other. Where they run up and down the labels sit level, so Spread
    /// still nudges all but one of them down — which slides each along its own vertical
    /// line rather than off it.
    /// </para>
    /// </summary>
    private const double LaneSpacing = 24;

    /// <summary>
    /// How far apart the runs of two detours between one pair of cards lie, above or
    /// below the cards.
    /// <para>
    /// Wider than <see cref="LaneSpacing"/> because a label sits at the curve's middle,
    /// which a cubic only carries three quarters of the way out to its run. Runs 24px
    /// apart put the two labels 18px apart, closer than <see cref="Spread"/> allows, and
    /// it nudged the outer one down through the cards to below them, nowhere near its
    /// own arc. At 32 the labels sit 24px apart, each on its own line.
    /// </para>
    /// </summary>
    private const double DetourLaneSpacing = 32;

    /// <summary>How close a lane may come to a card's corner: the card's corner
    /// radius, so a line never starts on the curve.</summary>
    private const double LaneInset = 8;

    /// <summary>How many cards sit in a row inside a boundary before it wraps. Four
    /// keeps a container view of a typical system about as wide as it is tall, which
    /// is the shape that fits a pane.</summary>
    private const int BoundaryColumns = 4;

    /// <summary>How many children sit in a row inside a frame that holds frames. A frame
    /// is already several cards wide, so four of them in a row made a subscription a
    /// strip far wider than any pane; two keeps it the shape the design draws.</summary>
    private const int NestedColumns = 2;

    /// <summary>The space between a group band's edge and the cards it holds, the room
    /// its name takes above them, and the gap between two cards stacked in it. Tighter
    /// than a boundary's: a band is a heading over a short list, not a frame around a
    /// system that was opened up.</summary>
    private const double GroupPadding = 14;
    private const double GroupHeader = 22;
    private const double GroupGap = 12;

    /// <summary>The space between two bands stacked beside the picture, and how far the
    /// column of them stands off what it sits beside, in column gaps: room for the lines
    /// that run from the system out to each band, as the design's landscape leaves.</summary>
    private const double BesideBandGap = 24;
    private const double BesideOffset = 2;

    public static C4Diagram Build(C4Workspace workspace, C4View view, C4LayoutOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(view);
        options ??= C4LayoutOptions.None;

        var nodes = C4Exploration.Nodes(workspace, view);
        if (nodes.Count == 0) return C4Diagram.Empty;

        var elements = C4MermaidWriter.VisibleElements(workspace, view)
            .ToDictionary(element => element.Id, StringComparer.OrdinalIgnoreCase);

        // A cell is either one card or one boundary full of cards. Layering happens
        // over cells, so a system that was opened up moves as a whole.
        var card = new CardSize(options.CardWidth ?? DefaultCardWidth, options.CardHeight ?? DefaultCardHeight);
        var edges = C4MermaidWriter.VisibleRelationships(workspace, view);
        var gaps = new Gaps(ColumnGap, RowGap);
        var laid = Lay(workspace, view, nodes, elements, edges, card, gaps);

        // Which lines run from one card's side to the next card's is only known once
        // the cards are placed, so a view whose labels need wider columns is laid out
        // a second time with them. Only the gap moves: the ranks, the rows and the
        // order in each come out the same, and a line that ran side to side still does,
        // since its cards only move further apart sideways.
        //
        // The reverse does not hold. A line between two rows ran up and down because its
        // cards were further apart down than across; widening the gap moves them further
        // across, and chosen afresh it would turn to leave by the side — a side-to-side
        // line the gap was never sized for. So each pair keeps the way it ran at the
        // first placement.
        var upright = new HashSet<(string, string)>();
        var column = ColumnGapFor(edges, laid, gaps.Column);
        if (column > gaps.Column)
        {
            upright = Upright(edges, laid);
            laid = Lay(workspace, view, nodes, elements, edges, card, gaps with { Column = column });
        }

        var (placedNodes, placedBoundaries, bands) = laid;

        var placedEdges = Route(edges, placedNodes, bands, upright);

        var width = placedNodes.Count == 0 ? 0 : placedNodes.Max(node => node.X + node.Width) + Margin;
        var height = placedNodes.Count == 0 ? 0 : placedNodes.Max(node => node.Y + node.Height) + Margin;

        // A boundary may reach past its last card, and an edge label may sit outside
        // both, so the canvas is the union rather than the cards alone.
        foreach (var boundary in placedBoundaries)
        {
            width = Math.Max(width, boundary.X + boundary.Width + Margin);
            height = Math.Max(height, boundary.Y + boundary.Height + Margin);
        }

        foreach (var band in bands)
        {
            width = Math.Max(width, band.Placed.X + band.Placed.Width + Margin);
            height = Math.Max(height, band.Placed.Y + band.Placed.Height + Margin);
        }

        return new C4Diagram(width, height, placedBoundaries, placedNodes, placedEdges)
        {
            Groups = [.. bands.Select(band => band.Placed)]
        };
    }

    // ---- cells -----------------------------------------------------------------

    /// <summary>The cards, frames and group bands of one placement.</summary>
    private sealed record Laid(List<C4PlacedNode> Nodes, List<C4PlacedBoundary> Boundaries, List<Band> Bands);

    /// <summary>Builds the cells, ranks them and places them at the given gaps.</summary>
    private static Laid Lay(
        C4Workspace workspace,
        C4View view,
        IReadOnlyList<C4Node> nodes,
        Dictionary<string, C4Element> elements,
        IReadOnlyList<C4VisibleRelationship> edges,
        CardSize card,
        Gaps gaps)
    {
        var cells = BuildCells(workspace, nodes, elements, card, gaps);

        // Bands set beside the picture take no row: ranking them would put whatever
        // they relate to on the rows round them, which is how the system came to sit
        // under its own capture sources.
        var beside = cells.Where(cell => cell.Group is not null && !cell.Members.Any(member => member.Node.Kind == C4ElementKind.Person)).ToList();
        var ranked = beside.Count == 0 ? cells : cells.Except(beside).ToList();

        AssignRanks(ranked, edges);
        Place(ranked, gaps);

        // The column of bands stands off the picture by the default gap whatever the
        // cards were spaced at: the widening is for the lines between cards, and a
        // line out to a band already has the offset's two gaps of room.
        PlaceBeside(beside, ranked, edges, gaps with { Column = ColumnGap });

        var placedNodes = new List<C4PlacedNode>();
        var placedBoundaries = new List<C4PlacedBoundary>();
        var bands = new List<Band>();

        foreach (var cell in cells)
        {
            if (cell.Group is not null)
            {
                bands.Add(new Band(
                    new C4PlacedGroup(
                        cell.Group,
                        cell.X,
                        cell.Y,
                        cell.Width,
                        cell.Height,
                        [.. cell.Members.Select(member => member.Node.Alias)]),
                    cell.Ids));
            }

            if (cell.Boundary is not null)
            {
                placedBoundaries.Add(new C4PlacedBoundary(
                    cell.Boundary.Id,
                    cell.Boundary.Name,
                    KindLabel(cell.Boundary.Kind),
                    cell.X,
                    cell.Y,
                    cell.Width,
                    cell.Height));
            }

            // The frames nested inside it, outer before inner, so each is painted over
            // the one round it.
            foreach (var frame in cell.Frames)
            {
                placedBoundaries.Add(new C4PlacedBoundary(
                    frame.Boundary.Id,
                    frame.Boundary.Name,
                    KindLabel(frame.Boundary.Kind),
                    cell.X + frame.X,
                    cell.Y + frame.Y,
                    frame.Width,
                    frame.Height));
            }

            foreach (var member in cell.Members)
            {
                placedNodes.Add(new C4PlacedNode(
                    member.Node,
                    member.Node.Alias,
                    cell.X + member.OffsetX,
                    cell.Y + member.OffsetY,
                    card.Width,
                    card.Height,
                    IsExternal(workspace, view, member.Node.ElementId)));
            }
        }

        return new Laid(placedNodes, placedBoundaries, bands);
    }

    /// <summary>
    /// The column gap that leaves each line running side to side between two cards
    /// visible past both ends of its label.
    /// <para>
    /// A label is drawn on its line, over a halo of the background, and the step badge
    /// above it is a little narrower. At the default gap a label of any length covered
    /// the whole of its line — four calls between two cards read as four captions with
    /// no lines at all — so the gap grows to the widest such label plus
    /// <see cref="VisibleLine"/> of line each side, for the arrowhead and the line
    /// leaving the card.
    /// </para>
    /// <para>
    /// Only a line that leaves one card's side and reaches the next card's side counts.
    /// One between the top and bottom sides runs the row gap, and one that has to go
    /// round a card in between is drawn as a detour, over or under the row, with all
    /// the room it needs. Capped at <see cref="MaxColumnGap"/>, so a sentence of a label
    /// does not stretch a view past what a pane can show; past the cap it covers more of
    /// its line.
    /// </para>
    /// </summary>
    private static double ColumnGapFor(IReadOnlyList<C4VisibleRelationship> edges, Laid laid, double gap)
    {
        var positions = laid.Nodes.ToDictionary(node => node.Node.ElementId, StringComparer.OrdinalIgnoreCase);
        var bundles = Bundle(edges, laid.Bands);
        var wanted = gap;

        foreach (var edge in edges)
        {
            if (bundles.ContainsKey(edge)) continue;
            if (!positions.TryGetValue(edge.FromId, out var from)) continue;
            if (!positions.TryGetValue(edge.ToId, out var to)) continue;
            if (ReferenceEquals(from, to)) continue;

            if (Stacked(from, to)) continue;
            var (x1, y1, x2, y2) = Anchors(from, to, 0, 1);

            var pull = Math.Abs(x2 - x1) * 0.45;
            var sign = Math.Sign(x2 - x1);
            var obstacles = laid.Nodes.Where(node => !ReferenceEquals(node, from) && !ReferenceEquals(node, to)).ToList();
            if (Crosses(x1, y1, x1 + sign * pull, y1, x2 - sign * pull, y2, x2, y2, obstacles)) continue;

            // Widening the gap by the shortfall widens the room between these two
            // sides by at least as much: there is at least one gap between them.
            var shortfall = LabelWidth(edge) + 2 * VisibleLine - Math.Abs(x2 - x1);
            wanted = Math.Max(wanted, gap + shortfall);
        }

        return Math.Min(wanted, Math.Max(gap, MaxColumnGap));
    }

    /// <summary>The pairs whose line runs between a top and a bottom side at this
    /// placement, which keep doing so however far the gap later moves them across.</summary>
    private static HashSet<(string, string)> Upright(IReadOnlyList<C4VisibleRelationship> edges, Laid laid)
    {
        var positions = laid.Nodes.ToDictionary(node => node.Node.ElementId, StringComparer.OrdinalIgnoreCase);
        var upright = new HashSet<(string, string)>();

        foreach (var edge in edges)
        {
            if (!positions.TryGetValue(edge.FromId, out var from)) continue;
            if (!positions.TryGetValue(edge.ToId, out var to)) continue;

            if (Stacked(from, to)) upright.Add(Pair(edge));
        }

        return upright;
    }

    /// <summary>How wide a relationship's label is drawn: the wider of its description
    /// and its bracketed technology, about 6px a character at the labels' 10.5px, plus
    /// the 2px halo each side the stylesheet paints behind the text. The SVG writer
    /// puts each on one line and never wraps it.</summary>
    private static double LabelWidth(C4VisibleRelationship edge)
    {
        var description = edge.Description?.Length ?? 0;
        var technology = string.IsNullOrWhiteSpace(edge.Technology) ? 0 : edge.Technology.Length + 2;

        return Math.Max(description, technology) * LabelCharacterWidth + LabelHalo;
    }

    /// <summary>The size every card of one layout is placed at.</summary>
    private readonly record struct CardSize(double Width, double Height);

    /// <summary>The space one layout leaves between two cells in a row and between two
    /// rows.</summary>
    private readonly record struct Gaps(double Column, double Row);

    /// <summary>A frame nested inside a cell's own, placed relative to the cell.</summary>
    private sealed record Frame(C4Element Boundary, double X, double Y, double Width, double Height);

    private sealed class Member
    {
        public required C4Node Node { get; init; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
    }

    /// <summary>A placed group band and the ids of the elements drawn in it.</summary>
    private sealed record Band(C4PlacedGroup Placed, IReadOnlySet<string> Ids);

    private sealed class Cell
    {
        public C4Element? Boundary { get; init; }

        /// <summary>The group this cell gathers, when it is a band rather than a card or
        /// a boundary.</summary>
        public string? Group { get; init; }

        public List<Member> Members { get; } = [];
        public double Width { get; set; }
        public double Height { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public int Rank { get; set; }
        public HashSet<string> Ids { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>With nested deployment nodes, what a frame holds before it is
        /// flattened: a cell per card and a cell per frame inside it, in the order the
        /// model declared them, each at <see cref="LocalX"/>, <see cref="LocalY"/>
        /// inside this one.</summary>
        public List<Cell> Children { get; } = [];
        public double LocalX { get; set; }
        public double LocalY { get; set; }

        /// <summary>The frames nested inside this cell's own, outer first.</summary>
        public List<Frame> Frames { get; } = [];
    }

    /// <summary>
    /// Groups the drawn cards into cells: one per boundary, plus one per card that is
    /// in no boundary - or one per model group for the cards in no boundary that a
    /// <c>group</c> block gathered.
    /// <para>
    /// A boundary is an element the view draws something <em>inside</em> — the same
    /// test the mermaid writer makes when it chooses between a frame and a card, so the
    /// two renderings never disagree about which is which.
    /// </para>
    /// </summary>
    private static List<Cell> BuildCells(
        C4Workspace workspace,
        IReadOnlyList<C4Node> nodes,
        Dictionary<string, C4Element> elements,
        CardSize card,
        Gaps gaps)
    {
        var boundaries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in elements.Values)
        {
            if (element.ParentId is not null && elements.ContainsKey(element.ParentId)) boundaries.Add(element.ParentId);
        }

        var cells = new List<Cell>();
        var byBoundary = new Dictionary<string, Cell>(StringComparer.OrdinalIgnoreCase);
        var byGroup = new Dictionary<string, Cell>(StringComparer.Ordinal);

        // The element each card is drawn for, by the card's alias. A deployment
        // instance's node carries the id of the container it instantiates, so looking
        // the card up by that id found the container, whose parent is its system and
        // never the deployment node the instance sits in: the instance came out as a
        // bare card and the node around it was not drawn at all.
        var drawn = elements.Values
            .GroupBy(element => C4MermaidWriter.AliasOf(element.Id), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            // A boundary is drawn as a frame, never as a card of its own.
            if (boundaries.Contains(node.ElementId)) continue;

            var element = drawn.GetValueOrDefault(node.Alias) ?? elements.GetValueOrDefault(node.ElementId);
            var parent = element?.ParentId;

            if (parent is not null && boundaries.Contains(parent) && Nests(parent))
            {
                var leaf = new Cell();
                leaf.Members.Add(new Member { Node = node });
                FrameFor(parent).Children.Add(leaf);
                continue;
            }

            if (parent is not null && boundaries.Contains(parent))
            {
                if (!byBoundary.TryGetValue(parent, out var cell))
                {
                    cell = new Cell { Boundary = workspace.Element(parent) };
                    byBoundary[parent] = cell;
                    cells.Add(cell);
                }

                cell.Members.Add(new Member { Node = node });
                cell.Ids.Add(node.ElementId);
                continue;
            }

            // A band sits where its first member would have, so the rest of the row
            // keeps the order the model declared it in.
            if (element?.Group is { } group && !string.IsNullOrWhiteSpace(group))
            {
                if (!byGroup.TryGetValue(group, out var band))
                {
                    band = new Cell { Group = group };
                    byGroup[group] = band;
                    cells.Add(band);
                }

                band.Members.Add(new Member { Node = node });
                band.Ids.Add(node.ElementId);
                continue;
            }

            var own = new Cell();
            own.Members.Add(new Member { Node = node });
            own.Ids.Add(node.ElementId);
            cells.Add(own);
        }

        foreach (var cell in cells)
        {
            if (cell.Children.Count == 0)
            {
                Size(cell, card, gaps);
                continue;
            }

            SizeNested(cell, card, gaps);
            Flatten(cell, cell, 0, 0);
        }

        return cells;

        // A frame is nested only where it and what it sits in are both deployment
        // nodes; every other frame is drawn the one level deep it always was.
        bool Nests(string boundaryId) =>
            elements.GetValueOrDefault(boundaryId)?.Kind == C4ElementKind.DeploymentNode;

        // The cell of a nested frame, made the first time a card inside it is met and
        // put inside the frame round it - or among the top-level cells, where nothing
        // round it is drawn - so every level keeps the order the model declared.
        Cell FrameFor(string boundaryId)
        {
            if (byBoundary.TryGetValue(boundaryId, out var existing)) return existing;

            var frame = new Cell { Boundary = workspace.Element(boundaryId) };
            byBoundary[boundaryId] = frame;

            var outer = elements.GetValueOrDefault(boundaryId)?.ParentId;
            if (outer is not null && boundaries.Contains(outer) && Nests(outer)) FrameFor(outer).Children.Add(frame);
            else cells.Add(frame);

            return frame;
        }
    }

    /// <summary>
    /// Sizes a frame that holds frames as well as cards, inside out: each child is
    /// sized first, then the children are wrapped into rows the way a boundary's cards
    /// are - two to a row where any of them is a frame - each row as tall as its
    /// tallest child. With cards alone it comes to the same grid <see cref="Size"/>
    /// lays out.
    /// </summary>
    private static void SizeNested(Cell cell, CardSize card, Gaps gaps)
    {
        foreach (var child in cell.Children)
        {
            if (child.Children.Count > 0)
            {
                SizeNested(child, card, gaps);
            }
            else
            {
                child.Width = card.Width;
                child.Height = card.Height;
            }
        }

        var holdsFrames = cell.Children.Any(child => child.Children.Count > 0);
        var columns = Math.Min(holdsFrames ? NestedColumns : BoundaryColumns, cell.Children.Count);
        var y = BoundaryPadding + BoundaryHeader;
        var widest = 0d;

        foreach (var row in cell.Children.Chunk(columns))
        {
            var x = BoundaryPadding;

            foreach (var child in row)
            {
                child.LocalX = x;
                child.LocalY = y;
                x += child.Width + gaps.Column;
            }

            widest = Math.Max(widest, x - gaps.Column - BoundaryPadding);
            y += row.Max(child => child.Height) + gaps.Row / 2;
        }

        cell.Width = BoundaryPadding * 2 + widest;
        cell.Height = y - gaps.Row / 2 + BoundaryPadding;
    }

    /// <summary>Moves a nested frame's cards and frames onto the top-level cell, placed
    /// relative to it, so the rest of the layout handles it as one cell like any other.</summary>
    private static void Flatten(Cell top, Cell cell, double x, double y)
    {
        foreach (var child in cell.Children)
        {
            var childX = x + child.LocalX;
            var childY = y + child.LocalY;

            if (child.Children.Count > 0)
            {
                if (child.Boundary is not null) top.Frames.Add(new Frame(child.Boundary, childX, childY, child.Width, child.Height));
                Flatten(top, child, childX, childY);
                continue;
            }

            var member = child.Members[0];
            top.Members.Add(new Member { Node = member.Node, OffsetX = childX, OffsetY = childY });
            top.Ids.Add(member.Node.ElementId);
        }
    }

    /// <summary>Sizes a cell and places its members inside it: a bare card is its own
    /// size, a boundary wraps its cards into a grid with room for its label, and a
    /// group band stacks its cards in one column under its name.</summary>
    private static void Size(Cell cell, CardSize card, Gaps gaps)
    {
        var (width, height) = (card.Width, card.Height);

        if (cell.Group is not null)
        {
            // One column, as the design's landscape draws it: a band reads as a short
            // list under a heading, and a column keeps a row of bands as narrow as a
            // row of cards.
            for (var index = 0; index < cell.Members.Count; index++)
            {
                cell.Members[index].OffsetX = GroupPadding;
                cell.Members[index].OffsetY = GroupPadding + GroupHeader + index * (height + GroupGap);
            }

            cell.Width = GroupPadding * 2 + width;
            cell.Height = GroupPadding * 2 + GroupHeader + cell.Members.Count * height + (cell.Members.Count - 1) * GroupGap;
            return;
        }

        if (cell.Boundary is null)
        {
            cell.Width = width;
            cell.Height = height;
            cell.Members[0].OffsetX = 0;
            cell.Members[0].OffsetY = 0;
            return;
        }

        var columns = Math.Min(BoundaryColumns, cell.Members.Count);
        var rows = (int)Math.Ceiling(cell.Members.Count / (double)columns);

        for (var index = 0; index < cell.Members.Count; index++)
        {
            var column = index % columns;
            var row = index / columns;

            cell.Members[index].OffsetX = BoundaryPadding + column * (width + gaps.Column);
            cell.Members[index].OffsetY = BoundaryPadding + BoundaryHeader + row * (height + gaps.Row / 2);
        }

        cell.Width = BoundaryPadding * 2 + columns * width + (columns - 1) * gaps.Column;
        cell.Height = BoundaryPadding * 2 + BoundaryHeader + rows * height + (rows - 1) * (gaps.Row / 2);
    }

    // ---- ranking ---------------------------------------------------------------

    /// <summary>
    /// Puts each cell on a row.
    /// <para>
    /// A longest-path layering over the edge graph, which gives the reading a C4
    /// diagram is supposed to have: whoever starts things at the top, what they use
    /// under them, what that depends on under that. People are pinned to the top row
    /// even when nothing points at them, because an actor below the system it uses
    /// reads as though the system calls the person.
    /// </para>
    /// <para>
    /// Cycles are broken by simply not revisiting a cell. A cycle in a C4 model is
    /// ordinary — two containers that call each other — and the layering only has to
    /// be stable and readable, not canonical.
    /// </para>
    /// </summary>
    private static void AssignRanks(List<Cell> cells, IReadOnlyList<C4VisibleRelationship> edges)
    {
        var owner = new Dictionary<string, Cell>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in cells)
        {
            foreach (var id in cell.Ids) owner[id] = cell;
        }

        var outgoing = new Dictionary<Cell, List<Cell>>();
        var incoming = new Dictionary<Cell, int>();
        foreach (var cell in cells)
        {
            outgoing[cell] = [];
            incoming[cell] = 0;
        }

        foreach (var edge in edges)
        {
            if (!owner.TryGetValue(edge.FromId, out var from)) continue;
            if (!owner.TryGetValue(edge.ToId, out var to)) continue;
            if (ReferenceEquals(from, to)) continue;

            outgoing[from].Add(to);
            incoming[to]++;
        }

        // Sources first: a person, or anything nothing points at.
        var queue = new Queue<Cell>();
        foreach (var cell in cells)
        {
            // A band holding a person is pinned like the person, wherever in the band
            // the person was declared.
            var isPerson = cell.Group is not null
                ? cell.Members.Any(member => member.Node.Kind == C4ElementKind.Person)
                : cell.Boundary is null && cell.Members[0].Node.Kind == C4ElementKind.Person;
            if (isPerson || incoming[cell] == 0)
            {
                cell.Rank = 0;
                queue.Enqueue(cell);
            }
            else
            {
                cell.Rank = -1;
            }
        }

        // Nothing was a source, so the graph is one cycle. Seed it with the first
        // cell rather than leaving every rank at -1.
        if (queue.Count == 0 && cells.Count > 0)
        {
            cells[0].Rank = 0;
            queue.Enqueue(cells[0]);
        }

        var guard = 0;
        while (queue.Count > 0 && guard++ < cells.Count * 8)
        {
            var cell = queue.Dequeue();

            foreach (var next in outgoing[cell])
            {
                var wanted = cell.Rank + 1;
                if (next.Rank >= wanted) continue;

                next.Rank = wanted;
                queue.Enqueue(next);
            }
        }

        // Anything the walk never reached — an isolated cell in a cycle — goes on the
        // bottom row rather than at rank -1, which would place it above everything.
        var deepest = cells.Count == 0 ? 0 : cells.Max(cell => cell.Rank);
        foreach (var cell in cells)
        {
            if (cell.Rank < 0) cell.Rank = deepest + 1;
        }
    }

    // ---- placement -------------------------------------------------------------

    /// <summary>Places each row left to right in declaration order, and centres the
    /// rows on each other so the picture reads down a spine rather than off to one
    /// side.</summary>
    private static void Place(List<Cell> cells, Gaps gaps)
    {
        var rows = cells
            .GroupBy(cell => cell.Rank)
            .OrderBy(group => group.Key)
            .ToList();

        var widths = rows
            .Select(row => row.Sum(cell => cell.Width) + Math.Max(0, row.Count() - 1) * gaps.Column)
            .ToList();

        var widest = widths.Count == 0 ? 0 : widths.Max();
        var y = Margin;

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index].ToList();
            var x = Margin + (widest - widths[index]) / 2;
            var tallest = row.Max(cell => cell.Height);

            foreach (var cell in row)
            {
                cell.X = x;

                // Cards in a row sit on a shared centre line, so a boundary beside a
                // single card does not drag that card to the top of the row.
                cell.Y = y + (tallest - cell.Height) / 2;
                x += cell.Width + gaps.Column;
            }

            y += tallest + gaps.Row;
        }
    }

    /// <summary>
    /// Stacks the bands in one column to the right of the picture, as the design's
    /// landscape draws them: centred on the cell with the most relationships into them -
    /// the system the picture is about - and clear of every cell whose rows the column
    /// spans.
    /// </summary>
    private static void PlaceBeside(
        List<Cell> bands,
        List<Cell> placed,
        IReadOnlyList<C4VisibleRelationship> edges,
        Gaps gaps)
    {
        if (bands.Count == 0) return;

        var height = bands.Sum(band => band.Height) + (bands.Count - 1) * BesideBandGap;

        var inBands = new HashSet<string>(bands.SelectMany(band => band.Ids), StringComparer.OrdinalIgnoreCase);
        var anchor = placed
            .Select(cell => (Cell: cell, Count: edges.Count(edge =>
                (cell.Ids.Contains(edge.FromId) && inBands.Contains(edge.ToId))
                || (cell.Ids.Contains(edge.ToId) && inBands.Contains(edge.FromId)))))
            .Where(candidate => candidate.Count > 0)
            .OrderByDescending(candidate => candidate.Count)
            .Select(candidate => candidate.Cell)
            .FirstOrDefault();

        var middle = anchor is not null ? anchor.Y + anchor.Height / 2
            : placed.Count > 0 ? (placed.Min(cell => cell.Y) + placed.Max(cell => cell.Y + cell.Height)) / 2
            : Margin + height / 2;

        var top = Math.Max(Margin, middle - height / 2);
        var bottom = top + height;

        var reach = placed
            .Where(cell => ReferenceEquals(cell, anchor) || (cell.Y < bottom && cell.Y + cell.Height > top))
            .Select(cell => cell.X + cell.Width)
            .DefaultIfEmpty(double.NaN)
            .Max();

        var x = double.IsNaN(reach) ? Margin : reach + gaps.Column * BesideOffset;
        var y = top;

        foreach (var band in bands)
        {
            band.X = x;
            band.Y = y;
            y += band.Height + BesideBandGap;
        }
    }

    // ---- edges -----------------------------------------------------------------

    /// <summary>
    /// Routes each edge as a cubic curve between the two cards' nearest sides.
    /// <para>
    /// Curved for two reasons. Two edges between different cards in the same pair of
    /// rows fall exactly on top of each other as straight lines, and a curve leaving a
    /// card vertically makes the direction readable where a diagonal does not.
    /// </para>
    /// <para>
    /// A curve does nothing for two edges between the same pair of cards: they leave
    /// and reach the same points, so they are one line with the labels stacked on it.
    /// A dynamic view does that whenever one element calls another twice. Each such
    /// edge gets its own lane along the facing sides instead, and with it its own line,
    /// arrowhead and label.
    /// </para>
    /// </summary>
    private static List<C4PlacedEdge> Route(
        IReadOnlyList<C4VisibleRelationship> edges,
        List<C4PlacedNode> placed,
        List<Band> bands,
        IReadOnlySet<(string, string)> upright)
    {
        var positions = placed.ToDictionary(node => node.Node.ElementId, StringComparer.OrdinalIgnoreCase);
        var routed = new List<C4PlacedEdge>();
        var bundles = Bundle(edges, bands);
        var drawnBundles = new HashSet<EdgeBundle>(ReferenceEqualityComparer.Instance);
        var laneCounts = LaneCounts(edges, bundles);
        var lanesTaken = new Dictionary<(string, string), int>();

        foreach (var edge in edges)
        {
            if (!positions.TryGetValue(edge.FromId, out var from)) continue;
            if (!positions.TryGetValue(edge.ToId, out var to)) continue;

            var bundle = bundles.GetValueOrDefault(edge);
            if (bundle is not null)
            {
                // Drawn once, at the first of its relationships, between the other end
                // and the band itself; the rest of the bundle is that same line.
                if (!drawnBundles.Add(bundle)) continue;

                if (bundle.Inward) to = BandAsCard(bundle.Band, to);
                else from = BandAsCard(bundle.Band, from);
            }

            var obstacles = placed
                .Where(node => !ReferenceEquals(node, from) && !ReferenceEquals(node, to))
                .ToList();

            var label = bundle is null ? edge.Description : bundle.Description;
            var technology = bundle is null ? edge.Technology : bundle.Technology;
            var group = bundle?.Band.Placed.Name;

            // Lanes are counted out in drawing order, so the first step between a pair
            // takes the top or left lane whichever way it runs.
            var lane = 0;
            var laneCount = 1;
            var keepUpright = false;
            if (bundle is null)
            {
                var pair = Pair(edge);
                laneCount = laneCounts[pair];
                lane = lanesTaken.GetValueOrDefault(pair);
                lanesTaken[pair] = lane + 1;
                keepUpright = upright.Contains(pair);
            }

            var (x1, y1, x2, y2) = Anchors(from, to, lane, laneCount, keepUpright);

            // The control points pull straight out of the side the edge left, which is
            // what gives the curve its direction rather than a lazy diagonal bow.
            //
            // Which sides those are is the test Anchors made, between the centres —
            // not the distance between the anchors it returned. The two disagree for a
            // band beside the system: further right than below centre to centre, so it
            // is joined side to side, but further below than right once the widths are
            // taken off, and a pull worked out from that ran the line down onto the
            // band's left edge with its arrowhead pointing at the floor.
            var vertical = keepUpright || Stacked(from, to);
            var pull = vertical ? Math.Abs(y2 - y1) * 0.45 : Math.Abs(x2 - x1) * 0.45;

            var c1x = vertical ? x1 : x1 + Math.Sign(x2 - x1) * pull;
            var c1y = vertical ? y1 + Math.Sign(y2 - y1) * pull : y1;
            var c2x = vertical ? x2 : x2 - Math.Sign(x2 - x1) * pull;
            var c2y = vertical ? y2 - Math.Sign(y2 - y1) * pull : y2;

            // A line drawn through a card is worse than a longer line drawn around it.
            // Two cards in the same row with a third between them is the ordinary case
            // — the direct route crosses the middle card, and takes the edge's label
            // through it too — and the layered layout makes it common rather than rare.
            //
            // Each way round is tried and checked, rather than the first one being
            // taken on faith. A detour is only an improvement if it is clear itself,
            // and going over the top can just as easily land on something as going
            // straight through did.
            //
            // The sides that face each other across the other axis come before any of
            // that. A card low in a column beside the system is further below it than
            // right of it, so its anchors are the system's bottom and the card's top:
            // the curve either ran down the column through the cards above it, and every
            // detour ends on a top or bottom edge too, or it missed them and still put
            // the arrowhead sideways onto the card's top — or onto a band's top, between
            // two of its cards — rather than on the side that faces the line's source.
            //
            // Only a top or bottom anchor gives way to a clear facing side unasked. An
            // edge already on facing sides keeps them unless its curve hits something.
            var crosses = Crosses(x1, y1, c1x, c1y, c2x, c2y, x2, y2, obstacles);

            //
            // Not for a pair with several lanes, which the facing curve would put back
            // on one line, nor for one held upright after the gap widened, which it
            // would turn into the side-to-side line the gap was never sized for.
            if ((vertical || crosses)
                && laneCount == 1
                && !keepUpright
                && Facing(from, to) is { } taken
                && !Crosses(taken.X1, taken.Y1, taken.C1X, taken.C1Y, taken.C2X, taken.C2Y, taken.X2, taken.Y2, obstacles))
            {
                (x1, y1, c1x, c1y, c2x, c2y, x2, y2) =
                    (taken.X1, taken.Y1, taken.C1X, taken.C1Y, taken.C2X, taken.C2Y, taken.X2, taken.Y2);
            }
            else if (crosses)
            {
                var clear = false;

                // A detour leaves and enters by the top and bottom sides, so its lane is a
                // shift along them, and a run further out than the lane inside it: the
                // first lane innermost over the top, the last innermost underneath.
                var shift = Lane(lane, laneCount, Math.Min(from.Width, to.Width));
                var over = lane * DetourLaneSpacing;
                var under = (laneCount - 1 - lane) * DetourLaneSpacing;

                // A detour is checked against its own two cards as well. Each end sits
                // on its card's edge, which the check's inset keeps from counting, but
                // a curve that leaves one card's top and comes down on a card below it
                // can swing back across the card it left — the Order to Money line on
                // the Code level's Order tab went over its line and down through
                // Order's own corner — and the obstacles leave both cards out.
                var ends = new List<C4PlacedNode>(obstacles.Count + 2) { from, to };
                ends.AddRange(obstacles);

                foreach (var candidate in Detours(from, to, obstacles, vertical, shift, over, under))
                {
                    if (Crosses(candidate.X1, candidate.Y1, candidate.C1X, candidate.C1Y, candidate.C2X, candidate.C2Y, candidate.X2, candidate.Y2, ends)) continue;

                    (x1, y1, c1x, c1y, c2x, c2y, x2, y2) =
                        (candidate.X1, candidate.Y1, candidate.C1X, candidate.C1Y, candidate.C2X, candidate.C2Y, candidate.X2, candidate.Y2);

                    clear = true;
                    break;
                }

                // No curve misses everything, so the edge is routed along the gaps
                // instead. That happens where the cards are in a grid — a component view
                // is one — and an edge has to pass a row, then a column, then another
                // row: no single curve has enough bends in it to do that.
                //
                // The router knows nothing of lanes, so two calls between one pair that
                // both end up here still share a line. It is the rare case — a pair the
                // grid separates, called more than once — and the router walks a grid of
                // fixed points that a lane would have to be threaded through.
                if (!clear)
                {
                    var around = C4Router.Around(from, to, obstacles);

                    if (around is not null)
                    {
                        var (aroundX, aroundY) = C4Router.Midpoint(around);

                        routed.Add(new C4PlacedEdge(
                            from.Alias,
                            to.Alias,
                            C4Router.Path(around),
                            label,
                            technology,
                            edge.Order,
                            aroundX,
                            aroundY)
                        { Group = group });

                        continue;
                    }
                }
            }

            var path = string.Create(
                CultureInfo.InvariantCulture,
                $"M {x1:0.##} {y1:0.##} C {c1x:0.##} {c1y:0.##}, {c2x:0.##} {c2y:0.##}, {x2:0.##} {y2:0.##}");

            // The label sits on the curve rather than between the endpoints. On a
            // detour those are very different places, and the midpoint of a route that
            // arcs over a card is exactly on top of that card — which is the thing the
            // detour was drawn to avoid.
            var (labelX, labelY) = Midpoint(x1, y1, c1x, c1y, c2x, c2y, x2, y2);

            routed.Add(new C4PlacedEdge(
                from.Alias,
                to.Alias,
                path,
                label,
                technology,
                edge.Order,
                labelX,
                labelY)
            { Group = group });
        }

        return Spread(routed, placed);
    }

    /// <summary>
    /// Several relationships between one element and members of one group band, drawn
    /// as a single line to the band.
    /// <para>
    /// <paramref name="Inward"/> when the line runs from the element into the band. Its
    /// label is the relationships' own when they all say the same thing, and their count
    /// when they differ: a band's line stands for the set, and any one member's wording
    /// would be wrong for the rest.
    /// </para>
    /// </summary>
    private sealed record EdgeBundle(Band Band, bool Inward, string? Description, string? Technology);

    /// <summary>
    /// Which relationships are drawn once, to a band.
    /// <para>
    /// Those that join one element outside a band to two or more different members of
    /// it, in the same direction. One relationship to one member stays its own line to
    /// that card, because there is nothing to fold into it. A numbered step is never
    /// folded: a dynamic view plays its arrows one by one, and a shared line could not
    /// say which step it was.
    /// </para>
    /// </summary>
    private static Dictionary<C4VisibleRelationship, EdgeBundle> Bundle(
        IReadOnlyList<C4VisibleRelationship> edges,
        List<Band> bands)
    {
        var bundled = new Dictionary<C4VisibleRelationship, EdgeBundle>(ReferenceEqualityComparer.Instance);
        if (bands.Count == 0) return bundled;

        Band? BandOf(string id) => bands.FirstOrDefault(band => band.Ids.Contains(id));

        var candidates = new List<(C4VisibleRelationship Edge, Band Band, bool Inward, string Other, string Member)>();

        foreach (var edge in edges)
        {
            if (edge.Order is not null) continue;

            var fromBand = BandOf(edge.FromId);
            var toBand = BandOf(edge.ToId);
            if (ReferenceEquals(fromBand, toBand)) continue;

            if (toBand is not null) candidates.Add((edge, toBand, true, edge.FromId, edge.ToId));
            else if (fromBand is not null) candidates.Add((edge, fromBand, false, edge.ToId, edge.FromId));
        }

        var sets = candidates.GroupBy(
            candidate => (candidate.Band, candidate.Inward, Other: candidate.Other.ToUpperInvariant()));

        foreach (var set in sets)
        {
            var members = set.Select(candidate => candidate.Member).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (members < 2) continue;

            var descriptions = set.Select(candidate => candidate.Edge.Description).Distinct(StringComparer.Ordinal).ToList();
            var technologies = set.Select(candidate => candidate.Edge.Technology).Distinct(StringComparer.Ordinal).ToList();

            // When the relationships say different things no one wording is right for
            // the rest, so the line says how many it stands for.
            var bundle = new EdgeBundle(
                set.Key.Band,
                set.Key.Inward,
                descriptions.Count == 1 ? descriptions[0] : string.Create(CultureInfo.InvariantCulture, $"{set.Count()} relationships"),
                technologies.Count == 1 ? technologies[0] : null);

            foreach (var candidate in set) bundled[candidate.Edge] = bundle;
        }

        return bundled;
    }

    /// <summary>The band drawn as though it were one big card, so the edge routing
    /// can anchor a line on its sides the way it anchors one on a card's.</summary>
    private static C4PlacedNode BandAsCard(Band band, C4PlacedNode member) =>
        new(member.Node,
            GroupAlias(band.Placed.Name),
            band.Placed.X,
            band.Placed.Y,
            band.Placed.Width,
            band.Placed.Height,
            External: false);

    /// <summary>The alias an edge drawn to a band names as its end. Never a card's
    /// alias: those are model identifiers, which cannot carry a space or a colon.</summary>
    public static string GroupAlias(string name) => $"group:{name}";

    /// <summary>
    /// Every way round the thing that was in the way, in the order worth trying.
    /// <para>
    /// Over the top first for a horizontal edge and out to the roomier side first for
    /// a vertical one, then the opposite, then wider versions of both. The caller
    /// takes the first that is actually clear — a detour that lands on a different
    /// card is not an improvement, and picking one without checking was how the
    /// landscape ended up with an edge through <c>Email / IMAP</c>.
    /// </para>
    /// <para>
    /// The endpoints stay on the cards they belong to throughout: a detour changes the
    /// path, never what it connects, so the arrowhead always lands where it should.
    /// </para>
    /// <para>
    /// <paramref name="shift"/> is the edge's lane. It moves both ends along their
    /// sides and the run between them by the same amount, so two calls between one pair
    /// detour side by side rather than on one line. Which way round is tried is still
    /// decided from the cards, so every lane of a pair takes the same way round.
    /// </para>
    /// <para>
    /// Where the run lies above or below the cards, the lane only ever moves it further
    /// out: by <paramref name="over"/> above them and <paramref name="under"/> below,
    /// never less than nothing. Moving it by the shift alone took the outer lanes of four
    /// calls further in than the clearance kept them out, and over the top of their own
    /// card — which the crossing check never sees, because a card is not in its own way.
    /// </para>
    /// </summary>
    private static IEnumerable<EdgePath> Detours(
        C4PlacedNode from,
        C4PlacedNode to,
        List<C4PlacedNode> obstacles,
        bool vertical,
        double shift,
        double over,
        double under)
    {
        var fromCx = from.X + from.Width / 2;
        var toCx = to.X + to.Width / 2;
        var fromX = fromCx + shift;
        var toX = toCx + shift;
        var fromCy = from.Y + from.Height / 2;
        var toCy = to.Y + to.Height / 2;

        var left = Math.Min(fromCx, toCx);
        var right = Math.Max(fromCx, toCx);
        var top = Math.Min(fromCy, toCy);
        var bottom = Math.Max(fromCy, toCy);

        var across = obstacles.Where(node => node.X + node.Width > left && node.X < right).ToList();
        var between = obstacles.Where(node => node.Y + node.Height > top && node.Y < bottom).ToList();

        var ceiling = across.Select(node => node.Y).DefaultIfEmpty(Math.Min(from.Y, to.Y)).Min();
        var floor = across.Select(node => node.Y + node.Height).DefaultIfEmpty(Math.Max(from.Y + from.Height, to.Y + to.Height)).Max();
        var leftEdge = between.Select(node => node.X).DefaultIfEmpty(Math.Min(from.X, to.X)).Min();
        var rightEdge = between.Select(node => node.X + node.Width).DefaultIfEmpty(Math.Max(from.X + from.Width, to.X + to.Width)).Max();

        EdgePath Over(double clearance)
        {
            var apex = Math.Min(ceiling, Math.Min(from.Y, to.Y)) - clearance - over;
            return new EdgePath(fromX, from.Y, fromX, apex, toX, apex, toX, to.Y);
        }

        EdgePath Under(double clearance)
        {
            var apex = Math.Max(floor, Math.Max(from.Y + from.Height, to.Y + to.Height)) + clearance + under;
            return new EdgePath(fromX, from.Y + from.Height, fromX, apex, toX, apex, toX, to.Y + to.Height);
        }

        // Two ways to use a lane, because the obvious one does not hold it.
        //
        // Beside swings towards the lane straight away, which reads well when the lane
        // lies between the two cards. Through goes down the lane first and turns late.
        // A corridor between two cards in a row is about forty pixels wide and the edge
        // crossing it travels several hundred sideways, so a curve that starts turning
        // at the top has left the corridor long before it is past the row — which is
        // exactly how the line from the actor came to be drawn across Email / IMAP.
        EdgePath Beside(double lane)
        {
            var startY = toCy > fromCy ? from.Y + from.Height : from.Y;
            var endY = toCy > fromCy ? to.Y : to.Y + to.Height;
            return new EdgePath(fromX, startY, lane + shift, startY, lane + shift, endY, toX, endY);
        }

        // Runs at a given height, leaving and entering each card by whichever of its
        // edges faces that height — so a lane above the pair is joined top-to-top and
        // one below it bottom-to-bottom, and the line never doubles back through a card
        // to reach its own end.
        EdgePath Along(double lane)
        {
            var startY = lane > fromCy ? from.Y + from.Height : from.Y;
            var endY = lane > toCy ? to.Y + to.Height : to.Y;

            // Out, the same as Over and Under, where the corridor lies above or below
            // both cards. One between them has a card on each side, so there is no out;
            // the lane moves it by the shift alone.
            var at = lane < Math.Min(fromCy, toCy) ? lane - over
                : lane > Math.Max(fromCy, toCy) ? lane + under
                : lane + shift;

            return new EdgePath(fromX, startY, fromX, at, toX, at, toX, endY);
        }

        EdgePath Through(double lane)
        {
            var startY = toCy > fromCy ? from.Y + from.Height : from.Y;
            var endY = toCy > fromCy ? to.Y : to.Y + to.Height;
            return new EdgePath(fromX, startY, lane + shift, endY, lane + shift, endY, toX, endY);
        }

        // Every edge is offered both families, in the order its own shape prefers.
        //
        // Which family suits an edge is a matter of degree, not a category: the one
        // from the actor down into the frame is a few pixels wider than it is tall, so
        // it counted as horizontal, was offered only the arcs — and every arc landed on
        // something, because it has a whole row to cross. What it needed was a corridor
        // between two cards in that row, which it was never shown. Offering both, in a
        // sensible order, costs one more pass and removes the cliff entirely.
        var overFirst = !vertical;

        var arcs = new List<EdgePath>();

        // The band between two rows before a clearance above everything. Two cards in
        // one row reach each other through the gap under that row; lifting the line
        // over the tallest card on the page instead sends its two ends straight down
        // through whatever happens to sit above them.
        foreach (var lane in Corridors(across.Select(node => (node.Y, node.Y + node.Height)), (from.Y + to.Y) / 2))
        {
            arcs.Add(Along(lane));
        }

        arcs.Add(Over(34));
        arcs.Add(Under(34));
        arcs.Add(Over(78));
        arcs.Add(Under(78));

        var goRight = Math.Abs(rightEdge - right) <= Math.Abs(left - leftEdge);
        var sides = new List<EdgePath>();

        // Through a gap before round the outside. A row of boxes is mostly gaps, and
        // crossing one costs a fraction of the distance going round seven cards does.
        foreach (var lane in Corridors(between.Select(node => (node.X, node.X + node.Width)), (fromCx + toCx) / 2))
        {
            sides.Add(Through(lane));
            sides.Add(Beside(lane));
        }

        sides.Add(Through(goRight ? rightEdge + 34 : leftEdge - 34));
        sides.Add(Beside(goRight ? rightEdge + 34 : leftEdge - 34));
        sides.Add(Through(goRight ? leftEdge - 34 : rightEdge + 34));
        sides.Add(Beside(goRight ? leftEdge - 34 : rightEdge + 34));
        sides.Add(Through(goRight ? rightEdge + 88 : leftEdge - 88));
        sides.Add(Beside(goRight ? rightEdge + 88 : leftEdge - 88));
        sides.Add(Through(goRight ? leftEdge - 88 : rightEdge + 88));
        sides.Add(Beside(goRight ? leftEdge - 88 : rightEdge + 88));

        foreach (var candidate in overFirst ? arcs.Concat(sides) : sides.Concat(arcs))
        {
            yield return candidate;
        }
    }

    /// <summary>
    /// The middles of the clear gaps between a set of spans, nearest first.
    /// <para>
    /// A row of boxes is mostly gaps, and a line crossing the row through one of them
    /// travels a fraction of the distance it would going round the outside — which on
    /// a seven-card row is most of the width of the picture. Ordered by how far each
    /// corridor is from where the line wanted to go, so the detour taken is the
    /// smallest one that works.
    /// </para>
    /// <para>
    /// Takes spans rather than cards because both axes need it. Sideways it finds the
    /// gaps between cards in a row; downwards it finds the band between two rows, which
    /// is where an edge joining two cards in the same row belongs — arcing clear of the
    /// tallest card on the page instead put the line through whatever sat directly
    /// above its own ends.
    /// </para>
    /// <para>
    /// Spans are merged before the gaps are read, so two cards that overlap on this
    /// axis — the whole of a row, seen sideways-on — count once rather than reporting
    /// the space between their leading edges as a corridor.
    /// </para>
    /// <para>
    /// A gap narrower than a card's own margin is skipped: threading a line through it
    /// would clear both boxes by the width of the line and read as touching them.
    /// </para>
    /// </summary>
    private static IEnumerable<double> Corridors(IEnumerable<(double Start, double End)> spans, double preferred)
    {
        const double narrowest = 30;

        var ordered = spans.OrderBy(span => span.Start).ToList();
        var lanes = new List<double>();
        var reach = double.NegativeInfinity;

        foreach (var span in ordered)
        {
            if (reach > double.NegativeInfinity && span.Start - reach >= narrowest)
            {
                lanes.Add((reach + span.Start) / 2);
            }

            reach = Math.Max(reach, span.End);
        }

        return lanes.OrderBy(lane => Math.Abs(lane - preferred));
    }

    /// <summary>One candidate path: its two ends and its two control points.</summary>
    private readonly record struct EdgePath(
        double X1, double Y1,
        double C1X, double C1Y,
        double C2X, double C2Y,
        double X2, double Y2);

    /// <summary>
    /// Whether a curve passes through any card that is not one of its own ends.
    /// <para>
    /// Sampled along the curve rather than solved. A cubic against a rectangle has a
    /// closed form and it is not worth writing: these are twenty-odd boxes on a page
    /// and the samples are a hundred-odd points.
    /// </para>
    /// <para>
    /// A hundred-odd rather than a few dozen because a wide detour is long: the one
    /// from the actor round the right of the container view runs some two thousand
    /// pixels, and at twenty-eight samples it stepped clean over the corner of
    /// <c>External Sources</c> it cut through.
    /// </para>
    /// </summary>
    private static bool Crosses(
        double x1, double y1,
        double c1x, double c1y,
        double c2x, double c2y,
        double x2, double y2,
        List<C4PlacedNode> obstacles)
    {
        if (obstacles.Count == 0) return false;

        const int samples = 120;
        const double inset = 4;

        for (var step = 1; step < samples; step++)
        {
            var t = step / (double)samples;
            var (px, py) = Point(t, x1, y1, c1x, c1y, c2x, c2y, x2, y2);

            foreach (var node in obstacles)
            {
                if (px > node.X + inset && px < node.X + node.Width - inset
                    && py > node.Y + inset && py < node.Y + node.Height - inset)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A point on the cubic at <paramref name="t"/>.</summary>
    private static (double X, double Y) Point(
        double t,
        double x1, double y1,
        double c1x, double c1y,
        double c2x, double c2y,
        double x2, double y2)
    {
        var u = 1 - t;
        var a = u * u * u;
        var b = 3 * u * u * t;
        var c = 3 * u * t * t;
        var d = t * t * t;

        return (a * x1 + b * c1x + c * c2x + d * x2, a * y1 + b * c1y + c * c2y + d * y2);
    }

    /// <summary>The curve's own middle, which is where a label belongs — not the point
    /// halfway between the endpoints, which on a detour is inside the card the detour
    /// went around.</summary>
    private static (double X, double Y) Midpoint(
        double x1, double y1,
        double c1x, double c1y,
        double c2x, double c2y,
        double x2, double y2) =>
        Point(0.5, x1, y1, c1x, c1y, c2x, c2y, x2, y2);

    /// <summary>
    /// Where two labels would land on the same spot, nudges them apart.
    /// <para>
    /// The failure this avoids is the one the mermaid rendering had all over it: three
    /// edges through the middle of a diagram, three labels printed on top of each
    /// other, and none of them readable.
    /// </para>
    /// </summary>
    /// <summary>Where along its curve <see cref="Spread"/> tries a label that collides
    /// at the middle, nearest the middle first.</summary>
    private static readonly double[] Slides = [0.35, 0.65, 0.25, 0.75];

    private static List<C4PlacedEdge> Spread(List<C4PlacedEdge> edges, List<C4PlacedNode> placed)
    {
        var spread = new List<C4PlacedEdge>(edges.Count);
        var used = new List<(double X, double Y)>();

        foreach (var edge in edges)
        {
            var x = edge.LabelX;
            var y = edge.LabelY;
            var step = 0;

            // A curve's label first slides along its own curve, either side of the
            // middle. Two calls between one pair of rows run side by side, a lane apart,
            // with their middles level; nudged straight down, the second label left its
            // line, where sliding keeps it on it.
            if (Taken(used, x, y) && Cubic(edge.Path) is { } curve)
            {
                foreach (var t in Slides)
                {
                    var (slidX, slidY) = Point(t, curve.X1, curve.Y1, curve.C1X, curve.C1Y, curve.C2X, curve.C2Y, curve.X2, curve.Y2);
                    if (Taken(used, slidX, slidY) || OnACard(placed, edge, slidX, slidY)) continue;

                    (x, y) = (slidX, slidY);
                    break;
                }
            }

            // Nudged clear of other labels *and* of any card the edge does not touch.
            // Only checking labels was not enough: a nudge of up to eight steps moves a
            // label the better part of two hundred pixels, which was quite far enough
            // to walk it off its own curve and onto somebody else's box.
            while (step < 8 && (Taken(used, x, y) || OnACard(placed, edge, x, y)))
            {
                step++;
                y += 22;
            }

            // Every position was occupied, so the original is put back: a label on its
            // own curve reads better than one parked eight steps away from the line it
            // belongs to.
            if (step == 8 && OnACard(placed, edge, x, y)) (x, y) = (edge.LabelX, edge.LabelY);

            used.Add((x, y));
            spread.Add(edge with { LabelX = x, LabelY = y });
        }

        return spread;

        static EdgePath? Cubic(string path)
        {
            var parts = path.Replace(",", " ", StringComparison.Ordinal)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 10 || parts[0] != "M" || parts[3] != "C") return null;

            var n = new double[8];
            for (var index = 0; index < 8; index++)
            {
                var token = parts[index < 2 ? index + 1 : index + 2];
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out n[index])) return null;
            }

            return new EdgePath(n[0], n[1], n[2], n[3], n[4], n[5], n[6], n[7]);
        }

        static bool Taken(List<(double X, double Y)> used, double x, double y) =>
            used.Any(seen => Math.Abs(seen.X - x) < 120 && Math.Abs(seen.Y - y) < 22);

        static bool OnACard(List<C4PlacedNode> placed, C4PlacedEdge edge, double x, double y) =>
            placed.Any(node =>
                node.Alias != edge.FromAlias && node.Alias != edge.ToAlias
                && x > node.X && x < node.X + node.Width
                && y > node.Y && y < node.Y + node.Height);
    }

    /// <summary>Whether two cards are joined top and bottom rather than side to side:
    /// further apart vertically than horizontally, centre to centre. The one test the
    /// anchors, the pull and the facing sides all read, so a line cannot leave by one
    /// pair of sides and bend as though it used the other.</summary>
    private static bool Stacked(C4PlacedNode from, C4PlacedNode to) =>
        Math.Abs(to.Y + to.Height / 2 - (from.Y + from.Height / 2))
            >= Math.Abs(to.X + to.Width / 2 - (from.X + from.Width / 2));

    /// <summary>The two points an edge runs between: the facing sides of the cards,
    /// so a line never starts inside the box it leaves.</summary>
    /// <param name="lane">Which of <paramref name="laneCount"/> lines between this pair
    /// of cards this one is. One lane runs between the middles of the two sides; several
    /// are spread along the sides, centred on the middle, the same distance at both
    /// ends so the lines run side by side.</param>
    /// <param name="upright">Between the top and bottom sides whatever the cards'
    /// centres say: a pair that ran up and down before the column gap widened.</param>
    private static (double X1, double Y1, double X2, double Y2) Anchors(
        C4PlacedNode from,
        C4PlacedNode to,
        int lane,
        int laneCount,
        bool upright = false)
    {
        var fromCx = from.X + from.Width / 2;
        var fromCy = from.Y + from.Height / 2;
        var toCx = to.X + to.Width / 2;
        var toCy = to.Y + to.Height / 2;

        if (upright || Stacked(from, to))
        {
            var dx = Lane(lane, laneCount, Math.Min(from.Width, to.Width));

            return toCy > fromCy
                ? (fromCx + dx, from.Y + from.Height, toCx + dx, to.Y)
                : (fromCx + dx, from.Y, toCx + dx, to.Y + to.Height);
        }

        var dy = Lane(lane, laneCount, Math.Min(from.Height, to.Height));

        return toCx > fromCx
            ? (from.X + from.Width, fromCy + dy, to.X, toCy + dy)
            : (from.X, fromCy + dy, to.X + to.Width, toCy + dy);
    }

    /// <summary>
    /// How far a lane sits from the middle of a side <paramref name="side"/> long.
    /// <para>
    /// A lane apart is as far as <see cref="Spread"/> needs two labels to be before it
    /// stops nudging one of them off its line. Where the side is too short for that,
    /// the lanes close up rather than run past the rounded corner and off the card.
    /// </para>
    /// </summary>
    private static double Lane(int lane, int laneCount, double side)
    {
        if (laneCount < 2) return 0;

        var reach = Math.Max(0, side / 2 - LaneInset);
        var spacing = Math.Min(LaneSpacing, 2 * reach / (laneCount - 1));

        return (lane - (laneCount - 1) / 2.0) * spacing;
    }

    /// <summary>
    /// How many lines each pair of cards gets, whichever way each runs.
    /// <para>
    /// A bundled edge is not counted: it is drawn to the band, not to the card, and
    /// only once for the set it stands for.
    /// </para>
    /// </summary>
    private static Dictionary<(string, string), int> LaneCounts(
        IReadOnlyList<C4VisibleRelationship> edges,
        Dictionary<C4VisibleRelationship, EdgeBundle> bundles) =>
        edges
            .Where(edge => !bundles.ContainsKey(edge))
            .GroupBy(Pair)
            .ToDictionary(pair => pair.Key, pair => pair.Count());

    /// <summary>The pair of cards an edge joins, the same key for either direction.</summary>
    private static (string, string) Pair(C4VisibleRelationship edge)
    {
        var from = edge.FromId.ToUpperInvariant();
        var to = edge.ToId.ToUpperInvariant();

        return string.CompareOrdinal(from, to) <= 0 ? (from, to) : (to, from);
    }

    /// <summary>
    /// The curve between the sides <see cref="Anchors"/> did not pick: left and right
    /// where it chose top and bottom, and the other way round, with the control points
    /// pulled straight out of those sides.
    /// <para>
    /// Only where the two cards lie wholly apart on that axis. A card directly below
    /// another has no left side facing it, and a line that reached one would have to
    /// double back past its own source to get there.
    /// </para>
    /// </summary>
    private static EdgePath? Facing(C4PlacedNode from, C4PlacedNode to)
    {
        var fromCx = from.X + from.Width / 2;
        var fromCy = from.Y + from.Height / 2;
        var toCx = to.X + to.Width / 2;
        var toCy = to.Y + to.Height / 2;

        if (Stacked(from, to))
        {
            double x1, x2;
            if (to.X >= from.X + from.Width) (x1, x2) = (from.X + from.Width, to.X);
            else if (to.X + to.Width <= from.X) (x1, x2) = (from.X, to.X + to.Width);
            else return null;

            var pull = (x2 - x1) * 0.45;
            return new EdgePath(x1, fromCy, x1 + pull, fromCy, x2 - pull, toCy, x2, toCy);
        }
        else
        {
            double y1, y2;
            if (to.Y >= from.Y + from.Height) (y1, y2) = (from.Y + from.Height, to.Y);
            else if (to.Y + to.Height <= from.Y) (y1, y2) = (from.Y, to.Y + to.Height);
            else return null;

            var pull = (y2 - y1) * 0.45;
            return new EdgePath(fromCx, y1, fromCx, y1 + pull, toCx, y2 - pull, toCx, y2);
        }
    }

    private static bool IsExternal(C4Workspace workspace, C4View view, string elementId)
    {
        if (view.Kind is C4ViewKind.SystemLandscape or C4ViewKind.Deployment) return false;
        if (view.ScopeId is null) return false;

        return !workspace.Ancestry(elementId)
            .Any(step => string.Equals(step.Id, view.ScopeId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What goes in a card's second line, in square brackets, the way every
    /// C4 tool writes it.</summary>
    public static string KindLabel(C4ElementKind kind) => kind switch
    {
        C4ElementKind.Person => "Person",
        C4ElementKind.SoftwareSystem or C4ElementKind.SoftwareSystemInstance => "Software System",
        C4ElementKind.Container or C4ElementKind.ContainerInstance => "Container",
        C4ElementKind.Component => "Component",
        C4ElementKind.DeploymentNode => "Deployment Node",
        C4ElementKind.InfrastructureNode => "Infrastructure Node",
        _ => "Element"
    };
}
