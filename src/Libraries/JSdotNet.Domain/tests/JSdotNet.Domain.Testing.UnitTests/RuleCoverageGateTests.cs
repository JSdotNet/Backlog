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

    [Fact]
    public void Should_AskTheScopeAboutEveryRule_When_AGateNarrowsIt()
    {
        var gate = new ScopedGate(typeof(Counter).Assembly);

        gate.Should_ProveEveryRule_When_TheDomainAssemblyDeclaresRules();

        Assert.Equal(
            RuleCatalogs.Read(typeof(Counter).Assembly)!.Select(rule => rule.Id).Order(StringComparer.Ordinal),
            gate.Asked.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Should_CountAnAdapterProof_When_ItNamesTheRule()
    {
        // CounterProofs proves step-is-positive only at the form, through its adapter.
        var proved = RuleCoverageGate.ProvedRuleIds(typeof(Counter).Assembly);

        Assert.Contains("sample.counter.step-is-positive", proved);
    }

    [Fact]
    public void Should_FindTheProvedAdapters_When_TheTestAssemblyIsRead()
    {
        var proved = RuleCoverageGate.ProvedAdapters(typeof(Counter).Assembly);

        // The bypassing adapter is named only by the internal fixture, which xUnit never runs.
        Assert.Equal([typeof(StepIsPositiveOnForm)], proved);
    }

    [Fact]
    public void Should_NameTheUnprovedAdapter_When_AnAdapterHasNoProof()
    {
        var gate = new GateOver(typeof(Counter).Assembly, typeof(Counter).Assembly);

        var failure = Assert.Throws<RuleCoverageException>(gate.Should_ProveEveryRuleAdapter_When_TheGateNamesAdapterAssemblies);

        Assert.EndsWith($"proves: {typeof(BypassingStepIsPositiveOnForm).FullName}", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Should_AskNothingOfAdapters_When_TheGateNamesNoAdapterAssembly() =>
        new GateOver(typeof(Counter).Assembly).Should_ProveEveryRuleAdapter_When_TheGateNamesAdapterAssemblies();

    // Internal, so xUnit does not run it as a gate of its own.
    private sealed class GateOver(System.Reflection.Assembly domain, params System.Reflection.Assembly[] adapters) : RuleCoverageGate(domain, adapters);

    // Covers nothing, and records what it was asked about.
    private sealed class ScopedGate(System.Reflection.Assembly domain) : RuleCoverageGate(domain)
    {
        public List<string> Asked { get; } = [];

        protected override bool Covers(RuleDescriptor rule)
        {
            Asked.Add(rule.Id);
            return false;
        }
    }
}
