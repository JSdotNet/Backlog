namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The Events view's pure rules (<c>.devbook/domain/brain/features.md#events</c>):
/// a conference note and a session read from their <c>meta</c> blocks, events
/// gathered by slug, the date range and days attended, the chips, the days and
/// their order, the pill, a session's sections and links, and where a slide
/// photo's path leads.
/// </summary>
public sealed class BrainEventsTests
{
    private static BrainConference Conference(string slug, string title, string? start, string? end, string? location = null) =>
        new($"resources/{slug}/{slug}.md", title, slug, Day(start), Day(end), location, null, false);

    private static BrainConferenceSession Session(
        string path,
        string? slug,
        string? date,
        string? time = null,
        string notes = "",
        bool watchLater = false,
        string? title = null) =>
        new(path, title ?? path, slug, Day(date), time is null ? null : TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture), null, null, watchLater, null, false, notes, [], null, null);

    private static DateOnly? Day(string? date) =>
        date is null ? null : DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void A_conference_note_reads_its_slug_dates_and_location_else_its_file_name()
    {
        var techorama = BrainEvents.ParseConference(
            "resources/techorama/index.md",
            "# Techorama 2026\n\n```meta\ntype: conference\nevent: Techorama-2026\nlocation: Utrecht\nstart: 2026-10-26\nend: 2026-10-28\nlife: work\n```\n\nThe outline.\n")!;

        Assert.Equal("Techorama 2026", techorama.Title);
        Assert.Equal("techorama-2026", techorama.Slug);
        Assert.Equal(new DateOnly(2026, 10, 26), techorama.Start);
        Assert.Equal(new DateOnly(2026, 10, 28), techorama.End);
        Assert.Equal("Utrecht", techorama.Location);
        Assert.Equal(BrainLife.Work, techorama.Life);

        Assert.Equal("techorama-2026", BrainEvents.ParseConference("resources/techorama-2026/techorama-2026.md", "# Techorama 2026\n\n```meta\ntype: conference\n```\n")!.Slug);
        Assert.Null(BrainEvents.ParseConference("a.md", "# A\n\n```meta\ntype: conference-session\n```\n"));
        Assert.Null(BrainEvents.ParseConference("b.md", "---\ntype: conference\n---\n# B\n"));
    }

    [Fact]
    public void A_session_reads_its_fields_notes_photos_and_links()
    {
        var session = BrainEvents.ParseSession(
            "resources/techorama-2026/aspire.md",
            """
            # Aspire in production

            ```meta
            type: conference-session
            event: techorama-2026
            date: 2026-10-26
            time: 09:00
            room: Zaal 1
            speaker: Anna de Vries
            status: watch-later
            life: work
            ```

            ## Notes

            Dashboards first.
            ### A detail
            Then traces.

            ## Slide photos

            ![Slide 1](aspire/slide-01.jpg) ![Slide 2](<aspire/slide 02.jpg>)

            ## Slides and links

            - [Slides](https://example.org/slides.pdf)
            - [Recording (YouTube)](https://youtube.example/watch?v=1)
            - [Recording (Vimeo)](https://vimeo.example/2)
            - [Session page](https://techorama.example/aspire "The page")
            """.Replace("\r\n", "\n", StringComparison.Ordinal))!;

        Assert.Equal("Aspire in production", session.Title);
        Assert.Equal("techorama-2026", session.Event);
        Assert.Equal(new DateOnly(2026, 10, 26), session.Date);
        Assert.Equal("09:00", session.TimeText);
        Assert.Equal("Zaal 1", session.Room);
        Assert.Equal("Anna de Vries", session.Speaker);
        Assert.True(session.WatchLater);
        Assert.Equal("Dashboards first.\n### A detail\nThen traces.", session.Notes);
        Assert.True(session.WithNotes);
        Assert.Equal([new BrainSlidePhoto("Slide 1", "aspire/slide-01.jpg"), new BrainSlidePhoto("Slide 2", "aspire/slide 02.jpg")], session.Photos);
        Assert.Equal("https://youtube.example/watch?v=1", session.Recording);
        Assert.Equal("https://techorama.example/aspire", session.SessionPage);
        Assert.Equal("Monday 26 October 2026 · 09:00 · Zaal 1", BrainEvents.When(session));
    }

    [Fact]
    public void A_session_with_nothing_taken_has_no_notes_photos_or_links_and_only_web_links_open()
    {
        var bare = BrainEvents.ParseSession("s.md", "# Bare\n\n```meta\ntype: conference-session\ntime: late\n```\n\n## Notes\n\n-\n\n## Slides and links\n\n- [Recording](file:///c:/talk.mp4)\n- [Session page](javascript:alert(1))\n")!;

        Assert.Equal("-", bare.Notes);
        Assert.False(bare.WithNotes);
        Assert.Empty(bare.Photos);
        Assert.Null(bare.Recording);
        Assert.Null(bare.SessionPage);
        Assert.Null(bare.Time);
        Assert.Equal(string.Empty, BrainEvents.When(bare));
        Assert.Equal("09:00 · Zaal 1", BrainEvents.When(BrainEvents.ParseSession("u.md", "# U\n\n```meta\ntype: conference-session\ntime: 09:00\nroom: Zaal 1\n```\n")!));
        Assert.Null(BrainEvents.ParseSession("p.md", "# P\n\n```meta\ntype: person\n```\n"));
    }

    [Fact]
    public void Events_list_newest_first_by_title_and_date_range_with_no_event_last()
    {
        var events = BrainEvents.Events(
            [Conference("ndc-oslo-2026", "NDC Oslo 2026", "2026-06-08", "2026-06-12"), Conference("techorama-2026", "Techorama 2026", "2026-10-26", "2026-10-28")],
            [
                Session("a.md", "techorama-2026", "2026-10-26"),
                Session("b.md", "devdays-2025", "2025-05-21"),
                Session("c.md", "devdays-2025", "2025-05-20"),
                Session("d.md", null, "2026-11-01"),
            ]);

        Assert.Equal(
            ["Techorama 2026 · 26–28 Oct 2026", "NDC Oslo 2026 · 8–12 Jun 2026", "devdays-2025 · 20–21 May 2025", "No event · 1 Nov 2026"],
            events.Select(e => e.Label));
        Assert.Equal(["a.md"], events[0].Sessions.Select(session => session.Path));
        Assert.Null(events[^1].Slug);
        Assert.Equal(string.Empty, events[^1].Key);
    }

    [Fact]
    public void A_date_range_spells_out_one_day_a_month_months_and_years()
    {
        Assert.Equal("26 Oct 2026", BrainEvents.DateRange(new DateOnly(2026, 10, 26), null));
        Assert.Equal("26–28 Oct 2026", BrainEvents.DateRange(new DateOnly(2026, 10, 26), new DateOnly(2026, 10, 28)));
        Assert.Equal("30 Oct – 2 Nov 2026", BrainEvents.DateRange(new DateOnly(2026, 10, 30), new DateOnly(2026, 11, 2)));
        Assert.Equal("30 Dec 2026 – 2 Jan 2027", BrainEvents.DateRange(new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 2)));
        Assert.Null(BrainEvents.DateRange(null, null));
    }

    [Fact]
    public void The_header_reads_the_location_and_the_days_that_hold_a_session()
    {
        var techorama = BrainEvents.Events(
            [Conference("techorama-2026", "Techorama 2026", "2026-10-26", "2026-10-28", "Utrecht")],
            [Session("a.md", "techorama-2026", "2026-10-26"), Session("b.md", "techorama-2026", "2026-10-27"), Session("c.md", "techorama-2026", "2026-10-26"), Session("d.md", "techorama-2026", null)])[0];

        Assert.Equal("Utrecht · 26, 27 Oct 2026", BrainEvents.Where(techorama, techorama.Sessions));
        Assert.Equal("31 Oct, 1 Nov 2026", BrainEvents.DaysAttended([Session("a.md", null, "2026-11-01"), Session("b.md", null, "2026-10-31")]));
        Assert.Equal("31 Dec 2026, 1 Jan 2027", BrainEvents.DaysAttended([Session("a.md", null, "2027-01-01"), Session("b.md", null, "2026-12-31")]));
        Assert.Null(BrainEvents.DaysAttended([Session("a.md", null, null)]));
    }

    [Fact]
    public void The_chips_count_notes_and_watch_later_and_the_pill_follows_them()
    {
        var a = Session("a.md", "x", "2026-10-26", notes: "Good talk.");
        var b = Session("b.md", "x", "2026-10-26", notes: "Rewatch the demo.", watchLater: true);
        var c = Session("c.md", "x", "2026-10-26", notes: "  \n- \n");
        BrainConferenceSession[] all = [a, b, c];

        Assert.Equal(3, all.Count(session => BrainEvents.Matches(session, BrainSessionChip.All)));
        Assert.Equal([a, b], all.Where(session => BrainEvents.Matches(session, BrainSessionChip.WithNotes)));
        Assert.Equal([b], all.Where(session => BrainEvents.Matches(session, BrainSessionChip.WatchLater)));
        Assert.Equal(["Notes", "Watch later", "No notes"], all.Select(session => BrainEvents.PillLabel(session.Pill)));
    }

    [Fact]
    public void The_days_list_in_date_order_by_time_with_no_time_and_no_date_last()
    {
        var days = BrainEvents.Days(
        [
            Session("late.md", "x", "2026-10-27", "13:30"),
            Session("none.md", "x", null, "08:00"),
            Session("untimed.md", "x", "2026-10-27"),
            Session("early.md", "x", "2026-10-27", "09:00"),
            Session("first.md", "x", "2026-10-26", "16:00"),
        ]);

        Assert.Equal(["Monday 26 October 2026", "Tuesday 27 October 2026", "No date"], days.Select(day => day.Name));
        Assert.Equal(["early.md", "late.md", "untimed.md"], days[1].Sessions.Select(session => session.Path));
    }

    [Fact]
    public void A_photo_path_is_read_relative_to_the_session_and_never_leaves_the_brain()
    {
        Assert.Equal("resources/techorama-2026/techorama-2026/slide-01.jpg", BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "techorama-2026/slide-01.jpg"));
        Assert.Equal("resources/shared/slide.png", BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "../shared/./slide.png"));
        Assert.Equal("resources/techorama-2026/slide 02.jpg", BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "slide%2002.jpg"));
        Assert.Null(BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "../../../outside.jpg"));
        Assert.Null(BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "/etc/slide.jpg"));
        Assert.Null(BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "C:/slide.jpg"));
        Assert.Null(BrainEvents.PhotoPath("resources/techorama-2026/aspire.md", "https://example.org/slide.jpg"));
    }
}
