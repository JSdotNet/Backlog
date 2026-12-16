using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers.UnitTests;

/// <summary>JSDOM004–JSDOM007: an immutable aggregate, and every record nested in it, holds no state that can change in place.</summary>
public class ImmutabilityAnalyzerTests
{
    private const string Booking = """
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using JSdotNet.Domain.Entities;
        using JSdotNet.Domain.Results;

        public sealed record Booking : ImmutableAggregateRoot<Booking, int>
        {
            private Booking(int id) => Id = id;

            public override int Id { get; }

        {0}

            public bool Equals(Booking? other) => base.Equals(other);
            public override int GetHashCode() => base.GetHashCode();
        }
        """;

    private static string WithMembers(string members) => Booking.Replace("{0}", members, StringComparison.Ordinal);

    [Theory]
    [InlineData("JSDOM004", "public int Nights { get; set; }", "set")]
    [InlineData("JSDOM004", "public int Nights { get; private set; }", "set")]
    [InlineData("JSDOM004", "public sealed record Stay { public int Nights { get; set; } }", "set")]
    [InlineData("JSDOM005", "public int Nights { get; init; }", "init")]
    [InlineData("JSDOM005", "public int Nights { get; protected init; }", "init")]
    [InlineData("JSDOM005", "public int Nights { get; protected internal init; }", "init")]
    [InlineData("JSDOM005", "public int Nights { get; private protected init; }", "init")]
    [InlineData("JSDOM005", "public sealed record Stay { public int Nights { get; init; } }", "init")]
    [InlineData("JSDOM006", "private int _nights;", "_nights")]
    [InlineData("JSDOM006", "private static int _count;", "_count")]
    [InlineData("JSDOM006", "public sealed record Stay { private int _nights; }", "_nights")]
    [InlineData("JSDOM007", "private readonly List<int> _nights = [];", "_nights")]
    [InlineData("JSDOM007", "public Dictionary<string, int> Rooms { get; private init; } = [];", "Rooms")]
    [InlineData("JSDOM007", "public HashSet<int> Guests { get; } = [];", "Guests")]
    [InlineData("JSDOM007", "public int[] Nights { get; } = [];", "Nights")]
    [InlineData("JSDOM007", "public ICollection<int> Nights { get; } = [];", "Nights")]
    [InlineData("JSDOM007", "public IList<int> Nights { get; } = [];", "Nights")]
    [InlineData("JSDOM007", "public ImmutableList<int>.Builder Nights { get; } = ImmutableList.CreateBuilder<int>();", "Nights")]
    [InlineData("JSDOM007", "public sealed record Stay(List<int> Nights);", "Nights")]
    public async Task Should_ReportAnError_When_TheAggregateHoldsStateThatCanChange(string id, string member, string spanned)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ImmutabilityAnalyzer(), WithMembers(member));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(spanned, diagnostic.Spanned());
    }

    [Theory]
    [InlineData("public int Nights { get; private init; }")]
    [InlineData("public int Nights { get; internal init; }")]
    [InlineData("private static readonly HashSet<string> Allowed = [];")]
    [InlineData("public int[] Snapshot => [];")]
    [InlineData("public int Nights => 1;")]
    [InlineData("private readonly int _nights;")]
    [InlineData("private const int MaxNights = 30;")]
    [InlineData("private static readonly int Default = 1;")]
    [InlineData("public ImmutableArray<int> Nights { get; private init; } = [];")]
    [InlineData("public ImmutableList<int> Nights { get; private init; } = [];")]
    [InlineData("public ImmutableDictionary<string, int> Rooms { get; private init; } = ImmutableDictionary<string, int>.Empty;")]
    [InlineData("public System.Collections.Frozen.FrozenSet<int> Guests { get; private init; } = System.Collections.Frozen.FrozenSet<int>.Empty;")]
    [InlineData("public IReadOnlyList<int> Nights { get; private init; } = [];")]
    [InlineData("public IEnumerable<int> Nights { get; private init; } = [];")]
    [InlineData("public string Name { get; private init; } = \"\";")]
    [InlineData("public sealed record Stay(int Nights);")]
    [InlineData("public sealed record Stay { public int Nights { get; private init; } }")]
    [InlineData("public sealed class Scratch { public int Nights { get; set; } }")]
    [InlineData("public Result<Booking> Extend() => this with { };")]
    public async Task Should_ReportNothing_When_TheAggregateHoldsOnlyStateThatCannotChange(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ImmutabilityAnalyzer(), WithMembers(member));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportAnError_When_ThePositionalParameterIsTheAggregates()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ImmutabilityAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public sealed record Booking(int Id, int Nights) : ImmutableAggregateRoot<Booking, int>
            {
                public override int Id { get; } = Id;
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM005", diagnostic.Id);
        Assert.Equal("Nights", diagnostic.Spanned());
    }

    [Fact]
    public async Task Should_ReportAnError_When_TheAggregateDerivesThroughItsOwnBase()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ImmutabilityAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public abstract record Document<TSelf> : ImmutableAggregateRoot<TSelf, int>
                where TSelf : Document<TSelf>
            {
                public string Title { get; protected set; } = "";
            }

            public sealed record Note : Document<Note>
            {
                public override int Id { get; }
            }
            """);

        Assert.Equal("JSDOM004", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheTypeIsAMutableAggregateOrEntity()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new ImmutabilityAnalyzer(), """
            using System.Collections.Generic;
            using JSdotNet.Domain.Entities;

            public sealed class Counter(int id) : AggregateRoot<int>(id)
            {
                private readonly List<int> _history = [];
                private int _value;

                public string Name { get; set; } = "";
                public int Value { get; init; }

                public sealed record Snapshot { public int Value { get; set; } }
            }

            public sealed class Line(int id) : Entity<int>(id)
            {
                private int _quantity;

                public int[] Sizes { get; set; } = [];
            }

            public sealed record Settings
            {
                public string Name { get; set; } = "";
            }
            """);

        Assert.Empty(diagnostics);
    }
}
