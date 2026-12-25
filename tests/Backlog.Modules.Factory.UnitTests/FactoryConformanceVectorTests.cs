using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The checker held to devbook's factory contract vectors
/// (<c>JSdotNet/devbook:plugins/delivery/resources/factory/conformance/*.json</c>, delivery
/// 1.46.0), copied byte for byte to <c>tests/Fixtures/factory-conformance/</c>. A valid vector trips nothing; an
/// invalid one trips exactly its refusal and nothing else. When devbook ships new vectors, copy
/// them over the fixtures and this suite says whether the checker still agrees.
/// </summary>
public sealed class FactoryConformanceVectorTests
{
    private static readonly string Folder =
        Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures", "factory-conformance");

    public static TheoryData<string> Vectors()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Vectors))]
    public void Every_vector_agrees_with_the_checker(string file)
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, file)))!.AsObject();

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

    [Fact]
    public void Every_refusal_the_contract_lists_has_an_invalid_vector_and_a_valid_one_exists()
    {
        var vectors = Directory.EnumerateFiles(Folder, "*.json")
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
    public void The_built_in_lanes_are_the_valid_default_vector()
    {
        var vector = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, "valid-default-lanes.json")))!;
        var lanes = JsonNode.Parse(FactoryContractResources.BuiltInLanes)!.AsObject();

        // The seed names its schema; the vector carries the configuration alone.
        Assert.NotNull(lanes["$schema"]);
        lanes.Remove("$schema");

        Assert.True(JsonNode.DeepEquals(vector["configuration"], lanes));
    }

    [Theory]
    [InlineData("factory.schema.json", "f0daef305210f881c0f739a2dc9aab3ceddc128f60ca5717df2eb8ad99914a5e")]
    [InlineData("lanes.json", "61dfab581df69f5c30a460ede8cf307bc3efc28734a6d8facae33ec220805642")]
    public void The_embedded_contract_files_are_delivery_1_46_0_with_the_architecture_kind_added(string file, string sha256)
    {
        // The SHA-256 of plugins/delivery/resources/factory.schema.json and factory/lanes.json
        // as delivery 1.46.0 ships them; a new release is a new copy and a new hash here.
        const string added = "\"arc42\", \"architecture\"";
        var text = file == "lanes.json" ? FactoryContractResources.DefaultLanes : FactoryContractResources.Schema;

        Assert.Equal(2, text.Split(added).Length);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace(added, "\"arc42\"", StringComparison.Ordinal)))));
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
