namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// <see cref="C4CodeLayout"/>: the Code level laid out by <see cref="C4LayoutEngine"/>,
/// each type a box of one size for the picture, each use a routed path.
/// </summary>
public sealed class C4CodeLayoutTests
{
    private static C4CodeLevel Level => C4CodeViewTests.Level;

    /// <summary>The level as it was drawn before the lenses: the Everything lens's
    /// one tab.</summary>
    private static C4CodeTab Everything(C4CodeLevel level, C4CodeDetail detail) =>
        Assert.Single(C4CodeLens.Tabs(level, C4CodeLensKind.Everything, detail));

    private static C4CodeTab Domain(string title, C4CodeDetail detail) =>
        Assert.Single(C4CodeLens.Tabs(C4CodeLensTests.Shop, C4CodeLensKind.Domain, detail), tab => tab.Title == title);

    [Fact]
    public void Every_type_is_placed_once_at_the_class_box_width()
    {
        var diagram = C4CodeLayout.Build(Everything(Level, C4CodeDetail.Public), C4CodeDetail.Public);

        Assert.Equal(
            [C4CodeViewTests.Builder, C4CodeViewTests.Database, C4CodeViewTests.Refresher],
            diagram.Types.Select(type => type.Type.Id).Order(StringComparer.Ordinal));
        Assert.All(diagram.Types, type => Assert.Equal(C4CodeLayout.TypeWidth, type.Width));
        Assert.Single(diagram.Types.Select(type => type.Height).Distinct());
        Assert.True(diagram.Width >= C4CodeLayout.TypeWidth);
    }

    /// <summary>The engine layers on the edges: what a type uses sits below it.</summary>
    [Fact]
    public void A_used_type_sits_below_the_type_that_uses_it()
    {
        var diagram = C4CodeLayout.Build(Everything(Level, C4CodeDetail.Public), C4CodeDetail.Public);
        double Top(string id) => diagram.Types.Single(type => type.Type.Id == id).Y;

        Assert.True(Top(C4CodeViewTests.Builder) > Top(C4CodeViewTests.Refresher));
        Assert.Equal(2, diagram.Uses.Count);
        Assert.All(diagram.Uses, use => Assert.StartsWith("M", use.Path, StringComparison.Ordinal));
    }

    [Fact]
    public void The_box_is_as_tall_as_the_longest_member_list_shown()
    {
        var publicOnly = C4CodeLayout.Build(Everything(Level, C4CodeDetail.Public), C4CodeDetail.Public);
        var all = C4CodeLayout.Build(Everything(Level, C4CodeDetail.All), C4CodeDetail.All);

        Assert.True(all.Types[0].Height > publicOnly.Types[0].Height);
        Assert.Equal(3, all.Types.Single(type => type.Type.Id == C4CodeViewTests.Refresher).Members.Count);
    }

    [Fact]
    public void A_long_member_list_is_cut_and_says_how_many_more()
    {
        var members = Enumerable.Range(1, 20).Select(index => $"+ M{index}() : void").ToList();
        var level = new C4CodeLevel("Big", ["src"], [new("Big", "Big", "class", "«class»", ["src/Big.cs"], members, members)], [], []);

        var placed = Assert.Single(C4CodeLayout.Build(Everything(level, C4CodeDetail.Public), C4CodeDetail.Public).Types);

        Assert.Equal(C4CodeLayout.MaxMemberLines - 1, placed.Members.Count);
        Assert.Equal(20 - (C4CodeLayout.MaxMemberLines - 1), placed.Hidden);
    }

    [Fact]
    public void A_use_of_a_type_outside_the_level_or_of_itself_is_not_drawn()
    {
        var tab = Everything(Level, C4CodeDetail.Public) with { Uses = [new(C4CodeViewTests.Refresher, "Elsewhere.Type", C4CodeUseKind.References), new(C4CodeViewTests.Builder, C4CodeViewTests.Builder, C4CodeUseKind.References)] };

        Assert.Empty(C4CodeLayout.Build(tab, C4CodeDetail.Public).Uses);
    }

    /// <summary>The card size is an option only the Code level sets: a C4 view laid out
    /// without it keeps the C4 card's own size.</summary>
    [Fact]
    public void Without_a_card_size_the_c4_card_keeps_its_own()
    {
        var workspace = C4ZoomNavigationTests.Workspace;
        var view = workspace.View("containers-backlog")!;

        var plain = C4LayoutEngine.Build(workspace, view);
        var sized = C4LayoutEngine.Build(workspace, view, new C4LayoutOptions { CardWidth = 196, CardHeight = 84 });

        Assert.All(plain.Nodes, node => Assert.Equal((196d, 84d), (node.Width, node.Height)));
        Assert.Equal(plain.Nodes.Select(node => (node.Alias, node.X, node.Y)), sized.Nodes.Select(node => (node.Alias, node.X, node.Y)));
        Assert.Equal(plain.Edges.Select(edge => edge.Path), sized.Edges.Select(edge => edge.Path));
    }

