using JSdotNet.Domain.Results;
using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>A knockout swaps a rule's private field for the length of a scope, and always puts it back.</summary>
[Collection(ProofHarnessCollection.Name)]
public class RuleKnockoutTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    [Fact]
    public void Should_AllowEveryValueAndCountTheCalls_When_AGuardIsKnockedOut()
    {
        using var knockout = RuleKnockout.Disable(CounterRules.StaysUnderLimit);

        Assert.True(CounterRules.StaysUnderLimit.Check(Counter.Limit + 1));
        Assert.True(CounterRules.StaysUnderLimit.Enforce(Counter.Limit + 1) is Ok);
        Assert.Equal(2, knockout.Evaluations);
        Assert.Equal("sample.counter.stays-under-limit", knockout.RuleId);
    }

    [Fact]
    public void Should_RestoreTheGuard_When_TheScopeIsDisposed()
    {
        using (RuleKnockout.Disable(CounterRules.StaysUnderLimit))
        {
        }

        Assert.False(CounterRules.StaysUnderLimit.Check(Counter.Limit + 1));
    }

    [Fact]
    public void Should_RestoreTheGuard_When_TheBodyThrows()
    {
        Assert.Throws<InvalidOperationException>(FailWhileKnockedOut);

        Assert.False(CounterRules.StaysUnderLimit.Check(Counter.Limit + 1));
    }

    private static void FailWhileKnockedOut()
    {
        using (RuleKnockout.Disable(CounterRules.StaysUnderLimit))
        {
            throw new InvalidOperationException("The body failed.");
        }
    }

    [Fact]
    public void Should_StopTheChangeAndCountTheCalls_When_AnEffectIsKnockedOut()
    {
        var counter = Counter.Create("Main");

        using (var knockout = RuleKnockout.Disable(CounterRules.FirstIncrementStampsStart))
        {
            counter.Increment(1, Today);
            counter.Increment(1, Today);
            Assert.Equal(2, knockout.Evaluations);
        }

        Assert.Null(counter.StartedOn);
    }

    [Fact]
    public void Should_KeepTheValueAndCountTheCall_When_AValueEffectIsKnockedOut()
    {
        var counter = Counter.Create("Main");

        using (var knockout = RuleKnockout.Disable(CounterRules.NoteIsTrimmed))
        {
            counter.SetNote("  draft ");
            Assert.Equal(1, knockout.Evaluations);
        }

        Assert.Equal("  draft ", counter.Note);
    }

    [Fact]
    public void Should_CountNothing_When_TheKnockedOutEffectIsNeverReached()
    {
        var counter = Counter.Create("Main");

        using var knockout = RuleKnockout.Disable(CounterRules.FirstIncrementStampsStart);
        counter.Reset();

        Assert.Equal(0, knockout.Evaluations);
    }

    [Fact]
    public void Should_RestoreTheEffect_When_TheScopeIsDisposed()
    {
        var counter = Counter.Create("Main");

        using (RuleKnockout.Disable(CounterRules.FirstIncrementStampsStart))
        {
        }

        counter.Increment(1, Today);
        Assert.Equal(Today, counter.StartedOn);
    }

    [Fact]
    public void Should_KnockOutTheGuard_When_ItIsHeldAsAnObject()
    {
        object rule = CounterRules.NoteIsSet;

        using (var knockout = RuleKnockout.Disable(rule))
        {
            Assert.True(CounterRules.NoteIsSet.Check(null));
            Assert.Equal(1, knockout.Evaluations);
        }

        Assert.False(CounterRules.NoteIsSet.Check(null));
    }

    [Fact]
    public void Should_Refuse_When_TheObjectIsNoRule()
    {
        Assert.Throws<ArgumentException>(() => RuleKnockout.Disable(new object()));
    }

    [Fact]
    public void Should_Refuse_When_TheRuleIsAlreadyKnockedOut()
    {
        using var first = RuleKnockout.Disable(CounterRules.StaysUnderLimit);

        Assert.Throws<InvalidOperationException>(() => RuleKnockout.Disable(CounterRules.StaysUnderLimit));
    }

    [Fact]
    public void Should_RestoreOnce_When_TheScopeIsDisposedTwice()
    {
        var first = RuleKnockout.Disable(CounterRules.StaysUnderLimit);
        first.Dispose();

        using var second = RuleKnockout.Disable(CounterRules.StaysUnderLimit);
        first.Dispose();

        Assert.True(CounterRules.StaysUnderLimit.Check(Counter.Limit + 1));
    }
}
