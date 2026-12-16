using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>
/// Each fixture test, run through the kit, reports the verdict its wiring earns, as the
/// rule-off case's result message; only PROVEN passes.
/// </summary>
[Collection(ProofHarnessCollection.Name)]
public class ProofVerdictTests
{
    [Fact]
    public async Task Should_PassAsProven_When_TheTestFailsOnAnAssertionWithTheGuardOff()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_RefuseTheStep_When_ItWouldPassTheLimit));

        Assert.True(ruleOn.Passed);
        Assert.True(ruleOff.Passed);
        Assert.StartsWith("PROVEN: the test fails on an assertion with sample.counter.stays-under-limit off (evaluated 2 times)", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(0, ruleOff.Summary.Failed);
        Assert.Equal(0, ruleOff.TestsFailedReported);
    }

    [Fact]
    public async Task Should_PassAsProven_When_TheTestFailsOnAnAssertionWithTheEffectOff()
    {
        var (_, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_StampTheStart_When_TheCounterFirstCountsUp));

        Assert.True(ruleOff.Passed);
        Assert.StartsWith("PROVEN: the test fails on an assertion with sample.counter.first-increment-stamps-start off (evaluated 2 times), and passes", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Should_FailAsVacuous_When_TheTestPassesWithTheEffectOff()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_CountUp_When_TheCounterFirstCountsUp));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("VACUOUS: the test passed with sample.counter.first-increment-stamps-start off", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.Summary.Failed);
    }

    [Fact]
    public async Task Should_FailAsMiswired_When_TheTestFailsWithoutTheEffectBeingReached()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_LeaveTheStartUnstamped_When_TheCounterIsReset));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("MISWIRED: the test failed with sample.counter.first-increment-stamps-start off, but the rule was never evaluated", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.Summary.Failed);
    }

    [Fact]
    public async Task Should_FailAsVacuous_When_TheTestPassesWithTheRuleOff()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_TakeTheName_When_TheCounterIsRenamed));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("VACUOUS: the test passed with sample.counter.name-is-set off", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.Summary.Failed);
        Assert.Equal(1, ruleOff.TestsFailedReported);
    }

    [Fact]
    public async Task Should_FailAsBroken_When_TheTestFailsWithTheRuleOn()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_CountUp_When_TheStepIsZero));

        Assert.False(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("BROKEN: the test fails with sample.counter.step-is-positive on", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.Summary.Failed);
    }

    [Fact]
    public async Task Should_FailAsMiswired_When_TheTestFailsWithoutTheRuleBeingEvaluated()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_EmptyTheCounter_When_ItIsReset));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("MISWIRED: the test failed with sample.counter.step-is-positive off, but the rule was never evaluated", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Equal(1, ruleOff.Summary.Failed);
    }

    [Fact]
    public async Task Should_FailAsInconclusive_When_TheTestFailsOnAnUnexpectedException()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_KeepTheNote_When_ItIsClearedWithNothing));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("INCONCLUSIVE: with sample.counter.note-is-set off", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("System.NullReferenceException", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Should_FailAsMiswired_When_NoCatalogDeclaresTheRule()
    {
        var (ruleOn, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_Pass_When_ItNamesARuleNobodyDeclared));

        Assert.True(ruleOn.Passed);
        Assert.False(ruleOff.Passed);
        Assert.StartsWith("MISWIRED:", ruleOff.ResultMessage, StringComparison.Ordinal);
        Assert.Contains("No RuleCatalog", ruleOff.ResultMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Should_RestoreTheGuard_When_TheRuleOffRunFailed()
    {
        var (_, ruleOff) = await RunAsync(nameof(CounterProofFixture.Should_KeepTheNote_When_ItIsClearedWithNothing));

        Assert.False(ruleOff.Passed);
        Assert.False(CounterRules.NoteIsSet.Check(null));
    }

    [Fact]
    public async Task Should_RestoreTheGuard_When_TheRuleOffRunFailedOnItsAssertion()
    {
        await RunAsync(nameof(CounterProofFixture.Should_RefuseTheStep_When_ItWouldPassTheLimit));

        Assert.False(CounterRules.StaysUnderLimit.Check(Counter.Limit + 1));
    }

    [Fact]
    public async Task Should_RestoreTheEffect_When_TheRuleOffRunFailed()
    {
        await RunAsync(nameof(CounterProofFixture.Should_StampTheStart_When_TheCounterFirstCountsUp));
        var counter = Counter.Create("After");

        counter.Increment(1, new DateOnly(2026, 12, 5));

        Assert.Equal(new DateOnly(2026, 12, 5), counter.StartedOn);
    }

    private static async Task<(CaseReport RuleOn, CaseReport RuleOff)> RunAsync(string method)
    {
        var reports = await ProofHarness.RunAsync(method);

        Assert.Equal(2, reports.Count);
        return (
            reports.Single(report => report.TestCase is not ProofTestCase),
            reports.Single(report => report.TestCase is ProofTestCase));
    }
}
