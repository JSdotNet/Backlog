namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The group bands the layout draws: the outside systems a
/// <c>group</c> block gathered, kept together and drawn as one labelled band, as the
/// design's landscape screen draws them.
/// <para>
/// The model is the slice of <c>.devbook/architecture/workspace.dsl</c> the bands are about —
/// its three groups, <c>Capture sources</c>, <c>Work tracking</c> and
/// <c>Operations</c>, with the members and relationships they hold there — so the
/// tests pin the picture the landscape actually draws without reading the devbook,
/// which changes for reasons of its own.
/// </para>
/// </summary>
public sealed class C4LayoutGroupTests
{
    internal const string Source = """
        workspace "Prompt Backlog" "For the group band tests" {
            !identifiers hierarchical
            model {
                me = person "ME" "Personal owner of the system"
                backlog = softwareSystem "Prompt Backlog" "Local-first work management" {
                    desktop = container "Desktop App" "Windows client" ".NET MAUI" {
                        workers = component "Fetch Workers" "Polling" "Background services"
                        dashboard = component "Dashboard" "Monitoring" "Razor Class Library"
                    }
                    cloud = container "Cloud Service" "Thin sync layer" "ASP.NET Core"
                }

                group "Capture sources" {
                    youtube = softwareSystem "YouTube" "Subscription feed for content capture." "External"
                    email = softwareSystem "Email / IMAP" "Email capture inbox." "External"
                    websites = softwareSystem "Websites / RSS" "Web content monitoring." "External"
                }

                group "Work tracking" {
                    github = softwareSystem "GitHub" "Issue tracking and webhook events." "External"
                }

                group "Operations" {
                    appInsights = softwareSystem "Application Insights" "Telemetry." "External"
                    pushProvider = softwareSystem "Push Provider" "FCM, for Android alerts." "External"
                }

                me -> backlog.desktop "Captures, triages, manages" "local"
                backlog.desktop.workers -> youtube "Polls the subscription feed" "HTTPS"
                backlog.desktop.workers -> websites "Monitors by RSS and DOM diff" "HTTPS"
                backlog.desktop.workers -> email "Ingests" "IMAP"
                backlog.desktop.workers -> github "Syncs issues" "HTTPS / gh CLI"
                backlog.desktop.dashboard -> appInsights "Reads telemetry signals" "HTTPS"
                backlog.desktop -> backlog.cloud "Pushes state snapshots" "HTTPS, optional"
                backlog.cloud -> pushProvider "Sends notifications" "HTTPS"
                github -> backlog.cloud "Delivers webhooks" "HTTPS"
            }
            views {
                systemLandscape "landscape" "Everything Prompt Backlog touches" { include * }
                systemContext backlog "context-backlog" "System Context" { include * }
                container backlog "containers-backlog" "Containers" { include * }
            }
        }
        """;

    internal static readonly C4Workspace Workspace = C4DslReader.Read(Source);

    internal static C4Diagram Layout(string key)
    {
        var view = Workspace.View(key);
        Assert.NotNull(view);
        return C4LayoutEngine.Build(Workspace, view);
    }

    [Fact]
    public void The_test_workspace_parses_clean_and_keeps_its_groups()
    {
        Assert.Empty(Workspace.Problems);
        Assert.Equal("Capture sources", Workspace.Element("email")?.Group);
        Assert.Equal("Work tracking", Workspace.Element("github")?.Group);
        Assert.Equal("Operations", Workspace.Element("pushProvider")?.Group);
    }

    [Fact]
    public void Each_group_is_one_band_holding_its_members()
    {
        var diagram = Layout("landscape");

        Assert.Equal(["Capture sources", "Work tracking", "Operations"], diagram.Groups.Select(group => group.Name));
        Assert.Equal(["youtube", "email", "websites"], Band(diagram, "Capture sources").MemberAliases);
        Assert.Equal(["github"], Band(diagram, "Work tracking").MemberAliases);
        Assert.Equal(["appInsights", "pushProvider"], Band(diagram, "Operations").MemberAliases);
    }

