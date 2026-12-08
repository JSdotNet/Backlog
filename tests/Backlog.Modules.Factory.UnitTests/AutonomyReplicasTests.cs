using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// How an autonomy record another device sent meets this desktop's (local ADR 0081 §1 and §3).
/// The settings — limits, switches, reviewer, auto-merge, protected paths — follow whole-record
/// last-write-wins on <c>UpdatedAt</c>. The level never does: a higher one is kept as the other
/// device's and shown, never applied, and a lower one applies only when a person set it later
/// than this desktop's own level was set, so a device that never raised cannot lower one that
/// did by saving a switch.
/// </summary>
public sealed class AutonomyReplicasTests
{
    private const string Repository = "JSdotNet/Backlog";

    private static readonly DateTimeOffset Nine = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static AutonomyRecord At(AutonomyLevel level, DateTimeOffset levelSetAt, DateTimeOffset updatedAt, string by = "Desk") =>
        AutonomyRecord.Default(Repository) with { Level = level, LevelSetAt = levelSetAt, UpdatedAt = updatedAt, By = by };

    [Fact]
    public void A_higher_level_pulled_in_is_kept_as_the_other_devices_and_never_applied()
    {
        var held = At(AutonomyLevel.Assisted, DateTimeOffset.MinValue, Nine);
        var arriving = At(AutonomyLevel.Dark, Nine.AddMinutes(1), Nine.AddMinutes(1), "Laptop") with
        {
            Limits = new AutonomyLimits(DailyBudget: "2M tokens"),
        };

        var merged = AutonomyReplicas.Merge(held, arriving);

        Assert.NotNull(merged);
        Assert.Equal(AutonomyLevel.Assisted, merged.Level);
        Assert.Equal(DateTimeOffset.MinValue, merged.LevelSetAt);
        Assert.Equal(AutonomyLevel.Dark, merged.OtherDeviceLevel);
        Assert.Equal("2M tokens", merged.Limits.DailyBudget);
        Assert.Equal(arriving.UpdatedAt, merged.UpdatedAt);
    }

    [Fact]
    public void A_device_with_no_record_keeps_the_default_level_under_a_higher_one()
    {
        var merged = AutonomyReplicas.Merge(null, At(AutonomyLevel.Factory, Nine, Nine, "Laptop"));

        Assert.NotNull(merged);
        Assert.Equal(AutonomyRecord.DefaultLevel, merged.Level);
        Assert.Equal(AutonomyLevel.Factory, merged.OtherDeviceLevel);
    }

    [Fact]
    public void A_lower_level_set_later_applies()
    {
        var held = At(AutonomyLevel.Dark, Nine, Nine) with { OtherDeviceLevel = AutonomyLevel.Dark };

        var merged = AutonomyReplicas.Merge(held, At(AutonomyLevel.Factory, Nine.AddMinutes(5), Nine.AddMinutes(5), "Laptop"));

        Assert.NotNull(merged);
        Assert.Equal(AutonomyLevel.Factory, merged.Level);
        Assert.Equal(Nine.AddMinutes(5), merged.LevelSetAt);
        Assert.Null(merged.OtherDeviceLevel);
    }

    /// <summary>Device A raised to Dark; device B never raised and still reads Assisted, then
    /// saved a switch, so its record is the later one. Its settings are taken, its level is not.</summary>
    [Fact]
    public void A_stale_level_in_a_later_record_never_lowers_a_device()
    {
        var held = At(AutonomyLevel.Dark, Nine.AddMinutes(1), Nine.AddMinutes(1));
        var arriving = At(AutonomyLevel.Assisted, DateTimeOffset.MinValue, Nine.AddMinutes(2), "Laptop") with
        {
            Switches = new AutonomySwitches(SpecApproval: false),
            AutoMerge = true,
        };

        var merged = AutonomyReplicas.Merge(held, arriving);

        Assert.NotNull(merged);
        Assert.Equal(AutonomyLevel.Dark, merged.Level);
        Assert.Equal(Nine.AddMinutes(1), merged.LevelSetAt);
        Assert.False(merged.Switches.SpecApproval);
        Assert.True(merged.AutoMerge);
        Assert.Equal(arriving.UpdatedAt, merged.UpdatedAt);
        Assert.Null(merged.OtherDeviceLevel);
    }

    [Fact]
    public void A_lower_set_before_this_devices_raise_does_not_apply()
    {
        var held = At(AutonomyLevel.Dark, Nine.AddMinutes(1), Nine.AddMinutes(1));

        var merged = AutonomyReplicas.Merge(held, At(AutonomyLevel.Manual, Nine, Nine.AddMinutes(3), "Laptop"));

        Assert.Equal(AutonomyLevel.Dark, merged!.Level);
    }

    /// <summary>A lower made on the other device before this one last saved a setting still
    /// lowers it: the level is decided apart from the settings, and the record is stamped past
    /// this desktop's own so the lower travels on.</summary>
    [Fact]
    public void A_later_lower_in_an_older_record_applies_and_keeps_this_devices_settings()
    {
        var held = At(AutonomyLevel.Dark, Nine, Nine.AddMinutes(10)) with { Limits = new AutonomyLimits(DailyBudget: "3M tokens") };

        var merged = AutonomyReplicas.Merge(held, At(AutonomyLevel.Manual, Nine.AddMinutes(5), Nine.AddMinutes(5), "Laptop"));

        Assert.NotNull(merged);
        Assert.Equal(AutonomyLevel.Manual, merged.Level);
        Assert.Equal(Nine.AddMinutes(5), merged.LevelSetAt);
        Assert.Equal("3M tokens", merged.Limits.DailyBudget);
        Assert.True(merged.UpdatedAt > held.UpdatedAt);
    }

    [Fact]
    public void An_echo_or_an_older_record_changes_nothing()
    {
        var held = At(AutonomyLevel.Factory, Nine, Nine.AddMinutes(2));

        Assert.Null(AutonomyReplicas.Merge(held, held));
        Assert.Null(AutonomyReplicas.Merge(held, At(AutonomyLevel.Dark, Nine.AddMinutes(1), Nine.AddMinutes(1), "Laptop")));
    }

    /// <summary>What the sender kept as yet another device's level is never read: only its own
    /// level travels.</summary>
    [Fact]
    public void The_senders_other_device_level_is_never_taken()
    {
        var held = At(AutonomyLevel.Assisted, DateTimeOffset.MinValue, Nine);

        var merged = AutonomyReplicas.Merge(held, At(AutonomyLevel.Assisted, DateTimeOffset.MinValue, Nine.AddMinutes(1), "Laptop") with { OtherDeviceLevel = AutonomyLevel.Dark });

        Assert.Null(merged!.OtherDeviceLevel);
        Assert.Equal(AutonomyLevel.Assisted, merged.Level);
    }
}
