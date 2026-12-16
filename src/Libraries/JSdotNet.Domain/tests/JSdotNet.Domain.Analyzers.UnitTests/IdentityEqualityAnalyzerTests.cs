using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers.UnitTests;

/// <summary>
/// JSDOM008: an immutable aggregate with state of its own keeps equality on its identity by
/// declaring <c>Equals(TSelf?)</c> and <c>GetHashCode()</c> over the base's.
/// </summary>
public class IdentityEqualityAnalyzerTests
{
    private const string Booking = """
        using JSdotNet.Domain.Entities;

        public sealed record Booking : ImmutableAggregateRoot<Booking, int>
        {
            public override int Id { get; }

        {0}
        }
        """;

    private const string Pair = """
            public bool Equals(Booking? other) => base.Equals(other);
            public override int GetHashCode() => base.GetHashCode();
        """;

    private static string WithMembers(string members) => Booking.Replace("{0}", members, StringComparison.Ordinal);

    [Theory]
    [InlineData("public int Nights { get; private init; }")]
    [InlineData("private readonly int _nights;")]
    [InlineData("public event System.Action? Changed;")]
    [InlineData("public int Nights { get; private init; }\n    public override int GetHashCode() => base.GetHashCode();")]
    [InlineData("public int Nights { get; private init; }\n    public bool Equals(Booking? other) => base.Equals(other);")]
    public async Task Should_ReportAnError_When_AnImmutableAggregateWithStateLeavesThePairOut(string members)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new IdentityEqualityAnalyzer(), WithMembers(members));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM008", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Booking", diagnostic.Spanned());
    }

    [Fact]
    public async Task Should_ReportAnError_When_APositionalImmutableAggregateLeavesThePairOut()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new IdentityEqualityAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public sealed record Stay(int Key, int Nights) : ImmutableAggregateRoot<Stay, int>
            {
                public override int Id => Key;
            }
            """);

        Assert.Equal("JSDOM008", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportAnError_When_AnAbstractBaseWithStateLeavesThePairOut()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new IdentityEqualityAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public abstract record Reservation<TSelf> : ImmutableAggregateRoot<TSelf, int>
                where TSelf : Reservation<TSelf>
            {
                public int Nights { get; private init; }
            }

            public sealed record Booking : Reservation<Booking>
            {
                public override int Id { get; }
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Reservation", diagnostic.Spanned());
        Assert.Contains("Equals(Reservation<TSelf>? other)", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public int Nights { get; private init; }\n" + Pair)]
    [InlineData("private readonly int _nights;\n" + Pair)]
    [InlineData("")]
    [InlineData("public int Twice => Id * 2;")]
    [InlineData("public static readonly int Limit = 9;\n    public const int Floor = 1;")]
    public async Task Should_ReportNothing_When_EqualityStaysOnTheIdentity(string members)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new IdentityEqualityAnalyzer(), WithMembers(members));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheRecordIsNestedOrNoAggregate()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new IdentityEqualityAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public sealed record Nights(int Value);

            public sealed record Booking : ImmutableAggregateRoot<Booking, int>
            {
                public override int Id { get; }

                public sealed record Guest(string Name);
            }

            public sealed class Counter(int id) : AggregateRoot<int>(id)
            {
                public int Value { get; private set; }
            }
            """);

        Assert.Empty(diagnostics);
    }
}
