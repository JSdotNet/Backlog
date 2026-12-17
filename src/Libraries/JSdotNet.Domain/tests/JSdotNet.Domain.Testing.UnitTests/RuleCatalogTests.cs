using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using JSdotNet.Domain.Rules;
using JSdotNet.Domain.Testing.UnitTests.Sample;
using JSdotNet.Results;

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
    public void Should_FindTheDeclaredRule_When_OnlyAnAssemblyThatUsesJustResultLeadsToIt()
    {
        // The tests reference an endpoint that returns a Result, and only the endpoint references the rules.
        var endpoint = EmitAssemblyUsing("Sample.Endpoint", typeof(Result), typeof(Counter));
        var tests = EmitAssemblyUsing("Sample.Endpoint.UnitTests", endpoint.GetType("Uses", throwOnError: true)!);
        Assert.DoesNotContain(endpoint.GetReferencedAssemblies(), name => name.Name == typeof(Rule).Assembly.GetName().Name);

        Assert.Same(CounterRules.FirstIncrementStampsStart, RuleCatalogs.Find("sample.counter.first-increment-stamps-start", tests));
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

    /// <summary>Loads an assembly whose one class, <c>Uses</c>, has a field of each type, so it references their assemblies alone.</summary>
    private static Assembly EmitAssemblyUsing(string name, params Type[] types)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name), typeof(object).Assembly);
        var uses = builder.DefineDynamicModule(name).DefineType("Uses", TypeAttributes.Public);
        foreach (var type in types)
        {
            uses.DefineField(type.Name, type, FieldAttributes.Public);
        }

        uses.CreateType();

        using var image = new MemoryStream();
        builder.Save(image);
        image.Position = 0;
        return AssemblyLoadContext.Default.LoadFromStream(image);
    }
}