    /// <summary>Kept together means inside: every member's card lies within its band,
    /// and no card of anything else does.</summary>
    [Fact]
    public void Every_member_sits_inside_its_band_and_nothing_else_does()
    {
        var diagram = Layout("landscape");

        foreach (var band in diagram.Groups)
        {
            foreach (var node in diagram.Nodes)
            {
                var inside = node.X >= band.X && node.Y >= band.Y
                    && node.X + node.Width <= band.X + band.Width
                    && node.Y + node.Height <= band.Y + band.Height;

                Assert.Equal(band.MemberAliases.Contains(node.Alias), inside);
            }
        }
    }

    [Fact]
    public void Bands_do_not_overlap_each_other_and_fit_the_canvas()
    {
        var diagram = Layout("landscape");
        var bands = diagram.Groups.ToList();

        for (var i = 0; i < bands.Count; i++)
        {
            Assert.True(bands[i].X + bands[i].Width <= diagram.Width && bands[i].Y + bands[i].Height <= diagram.Height);

            for (var j = i + 1; j < bands.Count; j++)
            {
                var apart = bands[i].X + bands[i].Width <= bands[j].X || bands[j].X + bands[j].Width <= bands[i].X
                    || bands[i].Y + bands[i].Height <= bands[j].Y || bands[j].Y + bands[j].Height <= bands[i].Y;

                Assert.True(apart, $"{bands[i].Name} overlaps {bands[j].Name}");
            }
        }
    }

    /// <summary>The landscape collapses the system's three relationships into the
    /// capture sources to one line to that band, and its two into operations to one
    /// more. A band's line keeps no single member's wording.</summary>
    [Fact]
    public void Relationships_to_several_members_of_a_group_are_drawn_once_to_the_band()
    {
        var diagram = Layout("landscape");

        var capture = Assert.Single(diagram.Edges, edge => edge.Group == "Capture sources");
        Assert.Equal("backlog", capture.FromAlias);
        Assert.Equal(C4LayoutEngine.GroupAlias("Capture sources"), capture.ToAlias);
        Assert.Equal("HTTPS", Assert.Single(diagram.Edges, edge => edge.Group == "Operations").Technology);

        Assert.DoesNotContain(diagram.Edges, edge => edge.ToAlias is "youtube" or "email" or "websites" or "appInsights" or "pushProvider");
    }

    /// <summary>No one member's wording is right for the rest, so a band's line whose
    /// relationships say different things says how many it stands for.</summary>
    [Fact]
    public void A_band_line_whose_relationships_differ_says_how_many_it_stands_for()
    {
        var diagram = Layout("landscape");

        Assert.Equal("3 relationships", Assert.Single(diagram.Edges, edge => edge.Group == "Capture sources").Label);
        Assert.Equal("2 relationships", Assert.Single(diagram.Edges, edge => edge.Group == "Operations").Label);
    }

    /// <summary>When they all say the same thing, the line keeps their own wording.</summary>
    [Fact]
    public void A_band_line_whose_relationships_agree_keeps_their_label()
    {
        const string source = """
            workspace "Same" "One wording" {
                model {
                    backlog = softwareSystem "Prompt Backlog" ""
                    group "Capture sources" {
                        youtube = softwareSystem "YouTube" "" "External"
                        email = softwareSystem "Email / IMAP" "" "External"
                    }
                    backlog -> youtube "Polls" "HTTPS"
                    backlog -> email "Polls" "IMAP"
                }
                views {
                    systemLandscape "landscape" "Everything" { include * }
                }
            }
            """;

        var workspace = C4DslReader.Read(source);
        Assert.Empty(workspace.Problems);
        var diagram = C4LayoutEngine.Build(workspace, workspace.View("landscape")!);

        var line = Assert.Single(diagram.Edges, edge => edge.Group == "Capture sources");
        Assert.Equal("Polls", line.Label);
        Assert.Null(line.Technology);
    }

    // ---- bands beside --------------------------------------------------------------

    /// <summary>The design's landscape: the system in the middle, the bands in one column
    /// to its right, beside it rather than on the row above.</summary>
    [Theory]
    [InlineData("landscape")]
    [InlineData("context-backlog")]
    public void With_bands_beside_every_band_sits_right_of_the_system_beside_it(string key)
    {
        var diagram = Layout(key);
        var backlog = Card(diagram, "backlog");
        var bands = diagram.Groups.ToList();

        Assert.Equal(3, bands.Count);
        Assert.All(bands, band => Assert.True(band.X >= backlog.X + backlog.Width, $"{band.Name} is not right of the system"));

        // Beside it: the column spans the system's own row.
        var middle = backlog.Y + backlog.Height / 2;
        Assert.InRange(middle, bands.Min(band => band.Y), bands.Max(band => band.Y + band.Height));
    }