    [Fact]
    public void No_types_is_an_empty_picture()
    {
        Assert.Same(C4CodeDiagram.Empty, C4CodeLayout.Build(new C4CodeTab("everything", "Everything", [], []), C4CodeDetail.All));
    }

    /// <summary>Names draws the header alone: the height a picture whose types have no
    /// members to show gets, and no member lines.</summary>
    [Fact]
    public void The_names_detail_draws_header_high_boxes_with_no_members()
    {
        var names = C4CodeLayout.Build(Everything(Level, C4CodeDetail.Names), C4CodeDetail.Names);
        var memberless = Level with { Types = [.. Level.Types.Select(type => type with { PublicMembers = [] })] };
        var headerOnly = C4CodeLayout.Build(Everything(memberless, C4CodeDetail.Public), C4CodeDetail.Public);

        Assert.All(names.Types, type => Assert.Empty(type.Members));
        Assert.All(names.Types, type => Assert.Equal(0, type.Hidden));
        Assert.Equal(headerOnly.Types[0].Height, names.Types[0].Height);
        Assert.True(names.Types[0].Height < C4CodeLayout.Build(Everything(Level, C4CodeDetail.All), C4CodeDetail.All).Types[0].Height);
    }

    /// <summary>A stub is another tab's type, drawn by name alone whatever the detail;
    /// a box's badge carries the names of the types it uses without an arrow.</summary>
    [Fact]
    public void A_stub_is_drawn_by_name_and_a_box_carries_its_badge()
    {
        var diagram = C4CodeLayout.Build(Domain("Order", C4CodeDetail.All), C4CodeDetail.All);
        C4PlacedCodeType Placed(string id) => diagram.Types.Single(type => type.Type.Id == id);

        var customer = Placed("Shop.Customers.Customer");
        Assert.True(customer.Stub);
        Assert.Empty(customer.Members);
        Assert.Equal(0, customer.Hidden);

        var order = Placed("Shop.Orders.Order");
        Assert.False(order.Stub);
        Assert.NotEmpty(order.Members);
        Assert.Equal(["Status", "Clock"], order.Referenced);
        Assert.Equal(2, order.Badge);
    }

    private static C4CodeTabType Plain(string id) => new(new C4CodeType(id, id, "class", "«class»", [], [], []), Stub: false, []);

    /// <summary>A namespace of many types with no use between them is gridded, not
    /// strung out in one row or one column, so Fit can still draw it readably.</summary>
    [Fact]
    public void Thirty_unconnected_types_are_gridded_rather_than_strung_out()
    {
        var tab = new C4CodeTab("ns:Shop", "Shop", [.. Enumerable.Range(0, 30).Select(index => Plain($"T{index}"))], []);

        var diagram = C4CodeLayout.Build(tab, C4CodeDetail.Public);

        Assert.Equal(30, diagram.Types.Count);
        Assert.True(diagram.Width <= diagram.Height * 4, $"{diagram.Width} wide by {diagram.Height} tall");
        Assert.True(diagram.Height <= diagram.Width * 4, $"{diagram.Width} wide by {diagram.Height} tall");
        AssertNoOverlap(diagram);
    }

    /// <summary>The types a use connects keep the engine's layering; the loose ones
    /// are gridded under them, inside the picture.</summary>
    [Fact]
    public void Loose_types_are_gridded_under_the_connected_ones()
    {
        var tab = new C4CodeTab(
            "ns:Shop",
            "Shop",
            [Plain("A"), Plain("B"), .. Enumerable.Range(0, 12).Select(index => Plain($"T{index}"))],
            [new("A", "B", C4CodeUseKind.Holds)]);

        var diagram = C4CodeLayout.Build(tab, C4CodeDetail.Public);

        var a = diagram.Types.Single(type => type.Type.Id == "A");
        var b = diagram.Types.Single(type => type.Type.Id == "B");
        Assert.True(b.Y > a.Y);
        Assert.All(diagram.Types.Where(type => type.Type.Id.StartsWith('T')), loose => Assert.True(loose.Y > b.Y));
        Assert.All(diagram.Types, type =>
        {
            Assert.True(type.X + type.Width <= diagram.Width + 0.001);
            Assert.True(type.Y + type.Height <= diagram.Height + 0.001);
        });
        Assert.Single(diagram.Uses);
        AssertNoOverlap(diagram);
    }

    private static void AssertNoOverlap(C4CodeDiagram diagram)
    {
        foreach (var one in diagram.Types)
        {
            foreach (var other in diagram.Types.Where(other => !ReferenceEquals(other, one)))
            {
                var apart = one.X + one.Width <= other.X || other.X + other.Width <= one.X
                    || one.Y + one.Height <= other.Y || other.Y + other.Height <= one.Y;
                Assert.True(apart, $"{one.Type.Id} overlaps {other.Type.Id}");
            }
        }
    }
}
