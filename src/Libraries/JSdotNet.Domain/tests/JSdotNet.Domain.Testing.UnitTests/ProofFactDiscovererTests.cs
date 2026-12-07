using JSdotNet.Domain.Testing.UnitTests.Sample;
using Xunit.Sdk;
using Xunit.v3;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>A [ProofFact] test becomes a rule-on case and a rule-off case that runs alone.</summary>
public class ProofFactDiscovererTests
{
    private const string Proven = nameof(CounterProofFixture.Should_RefuseTheStep_When_ItWouldPassTheLimit);

    [Fact]
    public async Task Should_YieldARuleOnAndARuleOffCase_When_ATestProvesARule()
    {
        var cases = await ProofHarness.DiscoverAsync(Proven);

        Assert.Collection(
            cases,
            ruleOn => Assert.EndsWith($"{Proven} [rule on]", ruleOn.TestCaseDisplayName, StringComparison.Ordinal),
            ruleOff => Assert.EndsWith($"{Proven} [proof: rule off]", ruleOff.TestCaseDisplayName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Should_SetTheProvesTraitToTheRuleId_When_ATestProvesARule()
    {
        var cases = await ProofHarness.DiscoverAsync(Proven);

        Assert.All(cases, testCase =>
            Assert.Equal(["sample.counter.stays-under-limit"], testCase.Traits[ProofFactAttribute.Trait]));
    }

    [Fact]
    public async Task Should_RunTheRuleOffCaseInTheKnockoutCollection_When_Discovered()
    {
        var cases = await ProofHarness.DiscoverAsync(Proven);

        var ruleOff = Assert.IsType<ProofTestCase>(cases.Last());
        Assert.Equal("Rule knockouts", ruleOff.TestCollection.TestCollectionDisplayName);
        Assert.True(ruleOff.TestCollection.DisableParallelization);
        Assert.Equal("sample.counter.stays-under-limit", ruleOff.RuleId);
    }

    [Fact]
    public async Task Should_LeaveTheRuleOnCaseInItsOwnCollection_When_Discovered()
    {
        var cases = await ProofHarness.DiscoverAsync(Proven);

        var ruleOn = cases.First();
        Assert.IsNotType<ProofTestCase>(ruleOn);
        Assert.Equal("Proof fixture", ruleOn.TestCollection.TestCollectionDisplayName);
        Assert.False(ruleOn.TestCollection.DisableParallelization);
    }

    [Fact]
    public async Task Should_GiveEachCaseItsOwnId_When_Discovered()
    {
        var cases = await ProofHarness.DiscoverAsync(Proven);

        Assert.Equal(2, cases.Select(testCase => testCase.UniqueID).Distinct().Count());
    }

    [Fact]
    public async Task Should_ReportAnError_When_TheProofTakesArguments()
    {
        var cases = await ProofHarness.DiscoverAsync(nameof(CounterProofFixture.Should_Error_When_TheProofTakesArguments));

        var error = Assert.IsType<ExecutionErrorTestCase>(Assert.Single(cases));
        Assert.Equal("[ProofFact] methods take no parameters.", error.ErrorMessage);
    }

    [Fact]
    public async Task Should_KeepTheRuleId_When_TheRuleOffCaseIsSerialized()
    {
        var ruleOff = (await ProofHarness.DiscoverAsync(Proven)).OfType<ProofTestCase>().Single();

        var copy = SerializationHelper.Instance.Deserialize(SerializationHelper.Instance.Serialize(ruleOff));

        var restored = Assert.IsType<ProofTestCase>(copy);
        Assert.Equal(ruleOff.RuleId, restored.RuleId);
        Assert.Equal(ruleOff.UniqueID, restored.UniqueID);
        Assert.Equal("Rule knockouts", restored.TestCollection.TestCollectionDisplayName);
        Assert.True(restored.TestCollection.DisableParallelization);
    }

    [Fact]
    public async Task Should_ReportAnError_When_TheIdIsNoRuleId()
    {
        var cases = await ProofHarness.DiscoverAsync(nameof(CounterProofFixture.Should_Error_When_TheIdIsNoRuleId));

        var error = Assert.IsType<ExecutionErrorTestCase>(Assert.Single(cases));
        Assert.StartsWith("[ProofFact] names 'Counter', which is not a rule id", error.ErrorMessage, StringComparison.Ordinal);
    }
}
