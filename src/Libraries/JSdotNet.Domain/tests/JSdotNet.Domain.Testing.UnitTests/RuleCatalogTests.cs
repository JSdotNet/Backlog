using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing.UnitTests.Sample;

namespace JSdotNet.Domain.Testing.UnitTests;

/// <summary>The generator writes a catalog of the assembly's rules, which the kit reads.</summary>
public class RuleCatalogTests
{
    [Fact]
    public void Should_ListEveryRule_When_TheAssemblyDeclaresRules()
    {
        var rules = RuleCatalogs.Read(typeof(Counter).Assembly);

        Assert.NotNull(rules);
        Assert.Equal(
            [
                "sample.counter.first-increment-stamps-start",
                "sample.counter.name-is-set",
                "sample.counter.note-is-set",
                "sample.counter.note-is-trimmed",
                "sample.counter.stays-under-limit",
                "sample.counter.step-is-positive",
            ],
            rules.Select(rule => rule.Id));
    }

    [Fact]
    public void Should_NameTheDeclaringTypeAndMember_When_ARuleIsListed()
    {
        var rule = RuleCatalogs.Read(typeof(Counter).Assembly)!.Single(rule => rule.Id == "sample.counter.stays-under-limit");

        Assert.Equal(new RuleDescriptor("sample.counter.stays-under-limit", typeof(CounterRules), nameof(CounterRules.StaysUnderLimit)), rule);
    }

    [Fact]
    public void Should_FindTheDeclaredRule_When_AskedForItsId()
    {
        Assert.Same(CounterRules.FirstIncrementStampsStart, RuleCatalogs.Find("sample.counter.first-increment-stamps-start", typeof(Counter).Assembly));
    }

    [Fact]
    public void Should_FindNothing_When_NoCatalogDeclaresTheId()
    {
        Assert.Null(RuleCatalogs.Find("sample.counter.not-declared", typeof(Counter).Assembly));
    }

    [Fact]
    public void Should_ReadNoCatalog_When_TheAssemblyDeclaresNoRule()
    {
        Assert.Null(RuleCatalogs.Read(typeof(Rule).Assembly));
    }
}
