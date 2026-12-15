using System.Globalization;

using Microsoft.JSInterop;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// How the graduated axis reads the near term, read off the rendered timeline: which
/// columns it rules around today, how far back it rules, how it fills the width it is
/// given and where it opens, and that a date not worked keeps its column's width
/// (requirements.plan.md, "Reading the near term closely").
/// </summary>
public sealed class RoadmapNearTermAxisTests
{
    /// <summary>Monday 12 October 2026: last week is 5 to 11 October.</summary>
    private static readonly DateOnly Monday12October = new(2026, 10, 12);

    private static DateOnly October(int day) => new(2026, 10, day);

    [Fact]
    public void Reading_the_roadmap_on_Monday_12_October()
    {
        WithCulture("en-US", () =>
        {
            // Given today is Monday 12 October
            using var context = Loose();
            var bars = new[] { new RoadmapBar("a", "backlog::Planned", "A", October(12), October(30)) };

            // When the roadmap opens
            var view = Render(context, Monday12October, bars);

            // Then each date from Monday 5 to Sunday 25 October has a column
            var days = view.FindAll(".roadmap-timeline__quarter--day")
                .Select(head => head.GetAttribute("title")!)
                .ToList();
            var expectedDays = Enumerable.Range(5, 21)
                .Select(day => October(day).ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture))
                .ToList();
            Assert.Equal(expectedDays.Count, days.Count);
            Assert.All(expectedDays.Zip(days), pair => Assert.StartsWith(pair.First, pair.Second, StringComparison.Ordinal));

            // And each week from Monday 14 September and from Monday 26 October, three
            // either side, has one
            var weeks = view.FindAll(".roadmap-timeline__quarter--week")
                .Select(head => head.GetAttribute("title")!)
                .ToList();
            DateOnly[] expectedWeeks =
            [
                new(2026, 9, 14), new(2026, 9, 21), new(2026, 9, 28),
                new(2026, 10, 26), new(2026, 11, 2), new(2026, 11, 9)
            ];
            Assert.Equal(expectedWeeks.Length, weeks.Count);
            Assert.All(expectedWeeks.Zip(weeks), pair =>
                Assert.Contains($", from {pair.First.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}", pair.Second, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Nothing_before_September()
    {
        WithCulture("en-US", () =>
        {
            // Given today is Monday 12 October and nothing drawn starts before Monday
            // 14 September — the earliest bar starts on that very day
            using var context = Loose();
            var bars = new[]
            {
                new RoadmapBar("old", "backlog::Planned", "Old", new DateOnly(2026, 9, 14), new DateOnly(2026, 9, 18), Locked: true),
                new RoadmapBar("a", "backlog::Planned::2", "A", October(12), October(30))
            };

            // When the roadmap opens
            var view = Render(context, Monday12October, bars);

            // Then the axis starts on Monday 14 September
            var first = view.FindAll(".roadmap-timeline__quarter")
                .OrderBy(head => LeftOf(head.GetAttribute("style")!))
                .First();
            Assert.Equal(0, LeftOf(first.GetAttribute("style")!), 6);
            Assert.StartsWith("Week 38, from 14 Sep 2026", first.GetAttribute("title"), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_short_plan()
    {
        // Given a plan whose last bar ends on Friday 23 October, read on Monday 12 October,
        // on a screen wider than the chart from last week on is at its natural width
        using var context = Loose();
        var bars = new[] { new RoadmapBar("a", "backlog::Planned", "A", October(12), October(23)) };
        var view = Render(context, Monday12October, bars, testId: "rm");
        var naturalTrack = WidthOf(view.Find(".roadmap-timeline__track").GetAttribute("style")!);
        var naturalLastWeek = LeftOf(view.Find("[data-testid='rm-day-2026-10-05']").GetAttribute("style")!);
        var screen = (naturalTrack - naturalLastWeek) * 1.5;

        // When the roadmap opens
        view.InvokeAsync(() => view.Instance.Measured(screen));

        // Then the chart starts at Monday 5 October and its columns reach the right edge
        var lastWeek = LeftOf(view.Find("[data-testid='rm-day-2026-10-05']").GetAttribute("style")!);
        var scroll = context.JSInterop.Invocations.Last(invocation => invocation.Identifier == "backlogRoadmapTimeline.scrollTo");
        Assert.Equal(lastWeek, (double)scroll.Arguments[1]!, 3);
        Assert.Equal(screen, WidthOf(view.Find(".roadmap-timeline__track").GetAttribute("style")!) - lastWeek, 2);
    }

    [Fact]
    public void A_weekend_column()
    {
        // Given a working week of Monday to Friday
        using var context = Loose();
        static double Planned(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 8.5;
        var bars = new[] { new RoadmapBar("a", "backlog::Planned", "A", October(12), October(30)) };

        // When the roadmap draws the days of this week
        var view = Render(context, Monday12October, bars, testId: "rm", plannedHoursOn: Planned);

        // Then Saturday and Sunday are as wide as Friday
        var friday = WidthOf(view.Find("[data-testid='rm-day-2026-10-16']").GetAttribute("style")!);
        Assert.Contains("roadmap-timeline__quarter--weekend", view.Find("[data-testid='rm-day-2026-10-17']").ClassName);
        Assert.Equal(friday, WidthOf(view.Find("[data-testid='rm-day-2026-10-17']").GetAttribute("style")!), 6);
        Assert.Equal(friday, WidthOf(view.Find("[data-testid='rm-day-2026-10-18']").GetAttribute("style")!), 6);
    }

    private static BunitContext Loose()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context;
    }

    private static IRenderedComponent<RoadmapTimeline> Render(
        BunitContext context,
        DateOnly today,
        IReadOnlyList<RoadmapBar> bars,
        string? testId = null,
        Func<DateOnly, double>? plannedHoursOn = null) =>
        context.Render<RoadmapTimeline>(parameters =>
        {
            parameters
                .Add(timeline => timeline.Groups,
                [
                    new RoadmapGroup("backlog", "backlog",
                    [
                        new RoadmapRow("backlog::Planned", string.Empty),
                        new RoadmapRow("backlog::Planned::2", string.Empty)
                    ])
                ])
                .Add(timeline => timeline.Bars, bars)
                .Add(timeline => timeline.Today, today)
                .Add(timeline => timeline.Graduated, true)
                // A toggle listener, as the roadmap band gives one, so each day head is
                // the button that carries the date in its test id.
                .Add(timeline => timeline.OnDayToggled, (DateOnly _) => { });

            if (testId is not null) parameters.Add(timeline => timeline.TestId, testId);
            if (plannedHoursOn is not null) parameters.Add(timeline => timeline.PlannedHoursOn, plannedHoursOn);
        });

    private static double LeftOf(string style) => Number(style, "left:");

    private static double WidthOf(string style) => Number(style, "width:");

    private static double Number(string style, string property)
    {
        var start = style.IndexOf(property, StringComparison.Ordinal) + property.Length;
        var end = style.IndexOf("rem", start, StringComparison.Ordinal);

        return double.Parse(style[start..end].Trim(), CultureInfo.InvariantCulture);
    }

    private static void WithCulture(string name, Action test)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try
        {
            test();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
