using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>The gate itself, over the sample: every rule it declares has a [ProofFact] here.</summary>
public sealed class SampleRulesAreProved() : RuleCoverageGate(typeof(Counter).Assembly);

/// <summary>The coverage gate fails a rule that no [ProofFact] names.</summary>
public class RuleCoverageGateTests
{
    [Fact]
    public void Should_NameTheUnprovedRules_When_ARuleHasNoProof()
    {
        RuleDescriptor[] rules =
        [
            new("sample.counter.b-rule", typeof(CounterRules), "B"),
            new("sample.counter.a-rule", typeof(CounterRules), "A"),
            new("sample.counter.proved", typeof(CounterRules), "Proved"),
        ];

        var unproved = RuleCoverageGate.Unproved(rules, new HashSet<string> { "sample.counter.proved" });

        Assert.Equal(["sample.counter.a-rule", "sample.counter.b-rule"], unproved.Select(rule => rule.Id));
    }

    [Fact]
    public void Should_FindEveryProvedRuleId_When_TheTestAssemblyIsRead()
    {
        var proved = RuleCoverageGate.ProvedRuleIds(typeof(Counter).Assembly);

        Assert.Contains("sample.counter.note-is-set", proved);
        Assert.Contains("sample.counter.first-increment-stamps-start", proved);
    }

    [Fact]
    public void Should_IgnoreAProof_When_XunitWouldNeverRunIt()
    {
        // Only the internal fixture names this id, and xUnit never discovers an internal class.
        var proved = RuleCoverageGate.ProvedRuleIds(typeof(Counter).Assembly);

        Assert.DoesNotContain("sample.counter.not-declared", proved);
    }

    [Fact]
    public void Should_Fail_When_TheDomainAssemblyHasNoCatalog()
    {
        var gate = new GateOver(typeof(Rule).Assembly);

        var failure = Assert.Throws<RuleCoverageException>(gate.Should_ProveEveryRule_When_TheDomainAssemblyDeclaresRules);

        Assert.Contains("has no RuleCatalog", failure.Message, StringComparison.Ordinal);
    }

    // Internal, so xUnit does not run it as a gate of its own.
    private sealed class GateOver(System.Reflection.Assembly domain) : RuleCoverageGate(domain);
}
