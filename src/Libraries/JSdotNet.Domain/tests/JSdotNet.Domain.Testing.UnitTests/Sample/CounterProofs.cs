using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Testing.UnitTests.Sample;

/// <summary>
/// The kit used as a project would use it: these run in the real test run, each as a rule-on
/// case and a rule-off case in the "Rule knockouts" collection, and both must pass.
/// </summary>
public class CounterProofs
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    [ProofFact("sample.counter.step-is-positive", Adapter = typeof(StepIsPositiveOnForm))]
    public void Should_RefuseAZeroStep_When_TheFormIsValidated() =>
        Assert.Equal(["A step of 0 does not count up."], CounterForms.Messages(new CounterStepForm { Step = 0 }));

    [ProofFact("sample.counter.stays-under-limit")]
    public void Should_RefuseTheStep_When_ItWouldPassTheLimit()
    {
        var counter = Counter.Create("Main");
        counter.Increment(Counter.Limit, Today);

        var result = counter.Increment(1, Today);

        Assert.True(result is Failure { Error: { Code: "sample.counter.stays-under-limit" } });
        Assert.Equal(Counter.Limit, counter.Count);
    }

    [ProofFact("sample.counter.first-increment-stamps-start")]
    public void Should_StampTheStart_When_TheCounterFirstCountsUp()
    {
        var counter = Counter.Create("Main");

        counter.Increment(1, Today);
        counter.Increment(1, Today.AddDays(1));

        Assert.Equal(Today, counter.StartedOn);
    }

    [ProofFact("sample.counter.note-is-trimmed")]
    public void Should_TrimTheNote_When_ItIsSet()
    {
        var counter = Counter.Create("Main");

        counter.SetNote("  draft ");

        Assert.Equal("draft", counter.Note);
    }

    [ProofFact("sample.counter.name-is-set")]
    public void Should_KeepTheName_When_TheNewNameIsBlank()
    {
        var counter = Counter.Create("Main");

        var result = counter.Rename(" ");

        Assert.True(result is Failure { Error: { Code: "sample.counter.name-is-set" } });
        Assert.Equal("Main", counter.Name);
    }

    [ProofFact("sample.counter.step-is-positive")]
    public void Should_RefuseTheStep_When_ItDoesNotCountUp()
    {
        var counter = Counter.Create("Main");

        var result = counter.Increment(-1, Today);

        Assert.True(result is Failure { Error: { Code: "sample.counter.step-is-positive" } });
        Assert.Equal(0, counter.Count);
    }

    [ProofFact("sample.counter.note-is-set")]
    public void Should_KeepTheNote_When_ItIsClearedWithNothing()
    {
        var counter = Counter.Create("Main");
        counter.SetNote("draft");

        var result = counter.SetNote(null);

        Assert.True(result is Failure { Error: { Code: "sample.counter.note-is-set" } });
        Assert.Equal("draft", counter.Note);
    }
}
