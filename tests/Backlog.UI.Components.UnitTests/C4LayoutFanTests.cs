using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// Several relationships between the same pair of cards, each drawn as its own line.
/// <para>
/// The case is the <c>capture-attachments</c> dynamic view in
/// <c>.devbook/architecture/workspace.dsl</c>: the cloud service talks to the attachment store
/// four times, and the diagram showed one short line with a single arrowhead and four
/// labels stacked above it — every edge between the two cards got the same path.
/// </para>
/// </summary>
public sealed partial class C4LayoutFanTests
{
    private const string Source = """
        workspace "Backlog" "For the fan tests" {
            !identifiers hierarchical
            model {
                me = person "ME" "The owner"
                backlog = softwareSystem "Prompt Backlog" "Local-first work management" {
                    mobile = container "Mobile App" "Phone client" ".NET MAUI"
                    cloud = container "Cloud Service" "Relays events" "ASP.NET Core"
                    attachments = container "Attachment Store" "Capture files" "Azure Blob Storage" "Database"
                    cloudDb = container "Cloud Database" "Sync state" "Cosmos DB" "Database"
                    desktop = container "Desktop App" "Windows client" ".NET MAUI Blazor Hybrid"
                    other = container "Other Service" "Takes a long call" "ASP.NET Core"
                }
                me -> backlog.mobile "Captures work"
                backlog.mobile -> backlog.cloud "Uploads a file"
                backlog.cloud -> backlog.attachments "Stores files"
                backlog.cloud -> backlog.cloudDb "Stores documents"
                backlog.desktop -> backlog.cloud "Downloads a file"
                backlog.cloud -> backlog.other "Calls"
            }
            views {
                container backlog "containers-backlog" "Containers" { include * }
                dynamic backlog "capture-attachments" "A capture's files travelling beside it" {
                    backlog.mobile -> backlog.cloud "Uploads a file"
                    backlog.cloud -> backlog.attachments "Stages, then commits the blocks"
                    backlog.mobile -> backlog.cloud "Posts the capture"
                    backlog.cloud -> backlog.attachments "Finds each named file"
                    backlog.cloud -> backlog.cloudDb "Upserts the capture document"
                    backlog.desktop -> backlog.cloud "Downloads a file"
                    backlog.cloud -> backlog.attachments "Downloads the blob"
                    backlog.desktop -> backlog.cloud "Pushes the capture tombstone"
                    backlog.cloud -> backlog.cloudDb "Finds the capture, upserts the tombstone"
                    backlog.cloud -> backlog.attachments "Deletes the capture's files"
                }
                dynamic backlog "side-by-side-unjoined" "Two cards in a row that do not call each other" {
                    me -> backlog.mobile "Captures on the phone"
                    me -> backlog.desktop "Captures at the desk"
                }
                dynamic backlog "one-long-call" "A call whose label is longer than any gap" {
                    backlog.cloud -> backlog.other "Hands over every file the capture names, then waits for each to be stored"
                }
                dynamic backlog "past-the-middle" "Calls that pass a card on the way" {
                    backlog.mobile -> backlog.cloud "Registers the device"
                    backlog.mobile -> backlog.attachments "Reads a thumbnail"
                    backlog.mobile -> backlog.attachments "Reads the original"
                    backlog.cloud -> backlog.attachments "Stores files"
                }
                dynamic backlog "four-past-the-middle" "Four calls that pass a card on the way" {
                    backlog.mobile -> backlog.cloud "Registers the device"
                    backlog.mobile -> backlog.attachments "Reads a thumbnail"
                    backlog.mobile -> backlog.attachments "Reads the original"
                    backlog.mobile -> backlog.attachments "Writes a draft"
                    backlog.mobile -> backlog.attachments "Deletes the draft"
                    backlog.cloud -> backlog.attachments "Stores files"
                }
                dynamic backlog "phone-capture" "Capturing on the phone" {
                    me -> backlog.mobile "Opens the app"
                    me -> backlog.mobile "Types the capture"
                    backlog.mobile -> me "Shows it saved"
                }
            }
        }
        """;

    private static readonly C4Workspace Workspace = C4DslReader.Read(Source);

