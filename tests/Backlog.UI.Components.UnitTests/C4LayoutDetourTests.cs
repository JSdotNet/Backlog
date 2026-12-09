namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A detour that goes round the card in its way and back across a card of its own.
/// <para>
/// The case is the Code level's Domain lens, class boxes three hundred wide: the
/// Order to Money line, with OrderLine in its way, went over the top of Order and came
/// down on Money across Order's own top right corner. The crossing check never saw it,
/// because it leaves an edge's own two cards out — a card is not in its own way.
/// </para>
/// <para>
/// Each landscape below drew such a line before the check took the edge's own cards
/// in: in the first, B to D leaves B's top and swings back down through B; in the
/// second, B to F leaves B's bottom and runs back up through it.
/// </para>
/// </summary>
public sealed class C4LayoutDetourTests
{
    private const string OverAndBackDown = """
        a -> c
        a -> e
        a -> f
        b -> d
        b -> e
        b -> g
        c -> d
        c -> g
        d -> f
        e -> f
        e -> g
        f -> g
        """;

    private const string UnderAndBackUp = """
        a -> b
        a -> c
        a -> e
        a -> f
        b -> d
        b -> f
        b -> g
        c -> e
        c -> g
        d -> f
        f -> g
        """;

    /// <summary>The class box the Code level asks for at Public: 24 + 7 lines of 20.</summary>
    private static readonly C4LayoutOptions ClassBoxes = new() { CardWidth = 300, CardHeight = 164 };

    /// <summary>How far inside a card's edge a point has to be to count as on it, so a
    /// line leaving or entering by that edge is not taken for one crossing it.</summary>
    private const double Inset = 4;

    /// <summary>Seven systems, A to G, joined by <paramref name="relationships"/>.</summary>
    private static C4Diagram Landscape(string relationships)
    {
        var workspace = C4DslReader.Read($$"""
            workspace "Detours" "For the detour tests" {
                !identifiers hierarchical
                model {
                    a = softwareSystem "A"
                    b = softwareSystem "B"
                    c = softwareSystem "C"
                    d = softwareSystem "D"
                    e = softwareSystem "E"
                    f = softwareSystem "F"
                    g = softwareSystem "G"
            {{relationships}}
                }
                views {
                    systemLandscape "landscape" "Landscape" { include * }
                }
            }
            """);

        return C4LayoutEngine.Build(workspace, workspace.View("landscape")!, ClassBoxes);
    }

    [Theory]
    [InlineData(OverAndBackDown)]
    [InlineData(UnderAndBackUp)]
    public void No_edge_crosses_its_own_cards(string relationships)
    {
        var diagram = Landscape(relationships);

        Assert.NotEmpty(diagram.Edges);

        foreach (var edge in diagram.Edges)
        {
            foreach (var card in diagram.Nodes.Where(node => node.Alias == edge.FromAlias || node.Alias == edge.ToAlias))
            {
                var inside = C4PathSampler.Along(edge.Path).Count(point =>
                    point.X > card.X + Inset && point.X < card.X + card.Width - Inset
                    && point.Y > card.Y + Inset && point.Y < card.Y + card.Height - Inset);

                Assert.True(
                    inside == 0,
                    $"{edge.FromAlias} -> {edge.ToAlias} runs through its own card {card.Node.Name}: {edge.Path}");
            }
        }
    }
}
