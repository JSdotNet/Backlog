using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// A gate's <c>appliesWhen</c> read against the run's facts: the target branch — the default
/// branch or a list of patterns — and the paths the change touched. A fact the run cannot read
/// never passes a gate over.
/// </summary>
public sealed class GateConditionsTests
{
    [Theory]
    [InlineData("src/payments/**", "src/payments/Charge.cs", true)]
    [InlineData("src/payments/**", "src/payments/deep/Charge.cs", true)]
    [InlineData("src/payments/**", "src/other/Charge.cs", false)]
    [InlineData("**/*.bicep", "main.bicep", true)]
    [InlineData("**/*.bicep", "infra/deep/main.bicep", true)]
    [InlineData("release/*", "release/2026.12", true)]
    [InlineData("release/*", "release/2026/12", false)]
    [InlineData("LICENSE.*", "LICENSE.md", true)]
    [InlineData("v?", "v1", true)]
    [InlineData(".github/workflows/**", @".github\workflows\ci.yml", true)]
    public void Globs_match_as_the_contract_reads_them(string glob, string value, bool matches)
    {
        Assert.Equal(matches, GateConditions.Matches(glob, value));
    }

    [Fact]
    public void A_gate_without_a_condition_always_applies()
    {
        Assert.True(GateConditions.Evaluate(null, "plan/x", "main", []).Applies);
    }

    [Fact]
    public void Default_branch_matches_only_the_repositorys_default()
    {
        var when = new JsonObject { ["target"] = "default-branch" };

        Assert.True(GateConditions.Evaluate(when, "main", "main", null).Applies);

        var (applies, condition, reason) = GateConditions.Evaluate(when, "plan/x", "main", null);
        Assert.False(applies);
        Assert.Equal("target: default-branch", condition);
        Assert.Equal("The run targets 'plan/x', not the default branch 'main'.", reason);
    }

    [Fact]
    public void An_unknown_target_or_default_branch_holds_the_gate()
    {
        var when = new JsonObject { ["target"] = "default-branch" };

        Assert.True(GateConditions.Evaluate(when, null, "main", null).Applies);
        Assert.True(GateConditions.Evaluate(when, "plan/x", null, null).Applies);
    }

    [Fact]
    public void A_target_list_matches_any_of_its_patterns()
    {
        var when = new JsonObject { ["target"] = "main, release/*" };

        Assert.True(GateConditions.Evaluate(when, "release/1", "main", null).Applies);
        Assert.False(GateConditions.Evaluate(when, "plan/x", "main", null).Applies);
    }

    [Fact]
    public void Paths_apply_when_the_change_touches_one_and_unknown_paths_hold_the_gate()
    {
        var when = new JsonObject { ["paths"] = new JsonArray("src/payments/**") };

        Assert.True(GateConditions.Evaluate(when, "main", "main", ["src/payments/A.cs"]).Applies);
        Assert.True(GateConditions.Evaluate(when, "main", "main", null).Applies);

        var (applies, condition, reason) = GateConditions.Evaluate(when, "main", "main", ["README.md"]);
        Assert.False(applies);
        Assert.Equal("paths: src/payments/**", condition);
        Assert.Equal("The change touches none of these paths.", reason);
    }
}
