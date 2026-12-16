using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Testing.UnitTests.Sample;

// Proving tests that reach each verdict, run through the kit by ProofHarness. The class is
// internal so xUnit never discovers it: four of these tests are meant to fail.
#pragma warning disable xUnit1000 // Test classes must be public: this one must not run on its own.

/// <summary>One proving test per verdict, over <see cref="Counter"/>.</summary>
internal sealed class CounterProofFixture
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    /// <summary>PROVEN: with the limit off, the fourth step goes through and both assertions fail.</summary>
    [ProofFact("sample.counter.stays-under-limit")]
    public void Should_RefuseTheStep_When_ItWouldPassTheLimit()
    {
        var counter = Counter.Create("Main");
        counter.Increment(Counter.Limit, Today);

        var result = counter.Increment(1, Today);

        Assert.True(result is Failure { Error: { Code: "sample.counter.stays-under-limit" } });
        Assert.Equal(Counter.Limit, counter.Count);
    }

    /// <summary>PROVEN, for an effect: with the stamp off, the counter has no start date.</summary>
    [ProofFact("sample.counter.first-increment-stamps-start")]
    public void Should_StampTheStart_When_TheCounterFirstCountsUp()
    {
        var counter = Counter.Create("Main");

        counter.Increment(1, Today);
        counter.Increment(1, Today.AddDays(1));

        Assert.Equal(Today, counter.StartedOn);
    }

    /// <summary>VACUOUS, for an effect: the stamp is reached, but nothing asserts what it stamps.</summary>
    [ProofFact("sample.counter.first-increment-stamps-start")]
    public void Should_CountUp_When_TheCounterFirstCountsUp()
    {
        var counter = Counter.Create("Main");

        counter.Increment(1, Today);

        Assert.Equal(1, counter.Count);
    }

    /// <summary>
    /// MISWIRED, for an effect: <see cref="Counter.Reset"/> never reaches the stamp, and the test
    /// leans on the process-wide numbering, so its second run fails with the effect never reached.
    /// </summary>
    [ProofFact("sample.counter.first-increment-stamps-start")]
    public void Should_LeaveTheStartUnstamped_When_TheCounterIsReset()
    {
        var counter = Counter.Create("Main");

        counter.Reset();

        Assert.Equal(1, counter.Id);
        Assert.Null(counter.StartedOn);
    }

    /// <summary>VACUOUS: a valid rename never asks the rule anything it could refuse.</summary>
    [ProofFact("sample.counter.name-is-set")]
    public void Should_TakeTheName_When_TheCounterIsRenamed()
    {
        var counter = Counter.Create("Main");

        counter.Rename("Side");

        Assert.Equal("Side", counter.Name);
    }

    /// <summary>BROKEN: the test expects a step of zero to go through, which the rule refuses.</summary>
    [ProofFact("sample.counter.step-is-positive")]
    public void Should_CountUp_When_TheStepIsZero()
    {
        var counter = Counter.Create("Main");

        var result = counter.Increment(0, Today);

        Assert.True(result is Ok);
    }

    /// <summary>
    /// MISWIRED: the test names a rule <see cref="Counter.Reset"/> never asks, and leans on the
    /// process-wide numbering, so its second run fails with the rule never evaluated.
    /// </summary>
    [ProofFact("sample.counter.step-is-positive")]
    public void Should_EmptyTheCounter_When_ItIsReset()
    {
        var counter = Counter.Create("Main");

        counter.Reset();

        Assert.Equal(1, counter.Id);
        Assert.Equal(0, counter.Count);
    }

    /// <summary>INCONCLUSIVE: with the rule off the note becomes null and the test dies on a NullReferenceException.</summary>
    [ProofFact("sample.counter.note-is-set")]
    public void Should_KeepTheNote_When_ItIsClearedWithNothing()
    {
        var counter = Counter.Create("Main");
        counter.SetNote("draft");

        counter.SetNote(null);

        Assert.Equal(5, counter.Note!.Length);
    }

    /// <summary>MISWIRED as well: no catalog declares the rule this test names.</summary>
    [ProofFact("sample.counter.not-declared")]
    public void Should_Pass_When_ItNamesARuleNobodyDeclared() =>
        Assert.Equal("Main", Counter.Create("Main").Name);

    /// <summary>PROVEN, at a form: the attribute asks the guard, so with the guard off the zero step goes through.</summary>
    [ProofFact("sample.counter.step-is-positive", Adapter = typeof(StepIsPositiveOnForm))]
    public void Should_RefuseAZeroStep_When_TheFormAsksTheGuard() =>
        Assert.Equal(["A step of 0 does not count up."], CounterForms.Messages(new CounterStepForm { Step = 0 }));

    /// <summary>VACUOUS, at a form: the attribute refuses on its own, so knocking the guard out changes nothing.</summary>
    [ProofFact("sample.counter.step-is-positive", Adapter = typeof(BypassingStepIsPositiveOnForm))]
    public void Should_RefuseAZeroStep_When_TheFormBypassesTheGuard() =>
        Assert.Equal(["A step of 0 does not count up."], CounterForms.Messages(new BypassedStepForm { Step = 0 }));

    /// <summary>MISWIRED: the adapter asks another rule than the one the test names.</summary>
    [ProofFact("sample.counter.stays-under-limit", Adapter = typeof(StepIsPositiveOnForm))]
    public void Should_RefuseAZeroStep_When_TheProofNamesAnotherRule() =>
        Assert.Equal(["A step of 0 does not count up."], CounterForms.Messages(new CounterStepForm { Step = 0 }));

    /// <summary>MISWIRED: what the test names as its adapter is no adapter.</summary>
    [ProofFact("sample.counter.step-is-positive", Adapter = typeof(Counter))]
    public void Should_RefuseAZeroStep_When_TheAdapterIsNoAdapter() =>
        Assert.Equal(["A step of 0 does not count up."], CounterForms.Messages(new CounterStepForm { Step = 0 }));

    /// <summary>Not a test a person writes: the id is not a rule id.</summary>
    [ProofFact("Counter")]
    public void Should_Error_When_TheIdIsNoRuleId() =>
        Assert.Equal("Main", Counter.Create("Main").Name);

    /// <summary>Not a test a person writes: a [ProofFact] cannot take arguments.</summary>
    [ProofFact("sample.counter.stays-under-limit")]
    public void Should_Error_When_TheProofTakesArguments(int step) =>
        Assert.True(step > 0);
}
#pragma warning restore xUnit1000