    /// <summary>Two people in the top row over a relay centred below them, and under
    /// that a store opened up, whose two parts call each other at length.</summary>
    private const string CentredSource = """
        workspace "Relay" "For the centred-rows test" {
            !identifiers hierarchical
            model {
                me = person "ME" "The owner"
                partner = person "Partner" "Shares the backlog"
                relay = softwareSystem "Relay" "Passes captures on"
                store = softwareSystem "Store" "Keeps the captures" {
                    intake = container "Intake" "Takes captures in" "ASP.NET Core"
                    archive = container "Archive" "Keeps them" "Azure Blob Storage"
                }
                me -> relay "Posts"
                partner -> relay "Reads"
                relay -> store.intake "Forwards"
                store.intake -> store.archive "Hands over every capture the two of them share, then waits for a reply"
            }
            views {
                dynamic store "two-callers-over-a-long-call" "Two people over one card, with a long call below" {
                    me -> relay "Posts"
                    partner -> relay "Reads"
                    relay -> store.intake "Forwards"
                    store.intake -> store.archive "Hands over every capture the two of them share, then waits for a reply"
                }
            }
        }
        """;

    private static readonly C4Workspace Centred = C4DslReader.Read(CentredSource);

    private static C4Diagram Layout(string key) =>
        C4LayoutEngine.Build(Workspace, Workspace.View(key)!);

    private static C4PlacedNode Card(C4Diagram diagram, string name) =>
        Assert.Single(diagram.Nodes, node => node.Node.Name == name);

    private static List<C4PlacedEdge> Between(C4Diagram diagram, C4PlacedNode from, C4PlacedNode to) =>
        [.. diagram.Edges.Where(edge => edge.FromAlias == from.Alias && edge.ToAlias == to.Alias)];

    /// <summary>Every edge between two cards, whichever way it runs.</summary>
    private static List<C4PlacedEdge> Joining(C4Diagram diagram, C4PlacedNode one, C4PlacedNode other) =>
        [.. diagram.Edges.Where(edge =>
            (edge.FromAlias == one.Alias && edge.ToAlias == other.Alias)
            || (edge.FromAlias == other.Alias && edge.ToAlias == one.Alias))];

    private static C4PlacedNode Alias(C4Diagram diagram, string alias) =>
        Assert.Single(diagram.Nodes, node => node.Alias == alias);

    [Fact]
    public void Each_relationship_between_one_pair_of_cards_gets_its_own_path()
    {
        var diagram = Layout("capture-attachments");
        var cloud = Card(diagram, "Cloud Service");
        var attachments = Card(diagram, "Attachment Store");

        var edges = Between(diagram, cloud, attachments);

        Assert.Equal(4, edges.Count);
        Assert.Equal(4, edges.Select(edge => edge.Path).Distinct().Count());
    }

    /// <summary>Side by side, for a pair in one row, and one above the other, for a
    /// pair in one column, where the lines leave the top and bottom sides.</summary>
    [Theory]
    [InlineData("capture-attachments", "Cloud Service", "Attachment Store")]
    [InlineData("phone-capture", "ME", "Mobile App")]
    public void Each_label_sits_on_its_own_line(string view, string one, string other)
    {
        var diagram = Layout(view);

        foreach (var edge in Joining(diagram, Card(diagram, one), Card(diagram, other)))
        {
            var nearest = C4PathSampler.Along(edge.Path)
                .Min(point => Math.Sqrt(Math.Pow(point.X - edge.LabelX, 2) + Math.Pow(point.Y - edge.LabelY, 2)));

            Assert.True(nearest < 4, $"'{edge.Label}' sits {nearest:0.#}px off its own line");
        }
    }

    [Theory]
    [InlineData("capture-attachments", "Cloud Service", "Attachment Store")]
    [InlineData("phone-capture", "ME", "Mobile App")]
    [InlineData("past-the-middle", "Mobile App", "Attachment Store")]
    public void Labels_of_one_pair_do_not_collide(string view, string one, string other)
    {
        var diagram = Layout(view);

        var labels = Joining(diagram, Card(diagram, one), Card(diagram, other)).Select(edge => (edge.LabelX, edge.LabelY)).ToList();

        for (var i = 0; i < labels.Count; i++)
        {
            for (var j = i + 1; j < labels.Count; j++)
            {
                var apart = Math.Abs(labels[i].LabelX - labels[j].LabelX) >= 120 || Math.Abs(labels[i].LabelY - labels[j].LabelY) >= 22;
                Assert.True(apart, $"labels {i} and {j} collide");
            }
        }
    }

