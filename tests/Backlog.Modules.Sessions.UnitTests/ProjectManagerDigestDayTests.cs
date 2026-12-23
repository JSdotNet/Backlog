namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The day a project manager's digest is read by (local ADR 0094 §16 step 9) is the person's local
/// day, as the dispatcher's count of today's runs reads it: its bounds are local midnights, a
/// midnight a clock change skips starts the day at the first moment that exists, and the wire
/// names round-trip.
/// </summary>
public sealed class ProjectManagerDigestDayTests
{
    private static readonly TimeZoneInfo FiveBehind = TimeZoneInfo.CreateCustomTimeZone("Test-5", TimeSpan.FromHours(-5), "Test-5", "Test-5");

    // Summer time from 00:00 on the second Sunday of March to 00:00 on the first Sunday of
    // November: the March midnight does not exist.
    private static readonly TimeZoneInfo MidnightSpringForward = TimeZoneInfo.CreateCustomTimeZone(
        "Test-midnight-dst",
        TimeSpan.FromHours(-3),
        "Test-midnight-dst",
        "Test standard",
        "Test summer",
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2000, 1, 1),
                new DateTime(2099, 12, 31),
                TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 2, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 0, 0, 0), 11, 1, DayOfWeek.Sunday)),
        ]);

    [Fact]
    public void A_day_runs_from_local_midnight_to_the_next()
    {
        var (from, until) = ProjectManagers.DayBounds(new DateOnly(2026, 12, 15), FiveBehind);

        Assert.Equal(new DateTimeOffset(2026, 12, 15, 5, 0, 0, TimeSpan.Zero), from);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 5, 0, 0, TimeSpan.Zero), until);
    }

    [Fact]
    public void An_instant_falls_on_its_local_day_not_its_UTC_one()
    {
        var earlyUtc = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 12, 14), ProjectManagers.DayOf(earlyUtc, FiveBehind));
        Assert.Equal(new DateOnly(2026, 12, 15), ProjectManagers.DayOf(earlyUtc, TimeZoneInfo.Utc));
    }

    [Fact]
    public void A_skipped_midnight_starts_the_day_at_the_first_moment_that_exists()
    {
        // The second Sunday of March 2026 is the 8th: local 00:00 to 00:59 never happens.
        var (from, until) = ProjectManagers.DayBounds(new DateOnly(2026, 3, 8), MidnightSpringForward);
        var (_, dayBeforeUntil) = ProjectManagers.DayBounds(new DateOnly(2026, 3, 7), MidnightSpringForward);

        Assert.Equal(dayBeforeUntil, from);
        Assert.Equal(new DateTimeOffset(2026, 3, 8, 3, 0, 0, TimeSpan.Zero), from);
        Assert.Equal(TimeSpan.FromHours(23), until - from);
    }

    [Theory]
    [InlineData(ProjectManagerDigestKind.Answer, "answer")]
    [InlineData(ProjectManagerDigestKind.GateDecision, "gate-decision")]
    [InlineData(ProjectManagerDigestKind.Steer, "steer")]
    [InlineData(ProjectManagerDigestKind.Verdict, "verdict")]
    [InlineData(ProjectManagerDigestKind.GatePassed, "gate-to-person")]
    [InlineData(ProjectManagerDigestKind.FollowUp, "follow-up")]
    public void Each_kind_has_one_wire_name(ProjectManagerDigestKind kind, string wire)
    {
        Assert.Equal(wire, ProjectManagers.WireName(kind));
        Assert.Equal(kind, ProjectManagers.KindOf(wire.ToUpperInvariant()));
    }

    [Fact]
    public void Only_the_steps_no_call_carries_are_recorded_by_the_project_manager()
    {
        Assert.DoesNotContain(ProjectManagerDigestKind.Answer, ProjectManagers.RecordedKinds);
        Assert.DoesNotContain(ProjectManagerDigestKind.GateDecision, ProjectManagers.RecordedKinds);
        Assert.Null(ProjectManagers.KindOf("pass-up"));
    }
}
