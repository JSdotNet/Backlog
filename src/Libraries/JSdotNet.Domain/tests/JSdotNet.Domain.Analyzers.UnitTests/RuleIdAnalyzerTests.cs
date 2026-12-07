using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers.UnitTests;

/// <summary>JSDOM001: every rule id has the shape <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> and is used by one rule only.</summary>
public class RuleIdAnalyzerTests
{
    private const string Rules = """
        using JSdotNet.Domain.Rules;

        public static class CounterRules
        {
        {0}
        }
        """;

    private static string WithRules(string declarations) => Rules.Replace("{0}", declarations, StringComparison.Ordinal);

    [Fact]
    public async Task Should_ReportNothing_When_EveryRuleIdIsWellFormedAndUnique()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), WithRules("""
                public static readonly Guard<int> NotNegative =
                    Rule.Guard<int>("test.counter.not-negative", v => v >= 0, "Below zero.");
                public static readonly Effect StampsStart = Rule.Effect("test.counter.stamps-start");
                public static readonly Effect Version2 = Rule.Effect("test2.counter-v2.rule3");
            """));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("test.counter")]
    [InlineData("test.counter.not-negative.again")]
    [InlineData("Test.Counter.NotNegative")]
    [InlineData("test.counter.not_negative")]
    [InlineData("test.counter.-not-negative")]
    [InlineData("test.counter.not--negative")]
    [InlineData("test..not-negative")]
    [InlineData("test.counter.2nd")]
    [InlineData("")]
    public async Task Should_ReportAnError_When_AGuardIdIsMalformed(string id)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), WithRules($$"""
                public static readonly Guard<int> NotNegative =
                    Rule.Guard<int>("{{id}}", v => v >= 0, v => $"{v} is below zero.");
            """));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal($"\"{id}\"", diagnostic.Spanned());
    }

    [Fact]
    public async Task Should_ReportAnError_When_AnEffectIdIsMalformed()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), WithRules("""
                public static readonly Effect StampsStart = Rule.Effect("StampsStart");
            """));

        Assert.Equal("JSDOM001", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReadTheConstant_When_TheIdIsANamedConstant()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), WithRules("""
                private const string Id = "counter-not-negative";
                public static readonly Effect StampsStart = Rule.Effect(id: Id);
            """));

        Assert.Equal("JSDOM001", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheIdIsNotAConstant()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), WithRules("""
                public static Effect Named(string id) => Rule.Effect(id);
            """));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportEveryRule_When_TwoRulesShareAnId()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            new RuleIdAnalyzer(),
            WithRules("""
                public static readonly Guard<int> NotNegative =
                    Rule.Guard<int>("test.counter.not-negative", v => v >= 0, "Below zero.");
                public static readonly Effect Other = Rule.Effect("test.counter.other");
            """),
            """
            using JSdotNet.Domain.Rules;

            public static class MoreCounterRules
            {
                public static readonly Effect NotNegative = Rule.Effect("test.counter.not-negative");
            }
            """);

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, diagnostic =>
        {
            Assert.Equal("JSDOM001", diagnostic.Id);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Equal("\"test.counter.not-negative\"", diagnostic.Spanned());
            Assert.Contains("test.counter.not-negative", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Should_ReportNothing_When_ACallIsNotTheDomainRuleFactory()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new RuleIdAnalyzer(), """
            public static class Rule
            {
                public static object Effect(string id) => id;
            }

            public static class Uses
            {
                public static readonly object A = Rule.Effect("Not A Rule Id");
                public static readonly object B = Rule.Effect("Not A Rule Id");
            }
            """);

        Assert.Empty(diagnostics);
    }
}