    /// <summary>
    /// Two calls past a card in between, where each line has to detour round it. The
    /// detour is built from the cards, not from the lane, so without the lane it puts
    /// every call between the pair back on one path.
    /// </summary>
    [Fact]
    public void Each_detour_between_one_pair_of_cards_gets_its_own_path()
    {
        var diagram = Layout("past-the-middle");
        var mobile = Card(diagram, "Mobile App");
        var cloud = Card(diagram, "Cloud Service");
        var attachments = Card(diagram, "Attachment Store");

        // The case only holds while the card in between sits in the direct line.
        Assert.Equal(mobile.Y, cloud.Y);
        Assert.Equal(mobile.Y, attachments.Y);
        Assert.InRange(cloud.X, mobile.X, attachments.X);

        var edges = Between(diagram, mobile, attachments);

        Assert.Equal(2, edges.Count);
        Assert.Equal(2, edges.Select(edge => edge.Path).Distinct().Count());
    }

    /// <summary>
    /// Four calls past a card in between. The outer lanes sit further from the middle
    /// than a detour's clearance above the cards, so a lane that moved the detour
    /// towards the cards rather than away from them took its apex into its own card.
    /// </summary>
    [Fact]
    public void No_detour_lane_dips_into_its_own_cards()
    {
        var diagram = Layout("four-past-the-middle");
        var mobile = Card(diagram, "Mobile App");
        var cloud = Card(diagram, "Cloud Service");
        var attachments = Card(diagram, "Attachment Store");

        Assert.Equal(mobile.Y, cloud.Y);
        Assert.Equal(mobile.Y, attachments.Y);
        Assert.InRange(cloud.X, mobile.X, attachments.X);

        var edges = Between(diagram, mobile, attachments);

        Assert.Equal(4, edges.Count);
        Assert.Equal(4, edges.Select(edge => edge.Path).Distinct().Count());

        foreach (var edge in edges)
        {
            foreach (var point in Points(edge.Path))
            {
                Assert.False(Inside(mobile, point), $"'{edge.Label}' passes inside {mobile.Node.Name} at {point}");
                Assert.False(Inside(attachments, point), $"'{edge.Label}' passes inside {attachments.Node.Name} at {point}");
            }
        }
    }

    [Theory]
    [InlineData("capture-attachments", "Cloud Service", "Attachment Store")]
    [InlineData("phone-capture", "ME", "Mobile App")]
    [InlineData("past-the-middle", "Mobile App", "Attachment Store")]
    [InlineData("four-past-the-middle", "Mobile App", "Attachment Store")]
    public void Every_fanned_line_starts_and_ends_on_the_facing_sides(string view, string one, string other)
    {
        var diagram = Layout(view);
        var edges = Joining(diagram, Card(diagram, one), Card(diagram, other));

        Assert.Equal(edges.Count, edges.Select(edge => edge.Path).Distinct().Count());

        foreach (var edge in edges)
        {
            var (start, end) = Ends(edge.Path);

            Assert.True(OnASide(Alias(diagram, edge.FromAlias), start), $"'{edge.Label}' leaves its card at {start}");
            Assert.True(OnASide(Alias(diagram, edge.ToAlias), end), $"'{edge.Label}' reaches its card at {end}");
        }
    }

