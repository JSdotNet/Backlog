using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// Backlog's copies of devbook's factory contract held to one named delivery release:
/// <c>Contract/release.json</c> pins the release and each file's SHA-256, and the release is the
/// one <c>.devbook/config.json</c> stamps. A delivery update therefore fails here until
/// <c>node tools/factory/contract-copy.mjs</c> brings the copies level.
/// </summary>
public sealed class FactoryContractPinTests
{
    private const string Contract = "src/Modules/Factory/Backlog.Modules.Factory/Contract";
    private const string Refresh = "Run `node tools/factory/contract-copy.mjs`, then make the checker and the walker agree.";

    private static readonly string Root = RepositoryRoot.Root.FullName;
    private static readonly JsonObject Pin = Read($"{Contract}/release.json");

    [Fact]
    public void The_pinned_release_is_the_delivery_version_this_repository_adopted()
    {
        var adopted = Read(".devbook/config.json")["components"]!["delivery"]!["pluginVersion"]!.GetValue<string>();
        var pinned = Pin["release"]!.GetValue<string>();

        Assert.True(adopted == pinned, $"The factory contract is copied from delivery {pinned}; .devbook/config.json adopted {adopted}. {Refresh}");
    }

    [Fact]
    public void Every_copy_is_the_pinned_releases_file_byte_for_byte()
    {
        var pinned = Pin["files"]!.AsObject().ToDictionary(file => file.Key, file => file.Value!.GetValue<string>(), StringComparer.Ordinal);
        string[] copies =
        [
            $"{Contract}/factory.schema.json",
            $"{Contract}/lanes.json",
            .. Vectors("tests/Fixtures/factory-conformance"),
            .. Vectors("tests/Fixtures/factory-walks"),
        ];

        Assert.Equal(pinned.Keys.Order(StringComparer.Ordinal), copies.Order(StringComparer.Ordinal));
        foreach (var copy in copies)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, copy))));
            Assert.True(pinned[copy] == hash, $"{copy} is not the file delivery {Pin["release"]} ships. {Refresh}");
        }
    }

    [Fact]
    public void The_embedded_schema_and_lanes_are_the_copies()
    {
        Assert.Equal(File.ReadAllText(Path.Combine(Root, Contract, "factory.schema.json")), FactoryContractResources.ShippedSchema);
        Assert.Equal(File.ReadAllText(Path.Combine(Root, Contract, "lanes.json")), FactoryContractResources.DefaultLanes);
    }

    [Fact]
    public void Every_file_of_the_next_contract_is_its_source_commits_byte_for_byte()
    {
        const string folder = "tests/Fixtures/factory-contract-next";
        var source = Read($"{folder}/source.json")["files"]!.AsObject().ToDictionary(file => file.Key, file => file.Value!.GetValue<string>(), StringComparer.Ordinal);
        string[] copies = ["lanes.json", .. Next("conformance"), .. Next("walks")];

        Assert.Equal(source.Keys.Order(StringComparer.Ordinal), copies.Order(StringComparer.Ordinal));
        Assert.All(copies, copy => Assert.Equal(source[copy], Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, folder, copy))))));

        static IEnumerable<string> Next(string vectors) => Vectors($"{folder}/{vectors}").Select(file => file[(folder.Length + 1)..]);
    }

    /// <remarks>Term: .devbook/domain/factory/domain.md#built-in-order</remarks>
    [Fact]
    public void The_built_in_order_keeps_the_earlier_block_names()
    {
        const string why = "Backlog proposes the built-in order to a repository without .devbook/factory.json and does not know that repository's "
            + "delivery version: an engine without the new blocks refuses them. Keep the earlier names in Contract/lanes.json, or decide first that every such engine has the new ones.";
        var phases = JsonNode.Parse(FactoryContractResources.DefaultLanes)!["lanes"]!.AsObject()
            .SelectMany(lane => lane.Value!["steps"]!.AsObject())
            .Select(step => step.Value!["phase"]?.GetValue<string>())
            .ToList();

        Assert.True(phases.Contains("phase-plan"), $"The built-in order no longer names phase-plan. {why}");
        Assert.False(phases.Contains("phase-structure") || phases.Contains("phase-reproduce"), $"The built-in order names a new block. {why}");
    }

    [Fact]
    public void The_accepted_schema_is_the_shipped_one_with_both_names_of_the_architecture_kind()
    {
        const string both = "\"arc42\", \"architecture\"";
        var accepted = FactoryContractResources.Schema;

        Assert.Equal(2, accepted.Split(both).Length);
        Assert.Contains(
            FactoryContractResources.ShippedSchema,
            new[] { accepted, accepted.Replace(both, "\"arc42\"", StringComparison.Ordinal), accepted.Replace(both, "\"architecture\"", StringComparison.Ordinal) });
    }

    private static IEnumerable<string> Vectors(string folder) =>
        Directory.EnumerateFiles(Path.Combine(Root, folder), "*.json").Select(file => $"{folder}/{Path.GetFileName(file)}");

    private static JsonObject Read(string file) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Root, file)))!.AsObject();
}
