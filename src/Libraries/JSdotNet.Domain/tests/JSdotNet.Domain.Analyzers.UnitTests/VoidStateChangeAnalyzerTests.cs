using Microsoft.CodeAnalysis;

namespace JSdotNet.Domain.Analyzers.UnitTests;

/// <summary>JSDOM002: a public method of an entity or aggregate that changes its state returns a <c>Result</c>, not <c>void</c>.</summary>
public class VoidStateChangeAnalyzerTests
{
    private const string Counter = """
        using System.Collections.Generic;
        using JSdotNet.Domain.Entities;
        using JSdotNet.Domain.Results;
        using JSdotNet.Domain.Rules;

        public sealed record Counted(int Value) : IDomainEvent;

        public sealed class Counter(int id) : AggregateRoot<int>(id)
        {
            private static readonly Effect Stamps = Rule.Effect("test.counter.stamps");
            private readonly List<int> _history = [];
            private int _value;

            public int Value => _value;
            public string Name { get; private set; } = "";
            public Counter? Previous { get; private set; }

        {0}
        }
        """;

    private static string WithMembers(string members) => Counter.Replace("{0}", members, StringComparison.Ordinal);

    [Theory]
    [InlineData("public void Increment() => _value++;", "Increment")]
    [InlineData("public void Add(int amount) { _value += amount; }", "Add")]
    [InlineData("public void Rename(string name) { Name = name; }", "Rename")]
    [InlineData("public void Rename(string name) { this.Name = name; }", "Rename")]
    [InlineData("public void Reset() { (_value, Name) = (0, \"\"); }", "Reset")]
    [InlineData("public void Remember(int value) { _history.Add(value); }", "Remember")]
    [InlineData("public void Forget() { _history.Clear(); }", "Forget")]
    [InlineData("public void Announce() { Raise(new Counted(_value)); }", "Announce")]
    [InlineData("public void Link(Counter previous) { Previous ??= previous; }", "Link")]
    [InlineData("public void Restart() { Clear(); } private void Clear() { Reset(); } private void Reset() { _value = 0; }", "Restart")]
    [InlineData("public void Rename(string name) { void Set() => Name = name; Set(); }", "Rename")]
    [InlineData("public void Stamp(string name) => Stamps.Apply(this, name, static (counter, value) => counter.Name = value);", "Stamp")]
    public async Task Should_ReportAWarning_When_APublicVoidMethodChangesState(string member, string method)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), WithMembers(member));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM002", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(method, diagnostic.Spanned());
    }

    [Theory]
    [InlineData("public Result Increment() { _value++; return Result.Success(); }")]
    [InlineData("public Result<int> Increment() { _value++; return Result.Success(_value); }")]
    [InlineData("public void Describe(List<string> lines) { lines.Add(Name); }")]
    [InlineData("public void Visit(Counter other) { other.Name = Name; }")]
    [InlineData("public void Log() { System.Console.WriteLine(_value); }")]
    [InlineData("public void Count() { var local = 0; local++; }")]
    [InlineData("internal void Increment() => _value++;")]
    [InlineData("private void Increment() => _value++;")]
    [InlineData("protected void Increment() => _value++;")]
    [InlineData("public static void Bump(ref int value) { value++; }")]
    [InlineData("public void Restart() { Describe(); } private void Describe() { System.Console.WriteLine(_value); }")]
    [InlineData("public void Copy(Counter other) { Stamps.Apply(other, Name, static (counter, value) => counter.Name = value); }")]
    public async Task Should_ReportNothing_When_TheMethodReturnsAResultReadsOnlyOrIsNotPublic(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), WithMembers(member));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportAWarning_When_AnEntityThatIsNoAggregateChangesStateInAVoidMethod()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public sealed class Line(int id) : Entity<int>(id)
            {
                public int Quantity { get; private set; }

                public void Change(int quantity) => Quantity = quantity;
            }
            """);

        Assert.Equal("JSDOM002", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportAWarning_When_TheEntityDerivesThroughItsOwnBase()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), """
            using JSdotNet.Domain.Entities;

            public abstract class Document(int id) : AggregateRoot<int>(id)
            {
                public string Title { get; protected set; } = "";
            }

            public sealed class Note(int id) : Document(id)
            {
                public void Retitle(string title) => Title = title;
            }
            """);

        Assert.Equal("JSDOM002", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheMethodImplementsAnInterfaceMember()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), """
            using System;
            using JSdotNet.Domain.Entities;

            public sealed class Session(int id) : Entity<int>(id), IDisposable
            {
                public bool Closed { get; private set; }

                public void Dispose() => Closed = true;
            }
            """);

        Assert.Empty(diagnostics);
    }

    private const string Booking = """
        using JSdotNet.Domain.Entities;
        using JSdotNet.Domain.Results;

        public sealed record Extended(int Nights) : IDomainEvent;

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
    [InlineData("public void Extend(int nights) { _ = this with { Nights = Nights + nights }; }", "Extend")]
    [InlineData("public void Announce() { Raise(new Extended(Nights)); }", "Announce")]
    public async Task Should_ReportAWarning_When_AnImmutableAggregateThrowsItsNewVersionAway(string member, string method)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), Booking.Replace("{0}", member, StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM002", diagnostic.Id);
        Assert.Equal(method, diagnostic.Spanned());
    }

    [Theory]
    [InlineData("public Result<Booking> Extend(int nights) => (this with { Nights = Nights + nights }).Raise(new Extended(nights));")]
    [InlineData("public Result<Booking> Extend(int nights) => this with { Nights = Nights + nights };")]
    [InlineData("public void Describe() { System.Console.WriteLine(Nights); }")]
    public async Task Should_ReportNothing_When_AnImmutableAggregatesTransitionReturnsResultOfItself(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), Booking.Replace("{0}", member, StringComparison.Ordinal));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("public Result Extend(int nights) { _ = this with { Nights = Nights + nights }; return Result.Success(); }", "this with { Nights = Nights + nights }")]
    [InlineData("public Result<Booking> Extend(int nights) { Raise(new Extended(nights)); return this; }", "Raise(new Extended(nights))")]
    [InlineData("public Booking Extend(int nights) { _ = (this with { Nights = Nights + nights }).Raise(new Extended(nights)); return this; }", "(this with { Nights = Nights + nights }).Raise(new Extended(nights))")]
    [InlineData("private void Touch() { Raise(new Extended(Nights)); }", "Raise(new Extended(Nights))")]
    [InlineData("public int Count { get { _ = this with { Nights = 0 }; return Nights; } }", "this with { Nights = 0 }")]
    public async Task Should_ReportAWarning_When_ANewVersionIsThrownAwayInAMethodThatIsNotVoid(string member, string discarded)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), Booking.Replace("{0}", member, StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSDOM002", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(discarded, diagnostic.Spanned());
    }

    [Theory]
    [InlineData("public Result<Booking> Extend(int nights) { var next = this with { Nights = Nights + nights }; return next.Raise(new Extended(nights)); }")]
    [InlineData("public bool WouldFit(int nights) => (this with { Nights = Nights + nights }).Nights < 30;")]
    [InlineData("public Result<Booking> Extend(int nights) { var next = this with { Nights = Nights + nights }; _ = next.Nights; return next; }")]
    [InlineData("private sealed record Guest(string Name) { public Guest Renamed(string name) { _ = this with { Name = name }; return this; } }")]
    public async Task Should_ReportNothing_When_TheNewVersionIsKept(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), Booking.Replace("{0}", member, StringComparison.Ordinal));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportNothing_When_TheTypeIsNoEntity()
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new VoidStateChangeAnalyzer(), """
            public sealed class Settings
            {
                public string Name { get; private set; } = "";

                public void Rename(string name) => Name = name;
            }
            """);

        Assert.Empty(diagnostics);
    }
}