    /// <summary>A pair with one relationship keeps the line it always had: from the
    /// middle of one facing side to the middle of the other.</summary>
    [Fact]
    public void A_single_relationship_still_runs_between_the_side_midpoints()
    {
        var diagram = Layout("containers-backlog");
        var mobile = Card(diagram, "Mobile App");
        var cloud = Card(diagram, "Cloud Service");

        var edge = Assert.Single(Between(diagram, mobile, cloud));
        var (start, end) = Ends(edge.Path);

        // A line between the left and right sides holds the middle in y; one between
        // the top and bottom sides holds it in x.
        var sideways = Math.Abs(start.X - mobile.X) < 0.01 || Math.Abs(start.X - (mobile.X + mobile.Width)) < 0.01;

        if (sideways)
        {
            Assert.Equal(mobile.Y + mobile.Height / 2, start.Y, 0.01);
            Assert.Equal(cloud.Y + cloud.Height / 2, end.Y, 0.01);
        }
        else
        {
            Assert.Equal(mobile.X + mobile.Width / 2, start.X, 0.01);
            Assert.Equal(cloud.X + cloud.Width / 2, end.X, 0.01);
        }
    }

    /// <summary>
    /// A line that runs from one card's side to the next card's has its label drawn on
    /// it, and the label's halo paints over the line beneath. With the cards a plain
    /// column gap apart the four labels between the cloud service and the attachment
    /// store covered every pixel of their lines: the person saw the words and no lines.
    /// Each line has to show past both ends of its label.
    /// </summary>
    [Fact]
    public void Side_to_side_lines_show_on_both_sides_of_their_labels()
    {
        var diagram = Layout("capture-attachments");
        var sideways = 0;

        foreach (var edge in diagram.Edges.Where(edge => !string.IsNullOrEmpty(edge.Label)))
        {
            var (start, end) = Ends(edge.Path);
            if (!OnAVerticalSide(Alias(diagram, edge.FromAlias), start) || !OnAVerticalSide(Alias(diagram, edge.ToAlias), end)) continue;

            sideways++;
            var room = Math.Abs(end.X - start.X);
            var wanted = LabelWidth(edge.Label!) + 2 * VisibleLine;

            Assert.True(room >= wanted, $"'{edge.Label}' has {room:0.#}px between its cards and needs {wanted:0.#}px");
        }

        // Two calls from the phone and four into the store: the case only holds while
        // they still run side to side.
        Assert.True(sideways >= 6, $"only {sideways} lines run side to side");
    }

    /// <summary>A label longer than any gap should be does not stretch the picture
    /// without limit: the gap stops at its cap and the label covers more of the line.</summary>
    [Fact]
    public void A_long_side_to_side_label_widens_the_gap_only_to_its_cap()
    {
        var diagram = Layout("one-long-call");
        var cloud = Card(diagram, "Cloud Service");
        var other = Card(diagram, "Other Service");

        Assert.Equal(cloud.Y, other.Y);

        var gap = Math.Abs(other.X - cloud.X) - cloud.Width;

        Assert.Equal(280, gap, 3);
    }

    /// <summary>
    /// Two people side by side, both calling the card centred below them, and a call
    /// further down long enough to take the gap to its cap.
    /// <para>
    /// The rows are centred on each other, so the wider gap moves each person half of
    /// it further from the card below. At the cap their centres are 238px across and
    /// 228px down, and a line chosen afresh on the wider layout turned from leaving the
    /// bottom to leaving the side — a side-to-side line with about 40px of room for its
    /// label, which no pass had sized the gap for. A line that ran up and down before
    /// the gap grew still does.
    /// </para>
    /// </summary>
    [Fact]
    public void A_line_that_ran_up_and_down_does_not_turn_sideways_when_the_gap_widens()
    {
        var diagram = C4LayoutEngine.Build(Centred, Centred.View("two-callers-over-a-long-call")!);
        var me = Card(diagram, "ME");
        var partner = Card(diagram, "Partner");
        var cloud = Card(diagram, "Relay");

        // The case only holds while the gap reached the cap and the card sits below,
        // centred between the two and further across from each than it is down.
        Assert.Equal(me.Y, partner.Y);
        Assert.Equal(280, Math.Abs(partner.X - me.X) - me.Width, 3);
        Assert.True(cloud.Y > me.Y + me.Height);
        Assert.True(Math.Abs(cloud.X - me.X) > cloud.Y - me.Y, "the card below is no further across than down");

        foreach (var person in new[] { me, partner })
        {
            var edge = Assert.Single(Between(diagram, person, cloud));
            var (start, end) = Ends(edge.Path);

            Assert.Equal(person.Y + person.Height, start.Y, 0.01);
            Assert.Equal(cloud.Y, end.Y, 0.01);
        }
    }

