using Backlog.Modules.Capture.Adapters.EventPages;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.UnitTests;

/// <summary>
/// How an edition is written up: the "When" line as short as its dates allow,
/// and the entry a page with no date arrives as.
/// </summary>
public sealed class EventPageEntriesTests
{
    private static readonly DateOnly Day = new(2026, 11, 27);

    [Fact]
    public void When_says_only_what_the_source_gave()
    {
        var hour = TimeSpan.FromHours(1);

        Assert.Equal("27 November 2026", EventPageEntries.When(new(Day), null));
        Assert.Equal("27 November 2026, 16:30", EventPageEntries.When(new(Day, new TimeOnly(16, 30)), null));
        Assert.Equal("27 November 2026, 16:30 (+01:00)", EventPageEntries.When(new(Day, new TimeOnly(16, 30), hour), new(Day)));
        Assert.Equal("27 November 2026, 09:00 (-05:30)", EventPageEntries.When(new(Day, new TimeOnly(9, 0), new TimeSpan(-5, -30, 0)), null));
        Assert.Equal(
            "27 November 2026, 16:30 – 20:00 (+01:00)",
            EventPageEntries.When(new(Day, new TimeOnly(16, 30), hour), new(Day, new TimeOnly(20, 0), hour)));
        Assert.Equal(
            "27 November 2026, 16:30 (+01:00) – 28 November 2026",
            EventPageEntries.When(new(Day, new TimeOnly(16, 30), hour), new(Day.AddDays(1))));
    }

    [Fact]
    public void A_run_of_days_is_written_as_short_as_its_months_and_years_allow()
    {
        Assert.Equal("26 – 28 October 2026", EventPageEntries.When(new(new DateOnly(2026, 10, 26)), new(new DateOnly(2026, 10, 28))));
        Assert.Equal("30 September – 2 October 2026", EventPageEntries.When(new(new DateOnly(2026, 9, 30)), new(new DateOnly(2026, 10, 2))));
        Assert.Equal("30 December 2026 – 2 January 2027", EventPageEntries.When(new(new DateOnly(2026, 12, 30)), new(new DateOnly(2027, 1, 2))));
    }

    /// <summary>A page title that would close the link early is escaped.</summary>
    [Fact]
    public void An_undated_entry_reads_on_its_own()
    {
        var entry = EventPageEntries.Undated(new WatchedPage("https://example.org/(events)", "Events [archive]"));

        Assert.Equal(
            "No date was found on the page.\n\nRead from [Events \\[archive\\]](<https://example.org/(events)>)",
            entry.BodyMd);
        Assert.Equal(new CaptureEventFacts(null, null, null, "https://example.org/(events)", "Events [archive]"), entry.Facts!.Event);
    }
}
