using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Services;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The checker and a save over configurations with either set of block names, and with both.
/// </summary>
/// <remarks>Term: .devbook/domain/factory/domain.md#block</remarks>
public sealed class FactoryBlockNamesTests
{
    private const string Repository = "JSdotNet/Backlog";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeConfigurationFiles _files = new();
    private readonly FakeProposals _proposals = new();
    private readonly FactoryConfigurations _configurations;

    public FactoryBlockNamesTests()
    {
        _configurations = new FactoryConfigurations(
            new InMemoryFactoryLocalStore(), _files, new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero)), _proposals);
    }

    /// <summary>The default lanes with <paramref name="phase"/> as the first step of
    /// <paramref name="lane"/>, under the step id <c>plan</c>.</summary>
    private static string Mixed(string lane, string phase = "phase-plan")
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        AddPlan(configuration, lane, phase);
        return configuration.ToJsonString();
    }

    private static void AddPlan(JsonNode configuration, string lane, string phase)
    {
        var node = configuration["lanes"]![lane]!;
        node["steps"]!["plan"] = new JsonObject
        {
            ["phase"] = phase,
            ["next"] = new JsonObject { ["planned"] = node["first"]!.DeepClone(), ["revise-scope"] = "scope" },
        };
        node["first"] = "plan";
    }

    [Theory]
    [MemberData(nameof(FactoryContracts.OneSetOfNames), MemberType = typeof(FactoryContracts))]
    public void A_file_with_one_set_of_names_trips_no_refusal(string configuration)
    {
        Assert.Empty(FactoryChecker.Check(configuration));
    }

    [Theory]
    [InlineData("feature", "phase-plan")]
    [InlineData("bug", "phase-plan")]
    [InlineData("bug", "phase-plan:api")]
    public void The_earlier_name_beside_a_new_one_is_refused_at_its_step_alone(string lane, string phase)
    {
        Assert.Equal(
            [new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, $"lanes.{lane}.steps.plan")],
            FactoryChecker.Check(Mixed(lane, phase)));
    }

    /// <summary>The earlier lanes with one new name in the other lane, so the two sets never meet in one lane.</summary>
    [Theory]
    [InlineData("phase-structure", "structured")]
    [InlineData("phase-reproduce", "reproduced")]
    [InlineData("phase-reproduce:api", "reproduced")]
    public void Either_new_name_in_another_lane_refuses_the_earlier_one(string phase, string passes)
    {
        var configuration = JsonNode.Parse(FactoryContracts.EarlierLanes)!;
        var bug = configuration["lanes"]!["bug"]!;
        bug["steps"]!["start"] = new JsonObject
        {
            ["phase"] = phase,
            ["next"] = new JsonObject { [passes] = "implement", ["revise-scope"] = "scope" },
        };
        bug["first"] = "start";

        Assert.Equal(
            [new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, "lanes.feature.steps.plan")],
            FactoryChecker.Check(configuration));
    }

    [Fact]
    public void Every_step_with_the_earlier_name_is_refused()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        AddPlan(configuration, "feature", "phase-plan");
        AddPlan(configuration, "bug", "phase-plan");

        Assert.Equal(
            [
                new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, "lanes.feature.steps.plan"),
                new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, "lanes.bug.steps.plan"),
            ],
            FactoryChecker.Check(configuration));
    }

    [Theory]
    [MemberData(nameof(FactoryContracts.OneSetOfNames), MemberType = typeof(FactoryContracts))]
    public async Task An_edit_of_either_file_is_proposed_as_written(string lanes)
    {
        _files.Commit(Repository, lanes);
        var configuration = JsonNode.Parse(lanes)!;
        configuration["lanes"]!["bug"]!["steps"]!["review"]!["budget"] = 5;
        var edited = configuration.ToJsonString();

        var result = await _configurations.SaveAsync(Repository, edited, "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Proposed, result.Outcome);
        Assert.Equal(edited, Assert.Single(_proposals.Opened).Configuration);
    }

    [Fact]
    public async Task An_edit_that_mixes_the_names_stays_a_draft()
    {
        _files.Commit(Repository, FactoryContractResources.DefaultLanes);

        var result = await _configurations.SaveAsync(Repository, Mixed("feature"), "Pat", Cancellation);

        Assert.Equal(FactorySaveOutcome.Draft, result.Outcome);
        Assert.Equal(Mixed("feature"), result.Read.Draft!.Configuration);
        Assert.Empty(_proposals.Opened);
    }
}
