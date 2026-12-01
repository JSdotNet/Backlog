using Backlog.Mobile.UI.Components;
using Backlog.Mobile.UI.Notes;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone's journal past days (.devbook/domain/inbox/features.md#journal-on-the-phone,
/// local ADR 0076 §7): opened from the back control of the Journal's day, a week strip
/// with today marked, a search over the journal notes the phone holds, and one card a
/// day, newest first, that opens the day in the Today layout, where it can be written to.
/// </summary>
public sealed class JournalDaysScreenTests
{
    /// <summary>Thursday 26 November, eight in the morning, on a phone whose local zone
    /// is UTC — the fake clock's. Each test writes forward from here to Monday 30.</summary>
    private static readonly DateTimeOffset Thursday = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Today_s_back_control_opens_the_past_days()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Thursday));
        var app = host.Open("journal");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-back']")));

        var back = app.Find("[data-testid='journal-back']");
        Assert.Equal("Past days", back.GetAttribute("aria-label"));
        Assert.EndsWith("journal/days", back.GetAttribute("href"), StringComparison.Ordinal);

        host.Navigation.NavigateTo("journal/days");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-days']")));
        Assert.Equal("Journal", app.Find("h1").TextContent);
        Assert.Contains("tab-bar__tab--active", app.Find("[data-testid='tab-bar-journal']").ClassList);
        Assert.Contains("No days yet", app.Find("[data-testid='journal-days-empty']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_card_a_day_newest_first_with_its_counts_and_first_line()
    {
        var clock = new FakeTimeProvider(Thursday);
        using var host = ShellHost.Paired(clock: clock);
        await WriteThreeDaysAsync(host, clock);

        var app = OpenDays(host);

        app.WaitForAssertion(() => Assert.Equal(3, app.FindAll("[data-testid='journal-day']").Count));
        Assert.Equal(["Today", "Fri 27 Nov", "Thu 26 Nov"], Texts(app, "journal-day-name"));
        Assert.Equal(["1 entry", "2 entries · 1 → inbox", "3 entries · 2 → inbox"], Texts(app, "journal-day-counts"));
        Assert.Equal(
            ["Slept badly, coffee early.", "Ledger demo went well", "Dentist 14:00"],
            Texts(app, "journal-day-first"));

        var hrefs = app.FindAll("[data-testid='journal-day']").Select(card => card.GetAttribute("href")).ToList();
        Assert.EndsWith("journal", hrefs[0], StringComparison.Ordinal);
        Assert.EndsWith("journal/2026-11-27", hrefs[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_week_strip_ends_on_today_and_marks_it()
    {
        var clock = new FakeTimeProvider(Thursday);
        using var host = ShellHost.Paired(clock: clock);
        await WriteThreeDaysAsync(host, clock);

        var app = OpenDays(host);

        var days = app.FindAll("[data-testid='journal-week-day']");
        Assert.Equal(7, days.Count);
        Assert.Equal(["24", "25", "26", "27", "28", "29", "30"], days.Select(day => day.QuerySelector(".journal-week__number")!.TextContent));

        var today = Assert.Single(days, day => day.GetAttribute("aria-current") == "date");
        Assert.Same(days[6], today);
        Assert.Contains("journal-week__day--today", today.ClassList);
        Assert.Contains("Monday 30 November, today", today.TextContent, StringComparison.Ordinal);

        // A day the phone holds no journal for is drawn faint and says so.
        Assert.Contains("journal-week__day--empty", days[5].ClassList);
        Assert.Contains("nothing jotted", days[5].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("journal-week__day--empty", days[3].ClassList);
    }

    [Fact]
    public async Task Search_narrows_the_days_to_those_with_a_matching_line()
    {
        var clock = new FakeTimeProvider(Thursday);
        using var host = ShellHost.Paired(clock: clock);
        await WriteThreeDaysAsync(host, clock);

        var app = OpenDays(host);
        Assert.Equal("Search all days", app.Find("[data-testid='journal-search'] input").GetAttribute("placeholder"));

        app.Find("[data-testid='journal-search'] input").Input("gtd");

        app.WaitForAssertion(() => Assert.Equal(["Thu 26 Nov"], Texts(app, "journal-day-name")));
        // The card shows the line that matched rather than the day's first.
        Assert.Equal(["Read 40 pages of GTD"], Texts(app, "journal-day-first"));

        app.Find("[data-testid='journal-search'] input").Input("nothing like this");
        app.WaitForAssertion(() => Assert.Contains(
            "No day holds those words", app.Find("[data-testid='journal-days-empty']").TextContent, StringComparison.Ordinal));

        app.Find("[data-testid='journal-search'] input").Input(string.Empty);
        app.WaitForAssertion(() => Assert.Equal(3, app.FindAll("[data-testid='journal-day']").Count));
    }

    [Fact]
    public async Task A_card_opens_its_day_in_the_today_layout_and_a_line_written_there_joins_that_day()
    {
        var clock = new FakeTimeProvider(Thursday);
        using var host = ShellHost.Paired(clock: clock);
        await WriteThreeDaysAsync(host, clock);

        var app = OpenDays(host);
        host.Navigation.NavigateTo(app.FindAll("[data-testid='journal-day']")[1].GetAttribute("href")!);

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-today']")));
        Assert.Equal("Fri 27 Nov", app.Find("h1").TextContent);
        Assert.Equal("Friday 27 November", app.Find("[data-testid='journal-date']").TextContent);
        Assert.Equal(2, app.FindAll("[data-testid='journal-entry']").Count);
        Assert.NotNull(app.Find("[data-testid='journal-back']"));

        app.Find("[data-testid='journal-composer'] textarea").Input("Forgot: called the garage");
        app.Find("[data-testid='journal-send']").Click();

        app.WaitForAssertion(() => Assert.Equal(3, app.FindAll("[data-testid='journal-entry']").Count));
        var notes = host.Service<NoteViewProjection>();
        Assert.EndsWith("- 09:12 Forgot: called the garage #work", notes.Journal(new DateOnly(2026, 11, 27))!.Body, StringComparison.Ordinal);
        Assert.Equal("- 09:12 Slept badly, coffee early. #personal", notes.Journal(new DateOnly(2026, 11, 30))!.Body);
    }

    [Fact]
    public void An_address_naming_today_or_a_day_to_come_opens_today()
    {
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Thursday));
        var app = host.Open("journal/2026-12-25");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-today']")));
        Assert.Equal("Today", app.Find("h1").TextContent);
        Assert.Equal("Thursday 26 November", app.Find("[data-testid='journal-date']").TextContent);
    }

    /// <summary>Thursday's three lines, two of them tasks; Friday's two, one a task;
    /// Monday's one, at twelve past nine, where the clock is left.</summary>
    private static async Task WriteThreeDaysAsync(ShellHost host, FakeTimeProvider clock)
    {
        var notes = host.Service<NoteViewProjection>();

        await notes.AppendJournalLineAsync("Dentist 14:00", "personal", isTask: true, cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromHours(1));
        await notes.AppendJournalLineAsync("Read 40 pages of GTD", "personal", cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromHours(1));
        await notes.AppendJournalLineAsync("Book the venue", "work", isTask: true, cancellationToken: Cancellation);

        clock.SetUtcNow(new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero));
        await notes.AppendJournalLineAsync("Ledger demo went well", "work", cancellationToken: Cancellation);
        clock.Advance(TimeSpan.FromHours(1));
        await notes.AppendJournalLineAsync("Follow up on dossier closing", "work", isTask: true, cancellationToken: Cancellation);

        clock.SetUtcNow(new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.Zero));
        await notes.AppendJournalLineAsync("Slept badly, coffee early.", "personal", cancellationToken: Cancellation);
    }

    private static IRenderedComponent<Routes> OpenDays(ShellHost host)
    {
        var app = host.Open("journal/days");
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='journal-days']")));
        return app;
    }

    private static List<string> Texts(IRenderedComponent<Routes> app, string testId) =>
        [.. app.FindAll($"[data-testid='{testId}']").Select(element => element.TextContent.Trim())];
}
