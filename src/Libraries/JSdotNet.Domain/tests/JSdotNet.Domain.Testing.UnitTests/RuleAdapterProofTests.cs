using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>
/// A [ProofFact] that names an adapter proves the form's [Rule&lt;TAdapter&gt;]: knocking the
/// guard out lets the value through only while the adapter asks the guard, so an adapter that
/// judges the value itself is caught.
/// </summary>
[Collection(ProofHarnessCollection.Name)]
public class RuleAdapterProofTests
{
    [Fact]
    public async Task Should_PassAsProven_When_TheAdapterAsksTheGuard()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_RefuseAZeroStep_When_TheFormAsksTheGuard));

        Assert.True(ruleOn.Passed);
        Assert.True(ruleOff.Passed);
        Assert.StartsWith("PROVEN: the test fails on an assertion with sample.counter.step-is-positive off (evaluated once)", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Should_CatchTheAdapter_When_ItBypassesTheGuard()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_RefuseAZeroStep_When_TheFormBypassesTheGuard));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("VACUOUS: the test passed with sample.counter.step-is-positive off", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("BypassingStepIsPositiveOnForm never asked sample.counter.step-is-positive's guard", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.TestsFailedReported);
    }

    [Fact]
    public async Task Should_FailAsMiswired_When_TheAdapterAsksAnotherRule()
    {
        var (_, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_RefuseAZeroStep_When_TheProofNamesAnotherRule));

        Assert.False(ruleOff.Passed);
        Assert.StartsWith("MISWIRED:", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("StepIsPositiveOnForm asks 'sample.counter.step-is-positive', not 'sample.counter.stays-under-limit'", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Should_FailAsMiswired_When_TheNamedAdapterIsNoAdapter()
    {
        var (_, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_RefuseAZeroStep_When_TheAdapterIsNoAdapter));

        Assert.False(ruleOff.Passed);
        Assert.StartsWith("MISWIRED:", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Contains($"is not a concrete {RuleAdapters.AdapterBaseTypeName}", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Should_ReadTheRuleTheAdapterAsks_When_GivenAnAdapter()
    {
        Assert.Equal("sample.counter.step-is-positive", RuleAdapters.RuleIdOf(typeof(StepIsPositiveOnForm)));
        Assert.Equal("sample.counter.step-is-positive", RuleAdapters.RuleIdOf(typeof(BypassingStepIsPositiveOnForm)));
    }

    [Fact]
    public void Should_FindEveryConcreteAdapter_When_AnAssemblyIsRead() =>
        Assert.Equal(
            [typeof(BypassingStepIsPositiveOnForm), typeof(StepIsPositiveOnForm)],
            RuleAdapters.Declared(typeof(Counter).Assembly));

    private static async Task<(CaseReport RuleOn, CaseReport RuleOff)> RunAsync(string method)
    {
        var reports = await ProofHarness.RunAsync(method);

        Assert.Equal(2, reports.Count);
        return (
            reports.Single(report => report.TestCase is not ProofTestCase),
            reports.Single(report => report.TestCase is ProofTestCase));
    }
}
