using System.Reflection;
using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.UnitTests.Rules;

/// <summary>An effect makes a change happen, through a static lambda handed its state and argument.</summary>
public class EffectTests
{
    private static readonly Effect StampsStart = Rule.Effect("test.counter.stamps-start");

    private sealed class Counter
    {
        public DateOnly? StartedOn { get; set; }
    }

    [Fact]
    public void Should_ApplyTheChange_When_Enabled()
    {
        var counter = new Counter();
        var day = new DateOnly(2026, 12, 4);

        StampsStart.Apply(counter, day, static (target, today) => target.StartedOn = today);

        Assert.Equal(day, counter.StartedOn);
    }

    [Fact]
    public void Should_Throw_When_GivenNoChange()
    {
        Assert.Throws<ArgumentNullException>(() => StampsStart.Apply<Counter, int>(new Counter(), 0, null!));
    }

    [Fact]
    public void Should_ReturnTheChangedValue_When_TheChangeReturnsOne()
    {
        var day = new DateOnly(2026, 12, 4);

        var stamped = StampsStart.Apply((DateOnly?)null, day, static (startedOn, today) => startedOn ?? today);

        Assert.Equal(day, stamped);
    }

    [Fact]
    public void Should_Throw_When_GivenNoValueChange()
    {
        Assert.Throws<ArgumentNullException>(() => StampsStart.Apply(0, 0, (Func<int, int, int>)null!));
    }

    [Fact]
    public void Should_KeepWhetherItAppliesInOnePrivateWritableField_When_Declared()
    {
        var fields = typeof(Effect).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        var applies = Assert.Single(fields, field => field.FieldType == typeof(Func<bool>));
        Assert.Equal("_applies", applies.Name);
        Assert.True(applies.IsPrivate);
        Assert.False(applies.IsInitOnly);
    }

    [Fact]
    public void Should_SkipTheChangeAndAskTheSeam_When_ItsSeamSaysNo()
    {
        var effect = Rule.Effect("test.counter.stamps-start");
        var asked = 0;
        SetApplies(effect, () =>
        {
            asked++;
            return false;
        });
        var counter = new Counter();

        effect.Apply(counter, new DateOnly(2026, 12, 4), static (target, today) => target.StartedOn = today);
        var stamped = effect.Apply((DateOnly?)null, new DateOnly(2026, 12, 4), static (startedOn, today) => startedOn ?? today);

        Assert.Null(counter.StartedOn);
        Assert.Null(stamped);
        Assert.Equal(2, asked);
    }

    [Fact]
    public void Should_ExposeNoWayToDisableIt_When_UsedFromOutside()
    {
        Assert.Empty(typeof(Effect).GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public));
        Assert.DoesNotContain(
            typeof(Effect).GetProperties(BindingFlags.Instance | BindingFlags.Public),
            property => property.CanWrite);
    }

    private static void SetApplies(Effect effect, Func<bool> applies) =>
        typeof(Effect).GetField("_applies", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(effect, applies);
}
