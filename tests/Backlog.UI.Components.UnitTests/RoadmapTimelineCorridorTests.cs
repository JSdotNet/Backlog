using System.Globalization;

using Microsoft.JSInterop;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// Arrows that would share a corridor, read off the rendered timeline: the paths the
/// chart actually draws for a plan's dependencies, compared with the path each arrow
/// gets when it is the only one on the chart (requirements.plan.md, "Arrows sharing a
/// corridor are drawn apart" and "A detour under its own row steps down only").
/// </summary>
public sealed class RoadmapTimelineCorridorTests
{
    private static readonly RoadmapWindow Q4 = new(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));

    /// <summary>The fourth quarter drawn a rem a day, so the stand-offs and the steps
    /// between corridors are in proportion to whole days.</summary>
    private const double DayPerRem = RoadmapWindow.NominalQuarterDays;

    private static readonly IReadOnlyList<RoadmapGroup> Lanes =
    [
        new("work", "Work",
        [
            new RoadmapRow("r0", "Row 0"),
            new RoadmapRow("r1", "Row 1"),
            new RoadmapRow("r2", "Row 2"),
            new RoadmapRow("r3", "Row 3"),
            new RoadmapRow("r4", "Row 4")
        ])
    ];

    private static DateOnly October(int day) => new(2026, 10, day);

    private static RoadmapBar Bar(string id, string row, DateOnly start, DateOnly end) => new(id, row, id, start, end);

    private static RoadmapLink L(string from, string to) => new(from, to);

    [Fact]
    public void Two_elbows_turning_in_one_column()
    {
        // Given plans B and C both waiting on plan A, their arrows turning down in the
        // same column with overlapping runs
        RoadmapBar[] bars =
        [
            Bar("a", "r0", October(5), October(9)),
            Bar("b", "r1", October(19), October(23)),
            Bar("c", "r2", October(19), October(23))
        ];
        var plainB = Column(Alone(bars, L("a", "b")));
        var plainC = Column(Alone(bars, L("a", "c")));
        Assert.Equal(plainB, plainC, 6);

        // When the roadmap draws the arrows
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("a", "b"), L("a", "c")]));

        // Then each run is drawn in a column of its own
        Assert.Equal(2, paths.Count);
        Assert.NotEqual(Column(paths[0]), Column(paths[1]), 6);
    }

    [Fact]
    public void Two_detours_returning_along_one_channel()
    {
        // Given two arrows that loop back to earlier work along the same channel, their
        // returns overlapping
        RoadmapBar[] bars =
        [
            Bar("s", "r0", October(5), October(23)),
            Bar("t1", "r1", October(12), October(16)),
            Bar("t2", "r1", October(19), October(22))
        ];
        var plainFirst = Channel(Alone(bars, L("s", "t1")));
        var plainSecond = Channel(Alone(bars, L("s", "t2")));
        Assert.Equal(plainFirst, plainSecond, 6);

        // When the roadmap draws the arrows
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("s", "t1"), L("s", "t2")]));

        // Then each return is drawn along a channel of its own
        Assert.Equal(2, paths.Count);
        Assert.All(paths, path => Assert.Equal(5, Commands(path)));
        Assert.NotEqual(Channel(paths[0]), Channel(paths[1]), 6);
    }

    [Fact]
    public void Sharing_without_overlapping()
    {
        // Given two arrows whose runs share a column, one above the other with no overlap
        RoadmapBar[] bars =
        [
            Bar("a", "r0", October(5), October(9)),
            Bar("b", "r1", October(19), October(23)),
            Bar("c", "r2", October(5), October(9)),
            Bar("d", "r3", October(19), October(23))
        ];
        var plainUpper = Alone(bars, L("a", "b"));
        var plainLower = Alone(bars, L("c", "d"));
        Assert.Equal(Column(plainUpper), Column(plainLower), 6);

        // When the roadmap draws the arrows
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("a", "b"), L("c", "d")]));

        // Then both keep their plain paths
        Assert.Equal([plainUpper, plainLower], paths);
    }

    [Fact]
    public void An_arrow_alone()
    {
        // Given one arrow with no other arrow in its column or channel
        RoadmapBar[] bars =
        [
            Bar("a", "r0", October(5), October(9)),
            Bar("b", "r1", October(19), October(23)),
            Bar("e", "r2", new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 6)),
            Bar("f", "r3", new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 20))
        ];

        // When the roadmap draws it
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("a", "b"), L("e", "f")]));

        // Then it keeps exactly its plain path: the elbow the geometry draws between the
        // right edge of A and the left edge of B
        var geometry = new RoadmapGeometry(Q4, DayPerRem);
        var tokens = paths[0].Split(' ');
        var plain = geometry.LinkPath(
            geometry.XFor(October(5)) + geometry.WidthFor(October(5), October(9)),
            Number(tokens[2]),
            geometry.XFor(October(19)),
            Number(tokens[6]));
        Assert.Equal(plain, paths[0]);
    }

    [Fact]
    public void Little_room()
    {
        // Given three overlapping runs in a gap between bars with room for two free
        // columns beside their own: a day between the sources' ends and the target's
        // start, a rem at this zoom
        var geometry = new RoadmapGeometry(Q4, DayPerRem);
        Assert.Equal(1, geometry.XFor(October(11)) - geometry.XFor(October(10)), 6);
        RoadmapBar[] bars =
        [
            Bar("s1", "r0", October(5), October(9)),
            Bar("s2", "r1", October(5), October(9)),
            Bar("s3", "r2", October(5), October(9)),
            Bar("t", "r4", October(11), October(16))
        ];

        // When the roadmap draws the arrows
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("s1", "t"), L("s2", "t"), L("s3", "t")]));

        // Then every free column is taken before any two runs share one
        var columns = paths.Select(Column).ToList();
        Assert.Equal(3, columns.Count);
        Assert.Equal(3, columns.Select(column => Math.Round(column, 3)).Distinct().Count());
        Assert.All(columns, column => Assert.InRange(column, geometry.XFor(October(10)), geometry.XFor(October(11))));
    }

    [Fact]
    public void Several_detours_in_one_row()
    {
        // Given five plans in one row each wait on work there that ends after they
        // start, and their returns overlap; the next row holds a bar of its own
        RoadmapBar[] bars =
        [
            Bar("s", "r0", October(5), October(30)),
            Bar("t1", "r0", October(6), October(7)),
            Bar("t2", "r0", October(8), October(9)),
            Bar("t3", "r0", October(12), October(13)),
            Bar("t4", "r0", October(14), October(15)),
            Bar("t5", "r0", October(19), October(20)),
            Bar("n", "r1", October(5), October(30))
        ];

        // When the roadmap draws the arrows
        using var context = new BunitContext();
        var paths = Paths(Chart(context, bars, [L("s", "t1"), L("s", "t2"), L("s", "t3"), L("s", "t4"), L("s", "t5")]));

        // Then each return runs in its own lower channel under the row's bar, and none
        // crosses a bar
        var geometry = new RoadmapGeometry(Q4, DayPerRem);
        var rowCentre = Number(paths[0].Split(' ')[2]);
        var barBottom = rowCentre + geometry.BarHeightRem / 2;
        var nextBarTop = rowCentre + geometry.RowHeightRem - geometry.BarHeightRem / 2;
        var channels = paths.Select(Channel).ToList();

        Assert.Equal(5, channels.Count);
        Assert.Equal(5, channels.Select(channel => Math.Round(channel, 3)).Distinct().Count());
        Assert.Equal(channels.Order(), channels);
        Assert.All(channels, channel => Assert.InRange(channel, barBottom + 0.01, nextBarTop - 0.01));
    }

    private static IRenderedComponent<RoadmapTimeline> Chart(
        BunitContext context,
        IReadOnlyList<RoadmapBar> bars,
        IReadOnlyList<RoadmapLink> links)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        return context.Render<RoadmapTimeline>(parameters => parameters
            .Add(timeline => timeline.QuarterWidth, DayPerRem)
            .Add(timeline => timeline.Groups, Lanes)
            .Add(timeline => timeline.Bars, bars)
            .Add(timeline => timeline.Links, links)
            .Add(timeline => timeline.Window, Q4)
            .Add(timeline => timeline.TestId, "rm"));
    }

    /// <summary>The path an arrow gets when it is the only one on the chart.</summary>
    private static string Alone(IReadOnlyList<RoadmapBar> bars, RoadmapLink link)
    {
        using var context = new BunitContext();
        return Assert.Single(Paths(Chart(context, bars, [link])));
    }

    /// <summary>Every arrow drawn, in the order the links were given.</summary>
    private static List<string> Paths(IRenderedComponent<RoadmapTimeline> view) =>
        [.. view.FindAll("path.roadmap-timeline__link").Select(path => path.GetAttribute("d")!)];

    /// <summary>The x of an elbow's one vertical run: "M x y H corner V y H x".</summary>
    private static double Column(string path) => Number(path.Split(' ')[4]);

    /// <summary>The y a detour returns along: "M x y H out V channel H back V y H x".</summary>
    private static double Channel(string path) => Number(path.Split(' ')[6]);

    private static int Commands(string path) => path.Split(' ').Count(token => token is "H" or "V");

    private static double Number(string token) => double.Parse(token, CultureInfo.InvariantCulture);
}
