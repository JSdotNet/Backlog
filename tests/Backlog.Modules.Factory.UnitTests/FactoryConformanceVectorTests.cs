using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The checker held to devbook's factory contract vectors
/// (<c>JSdotNet/devbook:plugins/delivery/resources/factory/conformance/*.json</c>), copied to
/// <c>tests/Fixtures/factory-conformance/</c> at the release <see cref="FactoryContractPinTests"/>
/// pins, and those of the earlier one in <see cref="FactoryContracts"/>. A valid vector trips nothing; an invalid one trips exactly its refusal and nothing else.
/// </summary>
public sealed class FactoryConformanceVectorTests
{
    public static TheoryData<bool, string> Vectors() => FactoryContracts.Vectors(FactoryContracts.Conformance);

    [Theory]
    [MemberData(nameof(Vectors))]
    public void Every_vector_agrees_with_the_checker(bool earlier, string file)
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(FactoryContracts.Conformance(earlier), file)))!.AsObject();

        Assert.False(string.IsNullOrWhiteSpace(vector["description"]?.GetValue<string>()));

        var codes = FactoryChecker.Check(vector["configuration"]).Select(r => r.Code).Distinct().ToList();

        if (vector["valid"]!.GetValue<bool>())
        {
            Assert.Empty(codes);
        }
        else
        {
            Assert.Equal([vector["refusal"]!.GetValue<string>()], codes);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_refusal_the_contract_lists_has_an_invalid_vector_and_a_valid_one_exists(bool earlier)
    {
        var vectors = Directory.EnumerateFiles(FactoryContracts.Conformance(earlier), "*.json")
            .Select(path => JsonNode.Parse(File.ReadAllText(path))!.AsObject())
            .ToList();

        var named = vectors
            .Where(v => !v["valid"]!.GetValue<bool>())
            .Select(v => v["refusal"]!.GetValue<string>())
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(FactoryRefusalCodes.All.Order(StringComparer.Ordinal), named);
        Assert.Contains(vectors, v => v["valid"]!.GetValue<bool>());
    }

    [Fact]
    public void The_embedded_default_lanes_are_the_valid_default_vector()
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(FactoryContracts.Conformance(earlier: false), "valid-default-lanes.json")))!;
        var lanes = JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();

        // The seed names its schema; the vector carries the configuration alone.
        Assert.NotNull(lanes["$schema"]);
        lanes.Remove("$schema");

        Assert.True(JsonNode.DeepEquals(vector["configuration"], lanes));
    }

    [Fact]
    public void The_retired_with_review_is_refused_and_with_previous_is_accepted()
    {
        var lanes = JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();
        Assert.Empty(FactoryChecker.Check(lanes));

        var retired = (JsonObject)lanes.DeepClone();
        retired["lanes"]!["feature"]!["steps"]!["implement"]!["withReview"] = "in-turns";
        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.UnknownField, "lanes.feature.steps.implement")], FactoryChecker.Check(retired));
        Assert.DoesNotContain("gate-inside-together", FactoryRefusalCodes.All);
    }
}
