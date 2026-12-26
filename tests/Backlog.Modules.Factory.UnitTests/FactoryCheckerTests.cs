using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The checker beyond the vectors: the default lanes devbook seeds pass every rule, the schema
/// refuses a stray value anywhere and not only in a lane — the cases devbook's own reference
/// checker runs — and text that is not JSON is refused <c>shape</c>.
/// </summary>
public sealed class FactoryCheckerTests
{
    private static JsonObject DefaultLanes() => JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();

    [Fact]
    public void The_default_lanes_pass_and_hold_feature_bug_and_spec_in_order()
    {
        var lanes = DefaultLanes();

        Assert.Empty(FactoryChecker.Check(lanes));
        Assert.Equal(["feature", "bug", "spec"], lanes["lanes"]!.AsObject().Select(pair => pair.Key));
    }

    /// <summary>The architecture folder's two names are one kind: a lane may claim it by
    /// either or both, and two lanes claiming one name each claim the same kind twice.</summary>
    [Theory]
    [InlineData("arc42", null, true)]
    [InlineData("architecture", null, true)]
    [InlineData("arc42,architecture", null, true)]
    [InlineData("arc42", "architecture", false)]
    public void Arc42_and_architecture_are_one_lane_kind(string claimed, string? claimedElsewhere, bool valid)
    {
        var configuration = DefaultLanes();
        var lanes = configuration["lanes"]!.AsObject();
        lanes["spec"]!["kinds"] = Kinds([.. claimed.Split(','), "domain", "tech", "design", "ai"]);
        if (claimedElsewhere is not null)
        {
            lanes["second"] = lanes["spec"]!.DeepClone();
            lanes["second"]!["kinds"] = Kinds(claimedElsewhere);
        }

        Assert.Equal(valid ? [] : [FactoryRefusalCodes.KindClaimedTwice], FactoryChecker.Check(configuration).Select(refusal => refusal.Code));

        static JsonArray Kinds(params string[] kinds) => [.. kinds.Select(kind => JsonValue.Create(kind))];
    }

    public static TheoryData<string> ShapeMutations() => new()
    {
        """{"autonomy":{"level":"bogus"}}""",
        """{"ship":{"checks":{"skill":"delivery:fix-pr-checks"}}}""",
        """{"start":["update-base",2]}""",
        """{"extra":true}""",
        """{"lanes":{"bug":{"steps":{"implement":{"effort":"huge"}}}}}""",
        """{"lanes":{"bug":{"steps":{"review":{"next":{"clean":"Build Test"}}}}}}""",
        """{"lanes":{"bug":{"steps":{"dependencies":{"gate":{"kind":"dependencies","timeout":"3 days"},"next":"implement"}}}}}""",
        // An Arabic-Indic digit: JavaScript's \d is ASCII alone, and so is the checker's.
        """{"lanes":{"bug":{"steps":{"dependencies":{"gate":{"kind":"dependencies","timeout":"P\u0663D"},"next":"implement"}}}}}""",
        """{"lanes":{"bug":{"steps":{"hold":{"gate":{"kind":"approval","purpose":"vibes"},"next":"implement"}}}}}""",
        """{"lanes":{"bug":{"steps":{"both":{"phase":"phase-verify","check":"ready","next":"summary"}}}}}""",
    };

    [Theory]
    [MemberData(nameof(ShapeMutations))]
    public void A_bad_value_anywhere_is_refused_shape_alone(string patch)
    {
        var configuration = DefaultLanes();
        Merge(configuration, JsonNode.Parse(patch)!.AsObject());

        Assert.Equal([new FactoryRefusal(FactoryRefusalCodes.Shape, string.Empty)], FactoryChecker.Check(configuration));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("[]")]
    public void Text_that_is_not_a_configuration_is_refused_shape(string text)
    {
        Assert.Equal([FactoryRefusalCodes.Shape], FactoryChecker.Check(text).Select(r => r.Code));
    }

