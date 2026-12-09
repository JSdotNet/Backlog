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
    public void Should_KeepItsEnabledStateInOnePrivateWritableField_When_Declared()
    {
        var fields = typeof(Effect).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        var enabled = Assert.Single(fields, field => field.FieldType == typeof(bool));
        Assert.Equal("_enabled", enabled.Name);
        Assert.True(enabled.IsPrivate);
        Assert.False(enabled.IsInitOnly);
    }

    [Fact]
    public void Should_SkipTheChange_When_ItsEnabledFieldIsCleared()
    {
        var effect = Rule.Effect("test.counter.stamps-start");
        typeof(Effect).GetField("_enabled", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(effect, false);
        var counter = new Counter();

        effect.Apply(counter, new DateOnly(2026, 12, 4), static (target, today) => target.StartedOn = today);

        Assert.Null(counter.StartedOn);
    }

    [Fact]
    public void Should_ExposeNoWayToDisableIt_When_UsedFromOutside()
    {
        Assert.Empty(typeof(Effect).GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public));
        Assert.DoesNotContain(
            typeof(Effect).GetProperties(BindingFlags.Instance | BindingFlags.Public),
            property => property.CanWrite);
    }
}