    [Fact]
    public void Bands_beside_stack_in_one_column_in_the_order_they_were_declared()
    {
        var diagram = Layout("landscape");
        var bands = diagram.Groups.ToList();

        Assert.Equal(["Capture sources", "Work tracking", "Operations"], bands.Select(band => band.Name));
        Assert.Single(bands.Select(band => band.X).Distinct());

        for (var index = 1; index < bands.Count; index++)
        {
            Assert.True(bands[index].Y >= bands[index - 1].Y + bands[index - 1].Height, $"{bands[index].Name} overlaps the band above it");
        }
    }

    [Fact]
    public void Bands_beside_leave_every_member_inside_its_band_and_nothing_else_under_them()
    {
        var diagram = Layout("landscape");

        foreach (var band in diagram.Groups)
        {
            Assert.True(band.X + band.Width <= diagram.Width && band.Y + band.Height <= diagram.Height);

            foreach (var node in diagram.Nodes)
            {
                var inside = node.X >= band.X && node.Y >= band.Y
                    && node.X + node.Width <= band.X + band.Width
                    && node.Y + node.Height <= band.Y + band.Height;
                var overlaps = node.X < band.X + band.Width && band.X < node.X + node.Width
                    && node.Y < band.Y + band.Height && band.Y < node.Y + node.Height;

                Assert.Equal(band.MemberAliases.Contains(node.Alias), inside);
                Assert.Equal(band.MemberAliases.Contains(node.Alias), overlaps);
            }
        }
    }

    /// <summary>The person stays on top, and so does a band that holds one.</summary>
    [Fact]
    public void A_band_holding_a_person_keeps_the_top_row_with_bands_beside()
    {
        var workspace = C4DslReader.Read(Edges);
        var diagram = C4LayoutEngine.Build(workspace, workspace.View("landscape")!);

        var people = Band(diagram, "People");
        var capture = Band(diagram, "Capture sources");
        var backlog = Card(diagram, "backlog");

        Assert.True(backlog.Y > people.Y + people.Height);
        Assert.True(capture.X >= backlog.X + backlog.Width);
    }

    private static C4PlacedNode Card(C4Diagram diagram, string alias) =>
        Assert.Single(diagram.Nodes, node => node.Alias == alias);

    /// <summary>A group with one member, or one relationship to one member, has nothing
    /// to fold: GitHub keeps both its lines, each to its own card.</summary>
    [Fact]
    public void A_single_relationship_to_a_member_stays_its_own_line()
    {
        var diagram = Layout("landscape");

        Assert.Contains(diagram.Edges, edge => edge.FromAlias == "backlog" && edge.ToAlias == "github" && edge.Group is null);
        Assert.Contains(diagram.Edges, edge => edge.FromAlias == "github" && edge.ToAlias == "backlog" && edge.Group is null);
    }

    /// <summary>A line to a band ends on the band's edge and never runs through the
    /// member cards inside it: the members are obstacles to it like any other card.
    /// The committed workspace's container view once routed the line to Capture
    /// sources down through YouTube and Email.</summary>
    [Theory]
    [InlineData("landscape")]
    [InlineData("context-backlog")]
    [InlineData("containers-backlog")]
    public void A_line_to_a_band_runs_through_none_of_its_members(string key)
    {
        var diagram = Layout(key);

        foreach (var edge in diagram.Edges.Where(edge => edge.Group is not null))
        {
            var members = Band(diagram, edge.Group!).MemberAliases;
            var cards = diagram.Nodes.Where(node => members.Contains(node.Alias)).ToList();

            foreach (var (x, y) in C4PathSampler.Along(edge.Path))
            {
                foreach (var card in cards)
                {
                    var inside = x > card.X + 4 && x < card.X + card.Width - 4
                        && y > card.Y + 4 && y < card.Y + card.Height - 4;

                    Assert.False(inside, $"{key}: the line to {edge.Group} runs through {card.Node.Name}");
                }
            }
        }
    }

