using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests.Autonomy;

/// <summary>
/// The autonomy policy a repository commits in <c>.devbook/factory.json</c> (devbook ADR 0099 as
/// amended): limits, switches, the stand-in reviewer and auto-merge, each defaulted when the file
/// leaves it out, the spot check written as <c>"NN%"</c>, and no level or protected paths.
/// </summary>
public sealed class AutonomyPolicyTests
{
    private static JsonObject File(string autonomy) =>
        JsonNode.Parse($$"""{ "start": [], "lanes": {}, "autonomy": {{autonomy}} }""")!.AsObject();

    [Fact]
    public void A_file_without_autonomy_reads_the_defaults()
    {
        Assert.Equal(AutonomyPolicy.Default, AutonomyPolicy.From(JsonNode.Parse("""{ "start": [], "lanes": {} }""")!.AsObject()));
        Assert.Equal(AutonomyPolicy.Default, AutonomyPolicy.From(null));
        Assert.Equal(new AutonomyLimits(), AutonomyPolicy.Default.Limits);
        Assert.Equal(new AutonomySwitches(), AutonomyPolicy.Default.Switches);
        Assert.Equal(new AutonomyReviewer(), AutonomyPolicy.Default.Reviewer);
        Assert.False(AutonomyPolicy.Default.AutoMerge);
    }

    [Fact]
    public void Every_field_the_file_commits_is_read()
    {
        var policy = AutonomyPolicy.From(File("""
            {
              "limits": { "dailyBudget": "2M tokens", "itemCap": "300k", "agentsAtOnce": 2, "openPullRequests": 3, "mergesPerDay": 0, "pauseAfterFailures": 4 },
              "switches": { "protectedAreas": false, "devbookChanges": false, "specApproval": false, "spotCheck": "25%" },
              "reviewer": { "provider": "other-than-builder", "ifUnavailable": "wait" },
              "autoMerge": true
            }
            """));

        Assert.Equal(new AutonomyLimits("2M tokens", "300k", 2, 3, 0, 4), policy.Limits);
        Assert.Equal(new AutonomySwitches(false, false, false, 25), policy.Switches);
        Assert.Equal(new AutonomyReviewer(), policy.Reviewer);
        Assert.True(policy.AutoMerge);
    }

    [Fact]
    public void A_field_left_out_keeps_its_default()
    {
        var policy = AutonomyPolicy.From(File("""{ "limits": { "agentsAtOnce": 2 }, "switches": { "spotCheck": "0%" } }"""));

        Assert.Equal(new AutonomyLimits(AgentsAtOnce: 2), policy.Limits);
        Assert.Equal(new AutonomySwitches(SpotCheckShare: 0), policy.Switches);
        Assert.False(policy.AutoMerge);
    }

    [Theory]
    [InlineData("\"10\"")]
    [InlineData("\"101%\"")]
    [InlineData("10")]
    [InlineData("\"ten%\"")]
    public void A_spot_check_the_contract_would_refuse_reads_the_default(string spotCheck)
    {
        var policy = AutonomyPolicy.From(File($$"""{ "switches": { "spotCheck": {{spotCheck}} } }"""));

        Assert.Equal(AutonomySwitches.DefaultSpotCheckShare, policy.Switches.SpotCheckShare);
    }

    [Fact]
    public void The_json_is_the_contracts_autonomy_shape_and_round_trips()
    {
        var policy = new AutonomyPolicy(
            new AutonomyLimits("2M tokens", null, 2, 3, 1, 4),
            new AutonomySwitches(true, false, true, 10),
            new AutonomyReviewer(),
            AutoMerge: true);

        var json = policy.ToJson();

        Assert.Equal("10%", json["switches"]!["spotCheck"]!.GetValue<string>());
        Assert.False(json["limits"]!.AsObject().ContainsKey("itemCap"));
        Assert.False(json.ContainsKey("level"));
        Assert.False(json.ContainsKey("protectedPaths"));
        Assert.Equal(policy, AutonomyPolicy.From(new JsonObject { ["autonomy"] = json.DeepClone() }));

        var file = JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();
        file["autonomy"] = json.DeepClone();
        Assert.Empty(FactoryChecker.Check(file.ToJsonString()));
    }

    [Fact]
    public void The_record_takes_the_policy_and_keeps_its_level_and_protected_paths()
    {
        var record = AutonomyRecord.Default("JSdotNet/Backlog") with { Level = AutonomyLevel.Factory, ProtectedPaths = ["infra/**"] };
        var policy = new AutonomyPolicy(new AutonomyLimits(DailyBudget: "1M"), new AutonomySwitches(SpotCheckShare: 50), new AutonomyReviewer(), true);

        var applied = policy.ApplyTo(record);

        Assert.Equal(AutonomyLevel.Factory, applied.Level);
        Assert.Equal(["infra/**"], applied.ProtectedPaths);
        Assert.Equal(policy, AutonomyPolicy.Of(applied));
    }
}