    /// <summary>Cards in a row that no line joins side to side keep the plain column
    /// gap: the lines down to them run the row gap, which their labels already fit.</summary>
    [Fact]
    public void Cards_no_side_to_side_line_joins_keep_the_plain_column_gap()
    {
        var diagram = Layout("side-by-side-unjoined");
        var mobile = Card(diagram, "Mobile App");
        var desktop = Card(diagram, "Desktop App");

        Assert.Equal(mobile.Y, desktop.Y);

        var gap = Math.Abs(desktop.X - mobile.X) - mobile.Width;

        Assert.Equal(80, gap, 3);
    }

    /// <summary>
    /// Every label of the view on its own line, the detours over the top included.
    /// <para>
    /// Two calls from the cloud service to the database arc over the cards between
    /// them, one lane above the other. Lanes 24px apart put the labels 18px apart, which
    /// <c>Spread</c> counts as a collision: it nudged the second label down, onto the
    /// attachment store, and on past it to below the card, nowhere near its arc.
    /// </para>
    /// </summary>
    [Fact]
    public void Every_label_of_the_view_sits_on_its_own_line()
    {
        var diagram = Layout("capture-attachments");

        foreach (var edge in diagram.Edges)
        {
            var nearest = C4PathSampler.Along(edge.Path)
                .Min(point => Math.Sqrt(Math.Pow(point.X - edge.LabelX, 2) + Math.Pow(point.Y - edge.LabelY, 2)));

            Assert.True(nearest < 4, $"'{edge.Label}' sits {nearest:0.#}px off its own line");
        }
    }

    /// <summary>How much of a line each side of its label has to show: enough to see
    /// the line, and its arrowhead at the far end.</summary>
    private const double VisibleLine = 28;

    /// <summary>A label's width at its 10.5px size, about 6px a character, plus the
    /// 2px halo each side the stylesheet paints behind it.</summary>
    private static double LabelWidth(string label) => label.Length * 6 + 4;

    /// <summary>On the card's left or right side.</summary>
    private static bool OnAVerticalSide(C4PlacedNode card, (double X, double Y) point)
    {
        const double Tolerance = 0.01;

        return (Math.Abs(point.X - card.X) < Tolerance || Math.Abs(point.X - (card.X + card.Width)) < Tolerance)
            && point.Y > card.Y && point.Y < card.Y + card.Height;
    }

    /// <summary>Every point a path names: its two ends and its control points.</summary>
    private static List<(double X, double Y)> Points(string path)
    {
        var numbers = Numbers().Matches(path)
            .Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture))
            .ToArray();

        return [.. Enumerable.Range(0, numbers.Length / 2).Select(i => (numbers[2 * i], numbers[2 * i + 1]))];
    }

    /// <summary>Strictly inside the card, past its outline.</summary>
    private static bool Inside(C4PlacedNode card, (double X, double Y) point)
    {
        const double Tolerance = 0.01;

        return point.X > card.X + Tolerance && point.X < card.X + card.Width - Tolerance
            && point.Y > card.Y + Tolerance && point.Y < card.Y + card.Height - Tolerance;
    }

    private static ((double X, double Y) Start, (double X, double Y) End) Ends(string path)
    {
        var numbers = Numbers().Matches(path)
            .Select(match => double.Parse(match.Value, CultureInfo.InvariantCulture))
            .ToArray();

        return ((numbers[0], numbers[1]), (numbers[^2], numbers[^1]));
    }

    /// <summary>On the card's outline and clear of its corners.</summary>
    private static bool OnASide(C4PlacedNode card, (double X, double Y) point)
    {
        const double Tolerance = 0.01;

        var onVertical = (Math.Abs(point.X - card.X) < Tolerance || Math.Abs(point.X - (card.X + card.Width)) < Tolerance)
            && point.Y > card.Y && point.Y < card.Y + card.Height;
        var onHorizontal = (Math.Abs(point.Y - card.Y) < Tolerance || Math.Abs(point.Y - (card.Y + card.Height)) < Tolerance)
            && point.X > card.X && point.X < card.X + card.Width;

        return onVertical || onHorizontal;
    }

    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex Numbers();
}
