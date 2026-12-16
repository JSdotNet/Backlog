using System.Reflection;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.UnitTests.Rules;

/// <summary>A guard rejects a change: enforcing it codes the error by the rule id, checking it only reads.</summary>
public class GuardTests
{
    private static readonly Guard<int> NotNegative = Rule.Guard<int>(
        "test.counter.not-negative",
        value => value >= 0,
        value => $"{value} is below zero.");

    [Fact]
    public void Should_ReturnOk_When_TheRuleAllowsTheValue()
    {
        Assert.IsType<Ok>(NotNegative.Enforce(0).Value);
    }

    [Fact]
    public void Should_ReturnAnErrorCodedByTheRuleId_When_TheRuleRefusesTheValue()
    {
        var error = Assert.IsType<Failure>(NotNegative.Enforce(-3).Value).Error;

        Assert.Equal("test.counter.not-negative", error.Code);
        Assert.Equal("-3 is below zero.", error.Message);
        Assert.Equal(ErrorType.Validation, error.Type);
    }

    [Fact]
    public void Should_UseTheFixedMessage_When_DeclaredWithOne()
    {
        var guard = Rule.Guard<int>("test.counter.not-negative", value => value >= 0, "Below zero.");

        Assert.Equal("Below zero.", Assert.IsType<Failure>(guard.Enforce(-1).Value).Error.Message);
    }

    [Fact]
    public void Should_AnswerTrue_When_CheckedWithAnAllowedValue()
    {
        Assert.True(NotNegative.Check(5));
    }

    [Fact]
    public void Should_AnswerFalse_When_CheckedWithARefusedValue()
    {
        Assert.False(NotNegative.Check(-5));
    }

    [Fact]
    public void Should_NotBuildTheMessage_When_OnlyChecked()
    {
        var built = 0;
        var guard = Rule.Guard<int>("test.counter.not-negative", value => value >= 0, value =>
        {
            built++;
            return "Below zero.";
        });

        guard.Check(-1);
        guard.Enforce(1);

        Assert.Equal(0, built);
    }

    [Fact]
    public void Should_KeepItsCheckInOnePrivateWritableField_When_Declared()
    {
        var fields = typeof(Guard<int>).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        var predicate = Assert.Single(fields, field => field.FieldType == typeof(Func<int, bool>));
        Assert.Equal("_predicate", predicate.Name);
        Assert.True(predicate.IsPrivate);
        Assert.False(predicate.IsInitOnly);
    }

    [Fact]
    public void Should_ExposeNoWayToReplaceTheCheck_When_UsedFromOutside()
    {
        var members = typeof(Guard<int>).GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public);

        Assert.DoesNotContain(members, member => member is FieldInfo);
        Assert.DoesNotContain(
            typeof(Guard<int>).GetProperties(BindingFlags.Instance | BindingFlags.Public),
            property => property.CanWrite);
    }
}