    [Fact]
    public void A_number_past_a_double_is_refused_shape_and_never_thrown()
    {
        var text = FactoryContractResources.DefaultLanes.Replace("\"budget\": 2", "\"budget\": 1e400", StringComparison.Ordinal);

        Assert.NotEqual(FactoryContractResources.DefaultLanes, text);
        Assert.Equal([FactoryRefusalCodes.Shape], FactoryChecker.Check(text).Select(r => r.Code));
    }

    [Theory]
    [InlineData("^[a-z][a-z0-9-]{0,39}$", "feature", true)]
    [InlineData("^[a-z][a-z0-9-]{0,39}$", "feature\n", false)]
    [InlineData(@"^P(?!$)(\d+D)?$", "P", false)]
    [InlineData(@"^P(?!$)(\d+D)?$", "P3D", true)]
    [InlineData(@"^P(?!$)(\d+D)?$", "P\u0663D", false)]
    [InlineData("^(100|[1-9]?[0-9])%$", "50%", true)]
    [InlineData(@"^[\d$]+$", "1$", true)]
    public void A_schema_pattern_matches_as_javascript_reads_it(string pattern, string value, bool matches)
    {
        Assert.Equal(matches, System.Text.RegularExpressions.Regex.IsMatch(value, FactoryShape.AsEcmaScript(pattern)));
    }

    [Fact]
    public void A_refusal_says_where_it_applies()
    {
        var configuration = DefaultLanes();
        configuration["lanes"]!["bug"]!["steps"]!["implement"]!["next"] = "nowhere";

        var refusal = Assert.Single(FactoryChecker.Check(configuration));

        Assert.Equal(new FactoryRefusal(FactoryRefusalCodes.UnknownStep, "lanes.bug.steps.implement"), refusal);
    }

    [Fact]
    public void Every_refusal_found_is_reported_not_only_the_first()
    {
        var configuration = DefaultLanes();
        configuration["start"] = new JsonArray("scope", "update-base");
        configuration["lanes"]!["bug"]!["steps"]!["implement"]!["next"] = "nowhere";

        Assert.Equal(
            [FactoryRefusalCodes.SharedStart, FactoryRefusalCodes.UnknownStep],
            FactoryChecker.Check(configuration).Select(r => r.Code).Order(StringComparer.Ordinal));
    }

    /// <summary>Checked here until devbook's next release brings its own vectors with the contract copy.</summary>
    [Theory]
    [InlineData("""{ "target": "default-branch", "unlessSmall": { "files": 10, "lines": 100, "paths": ["docs/**"] } }""", null)]
    [InlineData("""{ "unlessSmall": { "files": 3, "lines": 40, "paths": ["docs/**"] } }""", "personal-validation-condition")]
    [InlineData("""{ "target": "default-branch", "paths": ["docs/**"] }""", "personal-validation-condition")]
    [InlineData("""{ "target": "default-branch", "unlessSmall": { "files": 3, "lines": 101, "paths": ["docs/**"] } }""", "shape")]
    [InlineData("""{ "target": "default-branch", "unlessSmall": { "files": 3, "lines": 40, "paths": ["**/*"] } }""", "shape")]
    [InlineData("""{ "target": "default-branch", "unlessSmall": true }""", "shape")]
    public void Personal_validation_may_be_passed_by_a_small_change_within_the_contracts_limits(string condition, string? refusal)
    {
        var configuration = DefaultLanes();
        configuration["lanes"]!["feature"]!["steps"]!["personal-validation"]!["appliesWhen"] = JsonNode.Parse(condition);

        var refused = FactoryChecker.Check(configuration.ToJsonString()).Select(found => found.Code).Distinct();

        Assert.Equal(refusal is null ? [] : [refusal], refused);
    }

    /// <summary>Deep-merges <paramref name="patch"/> into <paramref name="target"/>: an object
    /// merges, anything else replaces.</summary>
    private static void Merge(JsonObject target, JsonObject patch)
    {
        foreach (var (key, value) in patch.ToList())
        {
            if (value is JsonObject inner && target[key] is JsonObject existing)
            {
                Merge(existing, inner);
            }
            else
            {
                target[key] = value?.DeepClone();
            }
        }
    }
}
