using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The retired <c>withReview</c> rewritten into <c>withPrevious</c> (devbook's factory contract,
/// <b>Retired: <c>withReview</c></b>): what Backlog does to a stored configuration before it
/// exports it into a pull request.
/// </summary>
public sealed class FactoryWithReviewTests
{
    private static JsonObject Lanes() => JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();

    private static JsonObject Step(JsonObject configuration, string lane, string step) =>
        configuration["lanes"]![lane]!["steps"]![step]!.AsObject();

    [Fact]
    public void Together_becomes_sliced_on_the_step_Implement_builds_into_and_passes_the_checker()
    {
        var stored = Lanes();
        Step(stored, "feature", "implement")["withReview"] = "together";
        Step(stored, "bug", "implement")["withReview"] = "together";

        var rewritten = FactoryWithReview.Rewrite(stored);

        Assert.False(Step(rewritten, "feature", "implement").ContainsKey("withReview"));
        Assert.Equal("sliced", Step(rewritten, "feature", "review")["withPrevious"]!.GetValue<string>());
        Assert.Equal("sliced", Step(rewritten, "bug", "review")["withPrevious"]!.GetValue<string>());
        Assert.Empty(FactoryChecker.Check(rewritten));
    }

    [Fact]
    public void In_turns_is_dropped_being_the_default()
    {
        var stored = Lanes();
        Step(stored, "feature", "implement")["withReview"] = "in-turns";

        var rewritten = FactoryWithReview.Rewrite(stored);

        Assert.True(JsonNode.DeepEquals(Lanes(), rewritten));
        Assert.Empty(FactoryChecker.Check(rewritten));
    }

    [Fact]
    public void The_stored_configuration_is_left_as_it_is()
    {
        var stored = Lanes();
        Step(stored, "feature", "implement")["withReview"] = "together";
        var before = stored.DeepClone();

        _ = FactoryWithReview.Rewrite(stored);

        Assert.True(JsonNode.DeepEquals(before, stored));
        Assert.NotEmpty(FactoryChecker.Check(stored));
    }
}
