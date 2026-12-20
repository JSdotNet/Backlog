using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The committed ceiling (local ADR 0094 §24): <c>policy["autonomy.ceiling"]</c> in
/// <c>.devbook/config.json</c>, absent reading <c>assisted</c>, and the lower of a level and its
/// ceiling being what a run applies.
/// </summary>
public sealed class AutonomyLevelsTests
{
    [Theory]
    [InlineData("""{ "policy": { "autonomy.ceiling": "manual" } }""", AutonomyLevel.Manual)]
    [InlineData("""{ "policy": { "autonomy.ceiling": "assisted" } }""", AutonomyLevel.Assisted)]
    [InlineData("""{ "policy": { "autonomy.ceiling": "factory", "pr.required": true } }""", AutonomyLevel.Factory)]
    [InlineData("""{ "components": {}, "policy": { "autonomy.ceiling": "dark" } }""", AutonomyLevel.Dark)]
    public void The_committed_ceiling_is_read_from_policy(string config, AutonomyLevel expected)
    {
        Assert.Equal(expected, AutonomyLevels.ReadCeiling(config));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("""{ }""")]
    [InlineData("""{ "policy": { } }""")]
    [InlineData("""{ "policy": { "autonomy.ceiling": "Dark" } }""")]
    [InlineData("""{ "policy": { "autonomy.ceiling": "unlimited" } }""")]
    [InlineData("""{ "policy": { "autonomy.ceiling": 3 } }""")]
    [InlineData("""{ "policy": "dark" }""")]
    [InlineData("""{ "autonomy.ceiling": "dark" }""")]
    [InlineData("""[ "dark" ]""")]
    [InlineData("""{ "policy": { "autonomy.ceiling": "dark" """)]
    public void Anything_else_reads_assisted(string? config)
    {
        Assert.Equal(AutonomyLevel.Assisted, AutonomyLevels.ReadCeiling(config));
    }

    [Theory]
    [InlineData(AutonomyLevel.Dark, AutonomyLevel.Factory, AutonomyLevel.Factory)]
    [InlineData(AutonomyLevel.Manual, AutonomyLevel.Dark, AutonomyLevel.Manual)]
    [InlineData(AutonomyLevel.Factory, AutonomyLevel.Assisted, AutonomyLevel.Assisted)]
    [InlineData(AutonomyLevel.Assisted, AutonomyLevel.Assisted, AutonomyLevel.Assisted)]
    public void A_run_applies_the_lower_of_level_and_ceiling(AutonomyLevel level, AutonomyLevel ceiling, AutonomyLevel expected)
    {
        Assert.Equal(expected, AutonomyLevels.Effective(level, ceiling));
    }

    /// <summary>The merge queue merges at Dark, and at Factory once the person switches
    /// auto-merge on (local ADR 0094 §27); below Factory never, whatever the switch says.</summary>
    [Theory]
    [InlineData(AutonomyLevel.Dark, false, true)]
    [InlineData(AutonomyLevel.Dark, true, true)]
    [InlineData(AutonomyLevel.Factory, true, true)]
    [InlineData(AutonomyLevel.Factory, false, false)]
    [InlineData(AutonomyLevel.Assisted, true, false)]
    [InlineData(AutonomyLevel.Manual, true, false)]
    public void The_queue_merges_at_dark_and_at_factory_with_auto_merge_on(AutonomyLevel level, bool autoMerge, bool merges)
    {
        Assert.Equal(merges, AutonomyLevels.QueueMerges(level, autoMerge));
    }

    [Theory]
    [InlineData(AutonomyLevel.Manual, "manual")]
    [InlineData(AutonomyLevel.Assisted, "assisted")]
    [InlineData(AutonomyLevel.Factory, "factory")]
    [InlineData(AutonomyLevel.Dark, "dark")]
    public void Each_level_round_trips_through_its_contract_name(AutonomyLevel level, string name)
    {
        Assert.Equal(name, AutonomyLevels.Name(level));
        Assert.Equal(level, AutonomyLevels.Parse(name));
    }
}
