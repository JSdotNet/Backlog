using System.Collections.Immutable;
using JSdotNet.Domain.Rules;
using JSdotNet.Results;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace JSdotNet.Domain.Generators.UnitTests;

/// <summary>The generator lists every rule it can point at, and reports every one it cannot.</summary>
public class RuleCatalogGeneratorTests
{
    [Fact]
    public void Should_ListTheRule_When_AStaticFieldDeclaresIt()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public static class CounterRules
            {
                public static readonly Guard<int> Limit = Rule.Guard<int>("sample.counter.limit", count => count < 3, "Over the limit.");
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Contains(
            """new global::JSdotNet.Domain.Rules.RuleDescriptor("sample.counter.limit", typeof(global::Sample.CounterRules), "Limit"),""",
            run.Source,
            StringComparison.Ordinal);
        Assert.Contains("[assembly: global::JSdotNet.Domain.Rules.RuleCatalogAttribute(typeof(global::JSdotNet.Domain.Generated.Sample.Rules.RuleCatalog))]", run.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void Should_ListTheRule_When_AStaticPropertyDeclaresIt()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            internal static class CounterRules
            {
                public static Effect Stamp { get; } = Rule.Effect("sample.counter.stamp");
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Contains("""("sample.counter.stamp", typeof(global::Sample.CounterRules), "Stamp")""", run.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void Should_NameTheTypeByMetadata_When_TheDeclaringTypeIsPrivate()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public class Counter
            {
                private static class Rules
                {
                    public static readonly Effect Stamp = Rule.Effect("sample.counter.stamp");
                }
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Contains(
            """global::System.Type.GetType("Sample.Counter+Rules, Sample.Rules", throwOnError: true)!""",
            run.Source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Should_UseTypeof_When_TheNestedTypeIsReachable()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public class Counter
            {
                internal static class Rules
                {
                    public static readonly Effect Stamp = Rule.Effect("sample.counter.stamp");
                }
            }
            """);

        Assert.Contains("typeof(global::Sample.Counter.Rules)", run.Source, StringComparison.Ordinal);
    }

    [Fact]
    public void Should_ReportTheRule_When_ItsIdIsNotAConstant()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public static class CounterRules
            {
                private static readonly string Id = "sample.counter.limit";
                public static readonly Effect Stamp = Rule.Effect(Id);
            }
            """);

        Assert.Equal("JSDOMGEN001", Assert.Single(run.Diagnostics).Id);
        Assert.Null(run.Source);
    }

    [Fact]
    public void Should_ReportTheRule_When_ItsTypeIsGeneric()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public static class CounterRules<T>
            {
                public static readonly Effect Stamp = Rule.Effect("sample.counter.stamp");
            }
            """);

        Assert.Equal("JSDOMGEN002", Assert.Single(run.Diagnostics).Id);
    }

    [Fact]
    public void Should_ReportTheRule_When_AnInstanceFieldHoldsIt()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public sealed class Counter
            {
                private readonly Effect _stamp = Rule.Effect("sample.counter.stamp");
            }
            """);

        Assert.Equal("JSDOMGEN002", Assert.Single(run.Diagnostics).Id);
    }

    [Fact]
    public void Should_ReportBothRules_When_TwoShareAnId()
    {
        var run = Generate("""
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public static class CounterRules
            {
                public static readonly Effect Stamp = Rule.Effect("sample.counter.stamp");
                public static readonly Effect Restamp = Rule.Effect("sample.counter.stamp");
            }
            """);

        Assert.Equal(["JSDOMGEN003", "JSDOMGEN003"], run.Diagnostics.Select(diagnostic => diagnostic.Id));
    }

    [Fact]
    public void Should_WriteNoCatalog_When_AGuardCallIsNoRule()
    {
        var run = Generate("""
            namespace Sample;
            public static class Checks
            {
                public static readonly int Limit = Checks.Guard("sample.counter.limit");
                private static int Guard(string id) => id.Length;
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Null(run.Source);
    }

    [Fact]
    public void Should_EscapeTheNamespace_When_TheAssemblyNameIsNoIdentifier()
    {
        var run = Generate(
            """
            using JSdotNet.Domain.Rules;
            namespace Sample;
            public static class CounterRules
            {
                public static readonly Effect Stamp = Rule.Effect("sample.counter.stamp");
            }
            """,
            assemblyName: "3rd-party.class");

        Assert.Contains("namespace JSdotNet.Domain.Generated._3rd_party.@class", run.Source, StringComparison.Ordinal);
    }

    private static GeneratorRun Generate(string source, string assemblyName = "Sample.Rules")
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(Rule).Assembly.Location))
            .Append(MetadataReference.CreateFromFile(typeof(Result).Assembly.Location));

        var compilation = CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver.Create(new RuleCatalogGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        // Whatever the generator writes has to compile.
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var generated = output.SyntaxTrees.Skip(1).SingleOrDefault()?.ToString();
        return new GeneratorRun(generated, diagnostics);
    }

    private sealed record GeneratorRun(string? Source, ImmutableArray<Diagnostic> Diagnostics);
}
