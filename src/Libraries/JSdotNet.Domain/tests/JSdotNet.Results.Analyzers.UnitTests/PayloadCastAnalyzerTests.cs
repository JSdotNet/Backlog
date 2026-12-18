using Microsoft.CodeAnalysis;

namespace JSdotNet.Results.Analyzers.UnitTests;

/// <summary>JSRES001: a result's payload is read with a switch expression, never cast out of its <c>Value</c>.</summary>
public class PayloadCastAnalyzerTests
{
    private const string Reader = """
        using System;
        using System.Collections.Generic;
        using JSdotNet.Results;

        public sealed record Box(object? Value);

        public static class Reader
        {
            public static Result Saved() => Result.Success();
            public static Result<int> Counted() => 1;
            public static Result<(int Pushed, bool Settled)> Pushed() => (1, true);
            public static Result<Dictionary<string, List<int>>> Read() => new Dictionary<string, List<int>>();
            public static string Explain(Failure failure) => failure.Error.Message;

        {0}
        }
        """;

    private static string WithMember(string member) => Reader.Replace("{0}", member, StringComparison.Ordinal);

    [Theory]
    [InlineData("public static Failure Fail() { var result = Saved(); return (Failure)result.Value!; }", "(Failure)result.Value!", "Result", "Failure")]
    [InlineData("public static Ok Done() { var saved = Saved(); return (Ok)saved.Value!; }", "(Ok)saved.Value!", "Result", "Ok")]
    [InlineData("public static Ok<int> Count() => (Ok<int>)Counted().Value!;", "(Ok<int>)Counted().Value!", "Result<int>", "Ok<int>")]
    [InlineData("public static object Push() => (Ok<(int Pushed, bool Settled)>)Pushed().Value!;", "(Ok<(int Pushed, bool Settled)>)Pushed().Value!", "Result<(int Pushed, bool Settled)>", "Ok<(int Pushed, bool Settled)>")]
    [InlineData("public static object Map() => (Ok<Dictionary<string, List<int>>>)Read().Value!;", "(Ok<Dictionary<string, List<int>>>)Read().Value!", "Result<Dictionary<string, List<int>>>", "Ok<Dictionary<string, List<int>>>")]
    [InlineData("public static Error Refusal() => (Error)Saved().Value!;", "(Error)Saved().Value!", "Result", "Error")]
    [InlineData("public static string Message() => ((Failure)Counted().Value!).Error.Message;", "(Failure)Counted().Value!", "Result<int>", "Failure")]
    [InlineData("public static string Explained() => Explain( (Failure) Saved().Value!);", "(Failure) Saved().Value!", "Result", "Failure")]
    [InlineData("public static Failure Wrapped() => (Failure)(Saved().Value)!;", "(Failure)(Saved().Value)!", "Result", "Failure")]
    [InlineData("public static Failure Widened() => (Failure)(object)Saved().Value!;", "(Failure)(object)Saved().Value!", "Result", "Failure")]
    [InlineData("public static Failure Maybe(Result? result) => (Failure)result?.Value!;", "(Failure)result?.Value!", "Result", "Failure")]
    [InlineData("public static Failure Sure(Result? result) => (Failure)result!.Value.Value!;", "(Failure)result!.Value.Value!", "Result", "Failure")]
    [InlineData("public static Ok<T> Generic<T>(Result<T> result) => (Ok<T>)result.Value!;", "(Ok<T>)result.Value!", "Result<T>", "Ok<T>")]
    public async Task Should_ReportAnError_When_AResultsValueIsCastToAPayload(string member, string cast, string result, string payload)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new PayloadCastAnalyzer(), WithMember(member));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("JSRES001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(cast, diagnostic.Spanned());
        Assert.Contains($"the Value of a '{result}' to '{payload}'", diagnostic.GetMessage(null), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static int Count() => Counted() switch { Ok<int>(var value) => value, Failure => 0 };")]
    [InlineData("public static Error? Refusal() => Saved() is Failure { Error: var error } ? error : null;")]
    [InlineData("public static Result<int> Failed(Error error) => error;")]
    [InlineData("public static Result<int> Converted(Error error) => (Result<int>)error;")]
    [InlineData("public static Type[] Types() => [typeof(Error), typeof(Ok<int>)];")]
    [InlineData("public static ErrorType Kind(int value) => (ErrorType)value;")]
    [InlineData("public static Failure? Tried() => Saved().Value as Failure;")]
    [InlineData("public static string Text() => (string)(object)Counted().Value!.ToString()!;")]
    [InlineData("public static Failure Boxed(Box box) => (Failure)box.Value!;")]
    [InlineData("public static Failure Inner(Ok<object> ok) => (Failure)ok.Value;")]
    [InlineData("// return (Failure)result.Value!; is how this used to read")]
    public async Task Should_ReportNothing_When_NoResultsValueIsCastToAPayload(string member)
    {
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(new PayloadCastAnalyzer(), WithMember(member));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Should_ReportAnError_When_TheCastSitsInGeneratedCode()
    {
        // The @code of a .razor file compiles as generated code.
        var diagnostics = await AnalyzerHarness.AnalyzeAsync(
            new PayloadCastAnalyzer(),
            "// <auto-generated/>\n#nullable enable\n" + WithMember("public static Failure Fail() => (Failure)Saved().Value!;"));

        Assert.Equal("JSRES001", Assert.Single(diagnostics).Id);
    }
}
