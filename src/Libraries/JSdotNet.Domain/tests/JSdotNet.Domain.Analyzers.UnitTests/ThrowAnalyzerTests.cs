using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers.UnitTests;

/// <summary>JSDOM003: an entity or aggregate throws only argument guards; a broken rule comes back as a <c>Result</c>.</summary>
public class ThrowAnalyzerTests
{
    private const string Counter = """
        using System;
        using JSdotNet.Domain.Entities;
        using JSdotNet.Domain.Results;

        public sealed class CounterOverflowException() : Exception("Overflow.");

        public sealed class Counter(int id) : AggregateRoot<int>(id)
        {
            public int Value { get; private set; }

        {0}
        }
        """;

    private static string WithMembers(string members) => Counter.Replace("{0}", members, StringComparison.Ordinal);

    [Theory]
    [InlineData("public Result Add(int amount) { if (Value + amount > 9) throw new InvalidOperationException(\"Full.\"); Value += amount; return Result.Success(); }", "throw new InvalidOperationException(\"Full.\");")]
    [InlineData("public Result Add(int amount) => amount > 9 ? throw new CounterOverflowException() : Result.Success();", "throw new CounterOverflowException()")]
    [InlineData("public int Peek() => throw new NotSupportedException();", "throw new NotSupportedException()")]
    [InlineData("public Result Fail(Exception reason) => throw reason;", "throw reason")]
    [InlineData("public int Doubled { get { throw new Exception(); } }", "throw new Exception();")]
    [InlineData("public Counter(int id, int start) : this(id) { if (start < 0) throw new InvalidOperationException(); Value = start; }", "throw new InvalidOperationException();")]
    [InlineData("public Func<int> Reader() => () => throw new InvalidOperationException();", "throw new InvalidOperationException()")]
    [InlineData("private static void Fail() { throw new InvalidOperationException(); }", "throw new InvalidOperationException();")]
    public async Task Should_ReportAWarning_When_TheEntityThrowsAnythingButAnArgumentGuard(string member, string thrown)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), WithMembers(member));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM003", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(thrown, diagnostic.Spanned());
    }

    [Theory]
    [InlineData("public Result Add(int amount) { if (amount < 0) throw new ArgumentException(\"Negative.\", nameof(amount)); Value += amount; return Result.Success(); }")]
    [InlineData("public Result Add(int amount) { ArgumentOutOfRangeException.ThrowIfNegative(amount); Value += amount; return Result.Success(); }")]
    [InlineData("public Result Rename(string name) => name is null ? throw new ArgumentNullException(nameof(name)) : Result.Success();")]
    [InlineData("public Result Add(int amount) { if (amount > 9) throw new ArgumentOutOfRangeException(nameof(amount)); return Result.Success(); }")]
    [InlineData("public Result Retry() { try { return Result.Success(); } catch (TimeoutException) { throw; } }")]
    public async Task Should_ReportNothing_When_TheEntityThrowsOnlyArgumentGuards(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), WithMembers(member));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportAWarning_When_AnEntityThatIsNoAggregateThrows()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), """
            using System;
            using JSdotNet.Domain.Entities;

            public sealed class Line(int id) : Entity<int>(id)
            {
                public void Change(int quantity) => throw new InvalidOperationException();
            }
            """);

        Assert.Equal("JSDOM003", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportAWarning_When_ATypeNestedInAnEntityThrows()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), """
            using System;
            using JSdotNet.Domain.Entities;

            public sealed class Order(int id) : AggregateRoot<int>(id)
            {
                private static class Lines
                {
                    public static int Check(int quantity) => quantity > 0 ? quantity : throw new InvalidOperationException();
                }
            }
            """);

        Assert.Equal("JSDOM003", Assert.Single(diagnostics).Id);
    }

    private const string Booking = """
        using System;
        using JSdotNet.Domain.Entities;
        using JSdotNet.Domain.Results;

        public sealed record Booking : ImmutableAggregateRoot<Booking, int>
        {
            public override int Id { get; }
            public int Nights { get; private init; }

        {0}

            public bool Equals(Booking? other) => base.Equals(other);
            public override int GetHashCode() => base.GetHashCode();
        }
        """;

    [Theory]
    [InlineData("public Result<Booking> Extend(int nights) => Nights + nights > 30 ? throw new InvalidOperationException(\"Too long.\") : this with { Nights = Nights + nights };", "throw new InvalidOperationException(\"Too long.\")")]
    [InlineData("private sealed record Stay { public static int Check(int nights) => nights > 0 ? nights : throw new InvalidOperationException(); }", "throw new InvalidOperationException()")]
    public async Task Should_ReportAWarning_When_AnImmutableAggregateThrowsAnythingButAnArgumentGuard(string member, string thrown)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), Booking.Replace("{0}", member, StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM003", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(thrown, diagnostic.Spanned());
    }

    [Fact]
    public async Task Should_ReportNothing_When_AnImmutableAggregateThrowsOnlyArgumentGuards()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            new ThrowAnalyzer(),
            Booking.Replace(
                "{0}",
                "public Result<Booking> Extend(int nights) { ArgumentOutOfRangeException.ThrowIfNegative(nights); return nights > 99 ? throw new ArgumentOutOfRangeException(nameof(nights)) : this with { Nights = Nights + nights }; }",
                StringComparison.Ordinal));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheTypeIsNoEntity()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ThrowAnalyzer(), """
            using System;

            public sealed class Parser
            {
                public int Parse(string text) => text.Length > 0 ? text.Length : throw new FormatException();
            }
            """);

        Assert.Empty(diagnostics);
    }
}