    [Fact]
    public void A_line_to_a_band_ends_on_the_bands_edge()
    {
        var diagram = Layout("landscape");
        var band = Band(diagram, "Capture sources");
        var edge = Assert.Single(diagram.Edges, edge => edge.Group == band.Name);

        var end = edge.Path.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^2..]
            .Select(value => double.Parse(value.TrimEnd(','), System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();

        var onEdge = Near(end[0], band.X) || Near(end[0], band.X + band.Width)
            || Near(end[1], band.Y) || Near(end[1], band.Y + band.Height);

        Assert.True(onEdge, $"{edge.Path} does not end on the band at {band.X},{band.Y} {band.Width}x{band.Height}");
    }

    /// <summary>A container view keeps the system it opens as a frame and the outside
    /// systems as bands beside it; the frame is never folded into a band.</summary>
    [Fact]
    public void A_boundary_is_still_a_frame_where_bands_are_drawn()
    {
        var diagram = Layout("containers-backlog");

        Assert.Contains(diagram.Boundaries, boundary => boundary.Id == "backlog");
        Assert.DoesNotContain(diagram.Groups.SelectMany(group => group.MemberAliases), alias => alias.StartsWith("backlog_", StringComparison.Ordinal));
    }

    private const string Edges = """
        workspace "Edge cases" "For the group band tests" {
            !identifiers hierarchical
            model {
                group "People" {
                    system = softwareSystem "Admin Console" "Declared before the person"
                    me = person "ME" "The owner"
                }
                backlog = softwareSystem "Prompt Backlog" "The system"
                group "Capture sources" {
                    youtube = softwareSystem "YouTube" "Feed" "External"
                    email = softwareSystem "Email / IMAP" "Inbox" "External"
                }
                me -> backlog "Uses"
                backlog -> youtube "Polls"
                backlog -> email "Ingests"
            }
            views {
                systemLandscape "landscape" "Everything" { include * }
                dynamic * "capture" "Capture" {
                    backlog -> youtube "Polls"
                    backlog -> email "Ingests"
                }
            }
        }
        """;

    private static C4Diagram EdgeCase(string key)
    {
        var workspace = C4DslReader.Read(Edges);
        Assert.Empty(workspace.Problems);
        return C4LayoutEngine.Build(workspace, workspace.View(key)!);
    }

    /// <summary>A dynamic view plays its arrows one by one, so two numbered steps into
    /// one band stay two arrows, each to its own card.</summary>
    [Fact]
    public void Numbered_steps_into_a_band_are_never_folded()
    {
        var diagram = EdgeCase("capture");

        Assert.Equal([1, 2], diagram.Edges.Select(edge => edge.Order).OfType<int>().Order());
        Assert.All(diagram.Edges, edge => Assert.Null(edge.Group));
        Assert.Contains(diagram.Edges, edge => edge.ToAlias == "youtube");
        Assert.Contains(diagram.Edges, edge => edge.ToAlias == "email");
    }

    /// <summary>A band holding a person sits on the top row, as the person alone would,
    /// even when the person is not the first thing the band holds.</summary>
    [Fact]
    public void A_band_holding_a_person_is_pinned_to_the_top()
    {
        var diagram = EdgeCase("landscape");

        var people = Band(diagram, "People");
        Assert.Equal(["system", "me"], people.MemberAliases);
        Assert.True(diagram.Groups.All(group => group.Y >= people.Y));
        Assert.True(diagram.Nodes.Single(node => node.Alias == "backlog").Y > people.Y + people.Height);
    }

    // ---- landing on the facing side --------------------------------------------------

    /// <summary>
    /// A tall column of bands beside the system: five groups, most of them holding one
    /// card the system reaches by a single relationship, and Work tracking and Operations
    /// each reached twice, so each drawn as one line to its band. The cards low in the
    /// column sit further below the system than they sit right of it.
    /// </summary>
    private const string Column = """
        workspace "Column" "For the facing-side tests" {
            model {
                backlog = softwareSystem "Prompt Backlog" "The system"
                group "Capture sources" {
                    youtube = softwareSystem "YouTube" "Feed" "External"
                    email = softwareSystem "Email / IMAP" "Inbox" "External"
                    websites = softwareSystem "Websites / RSS" "Pages" "External"
                }
                group "Work tracking" {
                    github = softwareSystem "GitHub" "Issues" "External"
                    specManager = softwareSystem "Spec Manager" "Specs" "External"
                }
                group "AI" {
                    codingAgents = softwareSystem "Coding Agents" "Agents" "External"
                }
                group "Maps" {
                    azureMaps = softwareSystem "Azure Maps" "Maps" "External"
                }
                group "Operations" {
                    appInsights = softwareSystem "Application Insights" "Telemetry" "External"
                    pushProvider = softwareSystem "Push Provider" "Alerts" "External"
                }
                backlog -> youtube "Polls"
                backlog -> github "Syncs issues"
                backlog -> specManager "Reads specs"
                backlog -> codingAgents "Dispatches"
                backlog -> azureMaps "Geocodes"
                backlog -> appInsights "Sends telemetry"
                backlog -> pushProvider "Sends notifications"
            }
            views {
                systemContext backlog "context" "System Context" { include * }
            }
        }
        """;

    /// <summary>
    /// The arrow lands on the side of the block that faces the system. A card low in
    /// the column once took its line on its top edge — or, for a band, on the band's
    /// top between two cards — because the curve was chosen by which way was longer,
    /// not by which side faced.
    /// </summary>
    [Fact]
    public void A_line_into_the_column_beside_leaves_the_facing_side_and_lands_on_the_facing_side()
    {
        var workspace = C4DslReader.Read(Column);
        Assert.Empty(workspace.Problems);
        var diagram = C4LayoutEngine.Build(workspace, workspace.View("context")!);

        var backlog = Card(diagram, "backlog");
        var outgoing = diagram.Edges.Where(edge => edge.FromAlias == "backlog").ToList();
        Assert.Equal(5, outgoing.Count);

        // The premise: some target sits further below the system than right of it.
        Assert.Contains(outgoing, edge =>
        {
            var target = Target(diagram, edge);
            return Math.Abs(target.Y + target.Height / 2 - (backlog.Y + backlog.Height / 2))
                >= Math.Abs(target.X + target.Width / 2 - (backlog.X + backlog.Width / 2));
        });

        foreach (var edge in outgoing)
        {
            var target = Target(diagram, edge);
            Assert.True(target.X >= backlog.X + backlog.Width, $"{edge.ToAlias} is not wholly right of the system");

            var points = C4PathSampler.Along(edge.Path).ToList();
            var (startX, startY) = points[0];
            var (endX, endY) = points[^1];

            Assert.True(Math.Abs(startX - (backlog.X + backlog.Width)) <= 1 && startY >= backlog.Y && startY <= backlog.Y + backlog.Height,
                $"The line to {edge.ToAlias} leaves at {startX},{startY}, not the system's right side: {edge.Path}");
            Assert.True(Math.Abs(endX - target.X) <= 1 && endY >= target.Y && endY <= target.Y + target.Height,
                $"The line to {edge.ToAlias} lands at {endX},{endY}, not its left side at {target.X},{target.Y} {target.Width}x{target.Height}: {edge.Path}");

            // And it arrives travelling into that side, so the arrowhead points at the
            // block rather than down its edge.
            var (beforeX, beforeY) = points[^3];
            Assert.True(endX - beforeX > Math.Abs(endY - beforeY),
                $"The line to {edge.ToAlias} arrives from {beforeX},{beforeY}, not from its left: {edge.Path}");

            // It crosses no card it does not touch — for a band's line, its members included.
            var members = edge.Group is null ? [] : Band(diagram, edge.Group).MemberAliases;
            foreach (var card in diagram.Nodes.Where(node => node.Alias != edge.FromAlias && node.Alias != edge.ToAlias))
            {
                foreach (var (x, y) in points)
                {
                    var inside = x > card.X + 4 && x < card.X + card.Width - 4
                        && y > card.Y + 4 && y < card.Y + card.Height - 4;

                    Assert.False(inside, $"The line to {edge.ToAlias} runs through {card.Node.Name}{(members.Contains(card.Alias) ? " in its band" : "")}");
                }
            }
        }
    }

    private static (double X, double Y, double Width, double Height) Target(C4Diagram diagram, C4PlacedEdge edge)
    {
        if (edge.Group is not null)
        {
            var band = Band(diagram, edge.Group);
            return (band.X, band.Y, band.Width, band.Height);
        }

        var card = Card(diagram, edge.ToAlias);
        return (card.X, card.Y, card.Width, card.Height);
    }

    private static C4PlacedGroup Band(C4Diagram diagram, string name) =>
        Assert.Single(diagram.Groups, group => group.Name == name);

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.5;
}
