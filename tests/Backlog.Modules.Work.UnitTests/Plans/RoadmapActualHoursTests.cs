using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Plans;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.Plans;

/// <summary>
/// The actual hours a roadmap head shows: the person's working stretches, built per
/// session from their own turns, merged across sessions, cut where a working day starts
/// at 04:00 local and summed per date (ADR 0096 §11, verification 19 to 30).
/// <para>
/// Every test runs on a named zone rather than whatever zone CI is in, for the reason
/// the dashboard's local-hour grid takes its zone as a parameter: a split at midnight
/// asserted against an unknown zone is asserted against nothing.
/// </para>
/// </summary>
public sealed class RoadmapActualHoursTests
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    /// <summary>Saturday 3 October 2026, 14:00 in Amsterdam (summer time).</summary>
    private static readonly DateTimeOffset Now = At(2026, 10, 3, 14);

    private static readonly DateOnly Today = new(2026, 10, 3);

    private static readonly DateOnly Thursday = new(2026, 10, 1);

    private static readonly DateOnly Monday = new(2026, 9, 28);

    /// <summary>Monday 12 October 2026, 14:00 in Amsterdam: "now" in the scenarios of
    /// .devbook/domain/work/requirements.plan.md, which read Wednesday 7 and Thursday 8
    /// October.</summary>
    private static readonly DateTimeOffset ScenarioNow = At(2026, 10, 12, 14);

    private static readonly DateOnly Monday12 = new(2026, 10, 12);

    private static readonly DateOnly Wednesday7 = new(2026, 10, 7);

    private static readonly DateOnly Thursday8 = new(2026, 10, 8);

    [Fact]
    public async Task Two_turns_20_minutes_apart_join()
    {
        // Given the person prompted at 10:00 and the agent answered until 10:05, and
        // prompted again at 10:20 and the agent answered until 10:30
        var source = new StubActivity(Log(
            Session(
                "joined",
                turns: [On(Thursday8, 10), On(Thursday8, 10, 20)],
                Run(On(Thursday8, 10), On(Thursday8, 10, 5)),
                Run(On(Thursday8, 10, 20), On(Thursday8, 10, 30)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one stretch from 10:00 to 10:30
        Assert.Equal([(On(Thursday8, 10), On(Thursday8, 10, 30))], stretches);
    }

    [Fact]
    public async Task Two_turns_40_minutes_apart_stay_apart()
    {
        // Given the person prompted at 10:00 and the agent answered until 10:05, and
        // prompted again at 10:40 and the agent answered until 10:45
        var source = new StubActivity(Log(
            Session(
                "apart",
                turns: [On(Thursday8, 10), On(Thursday8, 10, 40)],
                Run(On(Thursday8, 10), On(Thursday8, 10, 5)),
                Run(On(Thursday8, 10, 40), On(Thursday8, 10, 45)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are two 5-minute stretches
        Assert.Equal(
            [(On(Thursday8, 10), On(Thursday8, 10, 5)), (On(Thursday8, 10, 40), On(Thursday8, 10, 45))],
            stretches);
    }

    [Fact]
    public async Task The_pause_counts_from_the_end_of_the_answer()
    {
        // Given the person prompted at 09:00 and the agent answered until 09:40, and
        // prompted again at 09:45 and the agent answered until 09:50 — 45 minutes after
        // the first prompt, so a pause counted from the prompt would split them
        var source = new StubActivity(Log(
            Session(
                "long-answer",
                turns: [On(Thursday8, 9), On(Thursday8, 9, 45)],
                Run(On(Thursday8, 9), On(Thursday8, 9, 40)),
                Run(On(Thursday8, 9, 45), On(Thursday8, 9, 50)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one stretch from 09:00 to 09:50
        Assert.Equal([(On(Thursday8, 9), On(Thursday8, 9, 50))], stretches);
    }

    [Fact]
    public async Task Moving_between_sessions_within_half_an_hour()
    {
        // Given on Thursday 8 October a stretch from 10:00 to 10:20 in one session and a
        // stretch from 10:40 to 11:00 in another
        var source = new StubActivity(Log(
            Session("one", turns: [On(Thursday8, 10)], Run(On(Thursday8, 10), On(Thursday8, 10, 20))),
            Session("two", turns: [On(Thursday8, 10, 40)], Run(On(Thursday8, 10, 40), On(Thursday8, 11)))));

        // When the axis shows that day
        var hours = await HoursOn(source, Thursday8, Thursday8);
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one hour, from 10:00 to 11:00
        Assert.Equal(TimeSpan.FromHours(1), hours[Thursday8]);
        Assert.Equal([(On(Thursday8, 10), On(Thursday8, 11))], stretches);
    }

    [Fact]
    public async Task An_evening_past_midnight_counts_on_its_own_date()
    {
        // Given one stretch from 23:00 on Wednesday 7 October to 02:00 on Thursday 8 October
        var source = new StubActivity(Log(
            Session("late", turns: [On(Wednesday7, 23)], Run(On(Wednesday7, 23), On(Thursday8, 2)))));

        // When the axis shows both days
        var hours = await HoursOn(source, Wednesday7, Thursday8);

        // Then Wednesday 7 October's actual hours are 3 hours and Thursday 8 October gains none
        Assert.Equal(TimeSpan.FromHours(3), hours[Wednesday7]);
        Assert.Equal(TimeSpan.Zero, hours.GetValueOrDefault(Thursday8));
    }

    [Fact]
    public async Task A_stretch_across_four_in_the_morning_counts_toward_both_dates()
    {
        // Given one stretch from 03:00 to 05:00 on Thursday 8 October
        var source = new StubActivity(Log(
            Session("all-night", turns: [On(Thursday8, 3)], Run(On(Thursday8, 3), On(Thursday8, 5)))));

        // When the axis shows both days
        var hours = await HoursOn(source, Wednesday7, Thursday8);

        // Then Wednesday 7 October gains 1 hour and Thursday 8 October gains 1 hour
        Assert.Equal(TimeSpan.FromHours(1), hours[Wednesday7]);
        Assert.Equal(TimeSpan.FromHours(1), hours[Thursday8]);
    }

    [Fact]
    public async Task An_open_stretch_counts_up_to_now()
    {
        // Given it is 14:00 on Monday 12 October and the agent has been answering the
        // person's 13:30 turn since then — its last event two minutes ago, inside the gap
        // that ends a run, so the answer may still be running
        var source = new StubActivity(Log(
            Session("open", turns: [On(Monday12, 13, 30)], Run(On(Monday12, 13, 30), On(Monday12, 13, 58)))));

        // When the axis shows today
        var hours = await HoursOn(source, Monday12, Monday12);

        // Then today's actual hours are 30 minutes
        Assert.Equal(TimeSpan.FromMinutes(30), hours[Monday12]);
    }

    [Fact]
    public async Task A_stretch_ends_at_the_end_of_the_reply()
    {
        // Given the person prompted at 11:00, the agent answered until 11:45, and the
        // person made no turn after it
        var source = new StubActivity(Log(
            Session("answered", turns: [On(Thursday8, 11)], Run(On(Thursday8, 11), On(Thursday8, 11, 45)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one stretch of 45 minutes, from 11:00 to 11:45
        var stretch = Assert.Single(stretches);
        Assert.Equal((On(Thursday8, 11), On(Thursday8, 11, 45)), stretch);
        Assert.Equal(TimeSpan.FromMinutes(45), stretch.End - stretch.Start);
    }

    [Fact]
    public async Task Overnight_subagent_work_adds_nothing()
    {
        // Given the reply to the person's last turn on Wednesday 7 October ended at 22:10,
        // and subagents worked on until 06:00 on Thursday 8 October with no human turn —
        // the session answering their hand-backs all night
        var log = Log(Session(
            "orchestrator",
            turns: [On(Wednesday7, 22)],
            Run(On(Wednesday7, 22), On(Wednesday7, 22, 10)),
            Run(On(Wednesday7, 23), On(Thursday8, 6)))) with
        {
            Subagents =
            [
                new SubagentActivity(
                    "agent-1",
                    "orchestrator",
                    AgentSessionKind.Claude,
                    "tower",
                    "DEV-TOWER",
                    [Run(On(Wednesday7, 22, 10), On(Thursday8, 6))])
            ]
        };

        // When the axis shows Thursday 8 October
        var hours = await HoursOn(new StubActivity(log), Wednesday7, Thursday8);

        // Then the subagent work adds no actual hours
        Assert.Equal(TimeSpan.FromMinutes(10), hours[Wednesday7]);
        Assert.Equal(TimeSpan.Zero, hours.GetValueOrDefault(Thursday8));
    }

    [Fact]
    public async Task Overlapping_stretches_count_once()
    {
        // Given on Thursday 8 October a stretch from 14:00 to 15:00 on one paired machine
        // and a stretch from 14:30 to 15:30 on the other
        var source = new StubActivity(Log(
            Session("here", turns: [On(Thursday8, 14)], Run(On(Thursday8, 14), On(Thursday8, 15))),
            new AgentSessionActivity(
                "laptop",
                AgentSessionKind.Claude,
                "laptop",
                "DEV-LAPTOP",
                [Run(On(Thursday8, 14, 30), On(Thursday8, 15, 30))],
                [])
            {
                HumanTurns = [On(Thursday8, 14, 30)],
                Origin = AgentSessionOrigin.Replicated
            }));

        // When the axis shows that day
        var hours = await HoursOn(source, Thursday8, Thursday8);

        // Then its actual hours are 1.5 hours
        Assert.Equal(TimeSpan.FromHours(1.5), hours[Thursday8]);
    }

    [Fact]
    public async Task A_session_replicated_from_a_paired_device_counts_and_overlaps_once()
    {
        var source = new StubActivity(Log(
            Session("here", turns: [On(Thursday, 9)], Run(On(Thursday, 9), On(Thursday, 11))),
            Session("laptop", turns: [On(Thursday, 10)], Run(On(Thursday, 10), On(Thursday, 13))) with
            {
                Origin = AgentSessionOrigin.Replicated
            }));

        var hours = await Read(source, Monday, Today);

        Assert.Equal(TimeSpan.FromHours(4), hours[Thursday]);
    }

    [Fact]
    public async Task A_hand_back_or_a_task_notification_is_not_a_human_turn()
    {
        // Given the person prompted at 10:00 and the agent answered until 10:05, and at
        // 10:20 a task notification and a hand-back made the agent answer until 10:40 —
        // the fold never marks either as a human turn, so that run has no turn behind it
        var source = new StubActivity(Log(
            Session(
                "notified",
                turns: [On(Thursday8, 10)],
                Run(On(Thursday8, 10), On(Thursday8, 10, 5)),
                Run(On(Thursday8, 10, 20), On(Thursday8, 10, 40)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one stretch from 10:00 to 10:05
        Assert.Equal([(On(Thursday8, 10), On(Thursday8, 10, 5))], stretches);
    }

    [Fact]
    public async Task An_answer_to_the_agent_s_question_is_a_human_turn()
    {
        // Given the person prompted at 10:00 and the agent asked a question at 10:10, and
        // the person answered at 10:25 and the agent answered until 10:35
        var source = new StubActivity(Log(
            Session(
                "asked",
                turns: [On(Thursday8, 10), On(Thursday8, 10, 25)],
                Run(On(Thursday8, 10), On(Thursday8, 10, 10)),
                Run(On(Thursday8, 10, 25), On(Thursday8, 10, 35)))));

        // When the axis shows Thursday 8 October
        var stretches = await StretchesOn(source, Thursday8);

        // Then its actual hours are one stretch from 10:00 to 10:35
        Assert.Equal([(On(Thursday8, 10), On(Thursday8, 10, 35))], stretches);
    }

    [Fact]
    public async Task Today_counts_up_to_now()
    {
        // A source that reports a reply running past now, so the clip is what keeps
        // today honest rather than the source's good behaviour.
        var source = new StubActivity(Log(
            Session("running", turns: [On(Today, 12)], Run(On(Today, 12), On(Today, 17)))));

        var hours = await Read(source, Today, Today);

        Assert.Equal(TimeSpan.FromHours(2), hours[Today]);
    }

    [Fact]
    public async Task A_session_that_does_not_record_who_made_a_turn()
    {
        // Given a Copilot session ran from 09:00 to 12:00 on Thursday 8 October — its
        // stream cannot say who made a turn, so its record carries none
        var source = new StubActivity(Log(
            new AgentSessionActivity(
                "copilot",
                AgentSessionKind.Copilot,
                "tower",
                "DEV-TOWER",
                [Run(On(Thursday8, 9), On(Thursday8, 12))],
                [])));

        // When the axis shows that day
        var hours = await HoursOn(source, Thursday8, Thursday8);

        // Then that session adds no actual hours
        Assert.Equal(TimeSpan.Zero, hours.GetValueOrDefault(Thursday8));
    }

    [Fact]
    public async Task A_wait_is_not_worked_time_after_the_stretch_has_ended()
    {
        // The agent stopped at 10:00 and nobody prompted it until 13:00: the stretch of
        // the 09:00 prompt ended with its reply, and the three hours count nothing.
        var source = new StubActivity(Log(
            new AgentSessionActivity(
                "waiting",
                AgentSessionKind.Claude,
                "tower",
                "DEV-TOWER",
                [Run(On(Thursday, 9), On(Thursday, 10))],
                [new AgentActivityWait(On(Thursday, 10), On(Thursday, 13))])
            {
                HumanTurns = [On(Thursday, 9)]
            }));

        var hours = await Read(source, Monday, Today);

        Assert.Equal(TimeSpan.FromHours(1), hours[Thursday]);
    }

    [Fact]
    public async Task No_activity_answers_an_empty_map_rather_than_no_answer()
    {
        var hours = await Read(new StubActivity(Log()), Monday, Today);

        Assert.NotNull(hours);
        Assert.Empty(hours);
    }

    [Fact]
    public async Task A_date_after_today_is_never_answered()
    {
        var source = new StubActivity(Log(
            Session("ahead", turns: [At(2026, 10, 5, 9)], Run(At(2026, 10, 5, 9), At(2026, 10, 5, 11)))));

        var hours = await Read(source, Monday, new DateOnly(2026, 10, 11));

        Assert.Empty(hours);
    }

    [Fact]
    public async Task A_range_entirely_after_today_reads_nothing()
    {
        var source = new StubActivity(Log(Session("any", turns: [On(Thursday, 9)], Run(On(Thursday, 9), On(Thursday, 10)))));

        var hours = await Read(source, new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 11));

        Assert.Empty(hours);
        Assert.Empty(source.Asked);
    }

    [Fact]
    public async Task The_source_is_asked_from_a_day_before_the_first_date_so_a_stretch_begun_before_it_is_whole()
    {
        var source = new StubActivity(Log());

        await Read(source, Monday, Today);

        Assert.Equal(At(2026, 9, 27, 4), Assert.Single(source.Asked));
    }

    [Fact]
    public async Task Time_before_the_first_date_is_not_counted_and_a_stretch_begun_then_still_joins()
    {
        // Prompted at 03:50 on Monday — still Sunday's working day — and again at 04:10:
        // one stretch, of which only Monday's part is asked for. Without the 03:50 turn
        // the Monday part would start at 04:10.
        var source = new StubActivity(Log(
            Session(
                "early",
                turns: [At(2026, 9, 28, 3).AddMinutes(50), At(2026, 9, 28, 4).AddMinutes(10)],
                Run(At(2026, 9, 28, 3).AddMinutes(50), At(2026, 9, 28, 3).AddMinutes(55)),
                Run(At(2026, 9, 28, 4).AddMinutes(10), At(2026, 9, 28, 4).AddMinutes(30)))));

        var hours = await Read(source, Monday, Today);

        Assert.Equal(TimeSpan.FromMinutes(30), Assert.Single(hours).Value);
    }

    [Fact]
    public async Task The_day_the_clocks_go_back_has_twenty_five_hours()
    {
        // 25 October 2026: Amsterdam leaves summer time at 03:00 and repeats an hour, inside
        // the working day of the 24th, which runs to 04:00 on the 25th.
        var time = Clock(At(2026, 10, 27, 12));
        var source = new StubActivity(Log(
            Session("all-day", turns: [At(2026, 10, 24, 4)], Run(At(2026, 10, 24, 4), At(2026, 10, 25, 4)))));

        var hours = await new RoadmapActualHours(source, time)
            .ReadAsync(new DateOnly(2026, 10, 24), new DateOnly(2026, 10, 25), TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromHours(25), Assert.Single(hours!).Value);
    }

    [Fact]
    public async Task A_host_without_session_activity_cannot_state_the_hours()
    {
        var hours = await new RoadmapActualHours(null, Clock(Now))
            .ReadAsync(Monday, Today, TestContext.Current.CancellationToken);

        Assert.Null(hours);
    }

    [Fact]
    public async Task With_the_sessions_area_switched_off_the_hours_are_not_read()
    {
        var source = new StubActivity(Log(Session("any", turns: [On(Thursday, 9)], Run(On(Thursday, 9), On(Thursday, 10)))));

        var hours = await new RoadmapActualHours(source, Clock(Now), new Features(sessions: false))
            .ReadAsync(Monday, Today, TestContext.Current.CancellationToken);

        Assert.Null(hours);
        Assert.Empty(source.Asked);
    }

    [Fact]
    public async Task With_the_sessions_area_on_the_hours_are_read()
    {
        var source = new StubActivity(Log(Session("any", turns: [On(Thursday, 9)], Run(On(Thursday, 9), On(Thursday, 10)))));

        var hours = await new RoadmapActualHours(source, Clock(Now), new Features(sessions: true))
            .ReadAsync(Monday, Today, TestContext.Current.CancellationToken);

        Assert.Equal(TimeSpan.FromHours(1), Assert.Single(hours!).Value);
    }

    [Fact]
    public async Task A_failed_read_surfaces_to_the_caller()
    {
        var source = new StubActivity(Log()) { Failure = new IOException("transcript locked") };

        await Assert.ThrowsAsync<IOException>(() => Read(source, Monday, Today));
    }

    [Fact]
    public async Task The_report_lists_every_begun_day_and_each_day_sums_to_its_head()
    {
        var log = Log(
            Session("one", turns: [On(Thursday, 10)], Run(On(Thursday, 10), On(Thursday, 10, 20))),
            Session("two", turns: [On(Thursday, 10, 40)], Run(On(Thursday, 10, 40), On(Thursday, 11))),
            Session("late", turns: [At(2026, 9, 30, 23)], Run(At(2026, 9, 30, 23), At(2026, 10, 1, 2))));
        var adapter = new RoadmapActualHours(new StubActivity(log), Clock(Now));

        var days = await adapter.ReadDaysAsync(Monday, new DateOnly(2026, 10, 11), TestContext.Current.CancellationToken);
        var heads = await adapter.ReadAsync(Monday, new DateOnly(2026, 10, 11), TestContext.Current.CancellationToken);

        Assert.NotNull(days);
        Assert.Equal(Enumerable.Range(0, 6).Select(Monday.AddDays), days.Select(day => day.Date));
        Assert.All(days, day => Assert.Equal(heads!.GetValueOrDefault(day.Date), day.Worked));
        Assert.Empty(days.Single(day => day.Date == Monday).Stretches);
    }

    [Fact]
    public async Task A_stretch_in_the_report_names_its_sessions_and_counts_its_turns()
    {
        // 10:00 to 10:20 in one session, 10:40 to 11:00 in another: one stretch, two
        // sessions, two turns.
        var log = Log(
            Session("one", turns: [On(Thursday, 10)], Run(On(Thursday, 10), On(Thursday, 10, 20))),
            Session("two", turns: [On(Thursday, 10, 40)], Run(On(Thursday, 10, 40), On(Thursday, 11))));
        var names = new StubSessionSource(
            Named("one", "Roadmap heads", "JSdotNet/Backlog"),
            Named("two", "Hours report", null));

        var days = await new RoadmapActualHours(new StubActivity(log), Clock(Now), sessions: names)
            .ReadDaysAsync(Thursday, Thursday, TestContext.Current.CancellationToken);

        var stretch = Assert.Single(Assert.Single(days!).Stretches);
        Assert.Equal(On(Thursday, 10), stretch.Start);
        Assert.Equal(On(Thursday, 11), stretch.End);
        Assert.Equal(TimeSpan.FromHours(2), stretch.Start.Offset);
        Assert.Equal(2, stretch.Turns);
        Assert.Equal(
            [new("Roadmap heads", "JSdotNet/Backlog", "DEV-TOWER"), new("Hours report", null, "DEV-TOWER")],
            stretch.Sessions);
    }

    [Fact]
    public async Task A_session_with_no_known_title_is_named_by_its_id()
    {
        var log = Log(Session("abc123", turns: [On(Thursday, 9)], Run(On(Thursday, 9), On(Thursday, 10))));

        var days = await new RoadmapActualHours(new StubActivity(log), Clock(Now))
            .ReadDaysAsync(Thursday, Thursday, TestContext.Current.CancellationToken);

        Assert.Equal("abc123", Assert.Single(Assert.Single(Assert.Single(days!).Stretches).Sessions).Title);
    }

    [Fact]
    public async Task The_report_is_not_stated_where_the_hours_are_not()
    {
        var days = await new RoadmapActualHours(null, Clock(Now))
            .ReadDaysAsync(Monday, Today, TestContext.Current.CancellationToken);

        Assert.Null(days);
    }

    /// <summary>The working stretches the report draws on a date, as of <see cref="ScenarioNow"/>.</summary>
    private static async Task<IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)>> StretchesOn(
        IAgentActivitySource source,
        DateOnly date)
    {
        var days = await new RoadmapActualHours(source, Clock(ScenarioNow))
            .ReadDaysAsync(date, date, TestContext.Current.CancellationToken);

        Assert.NotNull(days);
        return [.. Assert.Single(days).Stretches.Select(stretch => (stretch.Start, stretch.End))];
    }

    /// <summary>The actual hours the heads read over a range, as of <see cref="ScenarioNow"/>.</summary>
    private static async Task<IReadOnlyDictionary<DateOnly, TimeSpan>> HoursOn(
        IAgentActivitySource source,
        DateOnly from,
        DateOnly through)
    {
        var hours = await new RoadmapActualHours(source, Clock(ScenarioNow))
            .ReadAsync(from, through, TestContext.Current.CancellationToken);

        Assert.NotNull(hours);
        return hours;
    }

    private static AgentSession Named(string id, string title, string? repository) =>
        new(id, AgentSessionKind.Claude, "tower", "DEV-TOWER", title, "D:/Repos", repository, null, null, Now, AgentSessionState.Finished, null, AgentSessionOrigin.Local);

    private static async Task<IReadOnlyDictionary<DateOnly, TimeSpan>> Read(
        IAgentActivitySource source,
        DateOnly from,
        DateOnly through)
    {
        var hours = await new RoadmapActualHours(source, Clock(Now))
            .ReadAsync(from, through, TestContext.Current.CancellationToken);

        Assert.NotNull(hours);
        return hours;
    }

    private static FakeTimeProvider Clock(DateTimeOffset now)
    {
        var time = new FakeTimeProvider(now);
        time.SetLocalTimeZone(Amsterdam);
        return time;
    }

    /// <summary>An Amsterdam wall-clock hour as the instant it names.</summary>
    private static DateTimeOffset At(int year, int month, int day, int hour)
    {
        var local = new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Amsterdam.GetUtcOffset(local));
    }

    /// <summary>An Amsterdam wall-clock time on a date as the instant it names.</summary>
    private static DateTimeOffset On(DateOnly date, int hour, int minute = 0) =>
        At(date.Year, date.Month, date.Day, hour).AddMinutes(minute);

    private static AgentActivityRun Run(DateTimeOffset from, DateTimeOffset to) => new(from, to);

    private static AgentSessionActivity Session(string id, DateTimeOffset[] turns, params AgentActivityRun[] runs) =>
        new(id, AgentSessionKind.Claude, "tower", "DEV-TOWER", runs, []) { HumanTurns = turns };

    private static AgentActivityLog Log(params AgentSessionActivity[] sessions) =>
        new(sessions, [], DateTimeOffset.MinValue, TimeSpan.FromMinutes(5));

    private sealed class StubActivity(AgentActivityLog log) : IAgentActivitySource
    {
        public List<DateTimeOffset> Asked { get; } = [];

        public Exception? Failure { get; init; }

        public Task<AgentActivityLog> GetActivityAsync(DateTimeOffset since, CancellationToken cancellationToken = default)
        {
            Asked.Add(since);
            return Failure is null ? Task.FromResult(log) : Task.FromException<AgentActivityLog>(Failure);
        }
    }

    private sealed class Features(bool sessions) : IAppFeatureSettings
    {
        public event Action? Changed { add { } remove { } }

        public AppFeatureSettings Current { get; } = new();

        public string SettingsPath => "features.json";

        public bool IsEnabled(string key) =>
            key == SessionFeatures.Sessions ? sessions : throw new ArgumentException("Unknown feature " + key, nameof(key));

        public string? SetEnabled(string key, bool enabled) => null;
    }
}
